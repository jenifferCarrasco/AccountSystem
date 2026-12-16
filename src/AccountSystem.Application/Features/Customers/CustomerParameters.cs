using AccountSystem.Application.Common;

namespace AccountSystem.Application.Features.Customers;

public class CustomerParameters : PaginationParameters
{
    public string? FirstName { get; set; }
    public string? LastName { get; set; }
    public bool? IsActive { get; set; }
}
