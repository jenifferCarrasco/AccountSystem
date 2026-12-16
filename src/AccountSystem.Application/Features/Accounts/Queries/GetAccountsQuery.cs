using AccountSystem.Application.Abstractions;
using AccountSystem.Application.Common;
using AccountSystem.Domain.Entities;
using MapsterMapper;
using MediatR;

namespace AccountSystem.Application.Features.Accounts.Queries;

public class GetAccountsQuery : AccountParameters, IRequest<Page<AccountDto>>
{
}

public class GetAccountsQueryHandler : IRequestHandler<GetAccountsQuery, Page<AccountDto>>
{
    private readonly IRepositoryAsync<Account> _repository;
    private readonly IMapper _mapper;

    public GetAccountsQueryHandler(IRepositoryAsync<Account> repository, IMapper mapper)
    {
        _repository = repository;
        _mapper = mapper;
    }

    public Task<Page<AccountDto>> Handle(GetAccountsQuery request, CancellationToken cancellationToken)
    {
        var number = request.AccountNumber?.Trim();
        var name = request.CustomerName?.Trim();

        return _repository.ListAsync(account =>
            !account.Customer.IsDelete &&
            (request.CustomerId == null || account.CustomerId == request.CustomerId) &&
            (request.IsActive == null || account.IsActive == request.IsActive) &&
            (string.IsNullOrEmpty(number) || account.AccountNumber.Contains(number)) &&
            (string.IsNullOrEmpty(name) ||
                (account.Customer.FirstName + " " + account.Customer.LastName).Contains(name)),
            query => query.OrderBy(account => account.AccountNumber),
            _mapper.From<Account>(null!).CreateProjectionExpression<AccountDto>(),
            request, cancellationToken);
    }
}
