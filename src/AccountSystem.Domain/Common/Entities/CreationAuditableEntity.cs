using AccountSystem.Domain.Common.Interfaces;

namespace AccountSystem.Domain.Common.Entities;

public abstract class CreationAuditableEntity : BaseEntity, ICreationAudit
{
    public Guid CreatedById { get; set; }
    public DateTimeOffset CreatedDate { get; set; }
}
