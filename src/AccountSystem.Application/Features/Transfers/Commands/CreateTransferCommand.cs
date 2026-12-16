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

    public CreateTransferCommand(TransferInput input)
    {
        Input = input;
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

    public CreateTransferCommandHandler(IRepositoryAsync<Account> accounts,
        IRepositoryAsync<Customer> customers, IRepositoryAsync<Transfer> transfers,
        IUnitOfWork unitOfWork, IMapper mapper)
    {
        _accounts = accounts;
        _customers = customers;
        _transfers = transfers;
        _unitOfWork = unitOfWork;
        _mapper = mapper;
    }

    public async Task<TransferDto> Handle(CreateTransferCommand request, CancellationToken cancellationToken)
    {
        var input = request.Input;

        await _unitOfWork.BeginTransactionAsync(cancellationToken);

        try
        {
            var (source, destination) = await GetActiveAccountsAsync(input, cancellationToken);
            await ValidateCustomersAsync(source, destination, cancellationToken);
            ValidateBalances(source, destination, input.Amount);

            source.Balance -= input.Amount;
            destination.Balance += input.Amount;

            var transfer = _mapper.Map<Transfer>(input);
            // Clave interna temporal hasta recibir la clave del consumidor en la etapa 14.
            transfer.IdempotencyKey = Guid.NewGuid();
            transfer.Description = string.IsNullOrWhiteSpace(input.Description) ? null : input.Description;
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
        catch
        {
            await _unitOfWork.RollbackTransactionAsync(CancellationToken.None);
            throw;
        }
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
