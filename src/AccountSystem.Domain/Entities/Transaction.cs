using AccountSystem.Domain.Common.Entities;
using AccountSystem.Domain.Enums;

namespace AccountSystem.Domain.Entities;

public class Transaction : CreationAuditableEntity
{
    public Guid AccountId { get; set; }
    public Guid TransferId { get; set; }
    public TransactionType Type { get; set; }
    public decimal Amount { get; set; }
    public decimal BalanceAfter { get; set; }
    public string Description { get; set; } = string.Empty;

    public Account Account { get; set; } = null!;
    public Transfer Transfer { get; set; } = null!;
}
