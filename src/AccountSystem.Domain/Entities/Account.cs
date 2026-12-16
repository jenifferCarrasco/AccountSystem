using AccountSystem.Domain.Common.Entities;
using AccountSystem.Domain.Common.Interfaces;

namespace AccountSystem.Domain.Entities;

public class Account : AuditableEntity, IIsActive, ISoftDelete
{
    public Guid CustomerId { get; set; }
    public string AccountNumber { get; set; } = string.Empty;
    public decimal Balance { get; set; }
    public bool IsActive { get; set; } = true;
    public bool IsDelete { get; set; }
    public byte[] RowVersion { get; set; } = null!;

    public Customer Customer { get; set; } = null!;
    public ICollection<Transaction> Transactions { get; set; } = new List<Transaction>();
    public ICollection<Transfer> OutgoingTransfers { get; set; } = new List<Transfer>();
    public ICollection<Transfer> IncomingTransfers { get; set; } = new List<Transfer>();
}
