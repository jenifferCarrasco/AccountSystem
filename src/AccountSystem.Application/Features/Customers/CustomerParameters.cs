using AccountSystem.Application.Common;

namespace AccountSystem.Application.Features.Customers;

public class CustomerParameters : PaginationParameters
{
    public string? Identification { get; set; }
    public bool? IsActive { get; set; }
}
