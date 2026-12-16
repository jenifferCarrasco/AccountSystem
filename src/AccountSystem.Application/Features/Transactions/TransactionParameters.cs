using AccountSystem.Application.Common;
using AccountSystem.Domain.Enums;

namespace AccountSystem.Application.Features.Transactions;

public class TransactionParameters : PaginationParameters
{
    public DateTimeOffset? StartDate { get; set; }
    public DateTimeOffset? EndDate { get; set; }
    public TransactionType? Type { get; set; }
}
