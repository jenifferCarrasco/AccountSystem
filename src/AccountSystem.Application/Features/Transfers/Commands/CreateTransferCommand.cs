using AccountSystem.Application.Abstractions;
using AccountSystem.Application.Common;
using AccountSystem.Domain.Entities;
using AccountSystem.Domain.Enums;
using MapsterMapper;
using MediatR;

namespace AccountSystem.Application.Features.Transfers.Commands;

public class CreateTransferCommand : IRequest<TransferDto>
{
    public TransferInput Input { get; }
    public Guid IdempotencyKey { get; }

    public CreateTransferCommand(TransferInput input, Guid idempotencyKey)
    {
        Input = input;
        IdempotencyKey = idempotencyKey;
    }
}

public class CreateTransferCommandHandler : IRequestHandler<CreateTransferCommand, TransferDto>
{
    private const decimal MaximumBalance = 9999999999999999.99m;
    private readonly IRepositoryAsync<Account> _accounts;
    private readonly IRepositoryAsync<Customer> _customers;
    private readonly IRepositoryAsync<Transfer> _transfers;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IMapper _mapper;
    private readonly ICurrentUser _currentUser;
    private readonly ITransferConflictDetector _conflicts;

    public CreateTransferCommandHandler(IRepositoryAsync<Account> accounts,
        IRepositoryAsync<Customer> customers, IRepositoryAsync<Transfer> transfers,
        IUnitOfWork unitOfWork, IMapper mapper, ICurrentUser currentUser, ITransferConflictDetector conflicts)
    {
        _accounts = accounts;
        _customers = customers;
        _transfers = transfers;
        _unitOfWork = unitOfWork;
        _mapper = mapper;
        _currentUser = currentUser;
        _conflicts = conflicts;
    }

    public async Task<TransferDto> Handle(CreateTransferCommand request, CancellationToken cancellationToken)
    {
        var input = request.Input;
        var userId = _currentUser.UserId
            ?? throw new UnauthorizedAccessException("Se requiere un usuario autenticado.");
        var existing = await FindTransferAsync(request, userId, cancellationToken);
        if (existing != null)
            return existing;

        await _unitOfWork.BeginTransactionAsync(cancellationToken);

        try
        {
            var (source, destination) = await GetActiveAccountsAsync(input, cancellationToken);
            await ValidateCustomersAsync(source, destination, cancellationToken);
            ValidateBalances(source, destination, input.Amount);

            source.Balance -= input.Amount;
            destination.Balance += input.Amount;

            var transfer = _mapper.Map<Transfer>(input);
            transfer.IdempotencyKey = request.IdempotencyKey;
            transfer.Description = NormalizeDescription(input.Description);
            transfer.Transactions.Add(new Transaction
            {
                AccountId = source.Id,
                Type = TransactionType.Debit,
                Amount = input.Amount,
                BalanceAfter = source.Balance,
                Description = transfer.Description ?? "Transferencia enviada"
            });
            transfer.Transactions.Add(new Transaction
            {
                AccountId = destination.Id,
                Type = TransactionType.Credit,
                Amount = input.Amount,
                BalanceAfter = destination.Balance,
                Description = transfer.Description ?? "Transferencia recibida"
            });
            _transfers.Add(transfer);
            await _unitOfWork.SaveChangesAsync(cancellationToken);

            var result = _mapper.Map<TransferDto>(transfer);
            result.Date = transfer.CreatedDate;
            result.SourceBalanceAfter = source.Balance;
            result.DestinationBalanceAfter = destination.Balance;
            cancellationToken.ThrowIfCancellationRequested();

            await _unitOfWork.CommitTransactionAsync(CancellationToken.None);
            return result;
        }
        catch (Exception exception)
        {
            await _unitOfWork.RollbackTransactionAsync(CancellationToken.None);

            // Otra solicitud pudo confirmar después de la búsqueda inicial y antes de leer las cuentas.
            if (_conflicts.IsConflict(exception) || exception is BusinessException or NotFoundException)
            {
                existing = await FindTransferAsync(request, userId, cancellationToken);
                if (existing != null)
                    return existing;
            }

            throw;
        }
    }

    private async Task<TransferDto?> FindTransferAsync(CreateTransferCommand request, Guid userId,
        CancellationToken cancellationToken)
    {
        var transfer = await _transfers.FindAsync(
            x => x.CreatedById == userId && x.IdempotencyKey == request.IdempotencyKey,
            x => new TransferDto
            {
                Id = x.Id,
                SourceAccountId = x.SourceAccountId,
                DestinationAccountId = x.DestinationAccountId,
                Amount = x.Amount,
                Description = x.Description,
                Date = x.CreatedDate,
                SourceBalanceAfter = x.Transactions.Where(t => t.Type == TransactionType.Debit)
                    .Select(t => t.BalanceAfter).Single(),
                DestinationBalanceAfter = x.Transactions.Where(t => t.Type == TransactionType.Credit)
                    .Select(t => t.BalanceAfter).Single()
            }, cancellationToken);

        if (transfer == null)
            return null;

        var input = request.Input;
        if (transfer.SourceAccountId != input.SourceAccountId ||
            transfer.DestinationAccountId != input.DestinationAccountId ||
            transfer.Amount != input.Amount ||
            NormalizeDescription(transfer.Description) != NormalizeDescription(input.Description))
            throw new ConflictException("La clave de idempotencia ya se utilizó con datos diferentes.");

        return transfer;
    }

    private static string? NormalizeDescription(string? description)
    {
        return string.IsNullOrWhiteSpace(description) ? null : description;
    }

    private async Task<(Account Source, Account Destination)> GetActiveAccountsAsync(
        TransferInput input, CancellationToken cancellationToken)
    {
        var accounts = await _accounts.GetForUpdateAsync(
            x => x.Id == input.SourceAccountId || x.Id == input.DestinationAccountId, cancellationToken);
        var source = accounts.SingleOrDefault(x => x.Id == input.SourceAccountId)
            ?? throw new NotFoundException("La cuenta de origen no existe.");
        var destination = accounts.SingleOrDefault(x => x.Id == input.DestinationAccountId)
            ?? throw new NotFoundException("La cuenta de destino no existe.");

        if (!source.IsActive || !destination.IsActive)
            throw new BusinessException("Ambas cuentas deben estar activas.");

        return (source, destination);
    }

    private async Task ValidateCustomersAsync(Account source, Account destination, CancellationToken cancellationToken)
    {
        var customerIds = new[] { source.CustomerId, destination.CustomerId }.Distinct().ToArray();
        var customers = await _customers.GetForUpdateAsync(
            x => customerIds.Contains(x.Id) && x.IsActive, cancellationToken);
        if (customers.Count != customerIds.Length)
            throw new BusinessException("Los titulares de ambas cuentas deben estar disponibles para operar.");
    }

    private static void ValidateBalances(Account source, Account destination, decimal amount)
    {
        if (source.Balance < amount)
            throw new BusinessException("La cuenta de origen no tiene fondos suficientes.");
        if (destination.Balance > MaximumBalance - amount)
            throw new BusinessException("El balance de destino superaría el máximo permitido.");
    }
}
