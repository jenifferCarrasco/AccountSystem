using AccountSystem.Application.Abstractions;
using AccountSystem.Application.Common;
using AccountSystem.Domain.Entities;
using MapsterMapper;
using MediatR;

namespace AccountSystem.Application.Features.Transactions.Queries;

public class GetAccountTransactionsQuery : IRequest<Page<TransactionDto>>
{
    public Guid AccountId { get; }
    public TransactionParameters Parameters { get; }

    public GetAccountTransactionsQuery(Guid accountId, TransactionParameters parameters)
    {
        AccountId = accountId;
        Parameters = parameters;
    }
}

public class GetAccountTransactionsQueryHandler : IRequestHandler<GetAccountTransactionsQuery, Page<TransactionDto>>
{
    private readonly IRepositoryAsync<Account> _accounts;
    private readonly IRepositoryAsync<Transaction> _transactions;
    private readonly IMapper _mapper;

    public GetAccountTransactionsQueryHandler(IRepositoryAsync<Account> accounts,
        IRepositoryAsync<Transaction> transactions, IMapper mapper)
    {
        _accounts = accounts;
        _transactions = transactions;
        _mapper = mapper;
    }

    public async Task<Page<TransactionDto>> Handle(GetAccountTransactionsQuery request,
        CancellationToken cancellationToken)
    {
        var exists = await _accounts.AnyIncludingDeletedAsync(
            account => account.Id == request.AccountId, cancellationToken);
        if (!exists)
            throw new NotFoundException("La cuenta no existe.");

        var filters = request.Parameters;
        var start = filters.StartDate?.ToUniversalTime();
        var end = filters.EndDate?.ToUniversalTime();

        return await _transactions.ListAsync(movement =>
            movement.AccountId == request.AccountId &&
            (start == null || movement.CreatedDate >= start) &&
            (end == null || movement.CreatedDate <= end) &&
            (filters.Type == null || movement.Type == filters.Type),
            query => query.OrderByDescending(x => x.CreatedDate).ThenByDescending(x => x.Id),
            _mapper.From<Transaction>(null!).CreateProjectionExpression<TransactionDto>(),
            filters, cancellationToken);
    }
}
