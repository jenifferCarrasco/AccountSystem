using AccountSystem.Application.Abstractions;
using AccountSystem.Application.Common;
using AccountSystem.Domain.Entities;
using MapsterMapper;
using MediatR;

namespace AccountSystem.Application.Features.Customers.Queries;

public class GetCustomersQuery : CustomerParameters, IRequest<Page<CustomerDto>>
{
}

public class GetCustomersQueryHandler : IRequestHandler<GetCustomersQuery, Page<CustomerDto>>
{
    private readonly IRepositoryAsync<Customer> _repository;
    private readonly IMapper _mapper;

    public GetCustomersQueryHandler(IRepositoryAsync<Customer> repository, IMapper mapper)
    {
        _repository = repository;
        _mapper = mapper;
    }

    public Task<Page<CustomerDto>> Handle(GetCustomersQuery request, CancellationToken cancellationToken)
    {
        var identification = request.Identification?.Trim();

        return _repository.ListAsync(customer =>
            (request.IsActive == null || customer.IsActive == request.IsActive) &&
            (string.IsNullOrEmpty(identification) || customer.Identification == identification),
            query => query.OrderBy(customer => customer.FirstName)
                .ThenBy(customer => customer.LastName).ThenBy(customer => customer.Id),
            _mapper.From<Customer>(null!).CreateProjectionExpression<CustomerDto>(),
            request, cancellationToken);
    }
}
