using AccountSystem.Domain.Common.Entities;

namespace AccountSystem.Domain.Entities;

public class Transfer : CreationAuditableEntity
{
    public Guid SourceAccountId { get; set; }
    public Guid DestinationAccountId { get; set; }
    public decimal Amount { get; set; }
    public string? Description { get; set; }
    public Guid IdempotencyKey { get; set; }

    public Account SourceAccount { get; set; } = null!;
    public Account DestinationAccount { get; set; } = null!;
    public ICollection<Transaction> Transactions { get; set; } = new List<Transaction>();
}
