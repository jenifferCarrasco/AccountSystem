using AccountSystem.Application.Common;

namespace AccountSystem.Application.Features.Accounts;

public class AccountParameters : PaginationParameters
{
    public string? AccountNumber { get; set; }
    public string? CustomerIdentification { get; set; }
    public bool? IsActive { get; set; }
}
