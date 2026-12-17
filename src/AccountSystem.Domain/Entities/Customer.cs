using AccountSystem.Domain.Common.Entities;
using AccountSystem.Domain.Common.Interfaces;

namespace AccountSystem.Domain.Entities;

public class Customer : AuditableEntity, IIsActive, ISoftDelete
{
    public string Identification { get; set; } = string.Empty;
    public string FirstName { get; set; } = string.Empty;
    public string LastName { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;
    public bool IsDelete { get; set; }

    public ICollection<Account> Accounts { get; set; } = new List<Account>();
}
