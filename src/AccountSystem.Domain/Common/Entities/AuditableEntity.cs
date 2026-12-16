using AccountSystem.Domain.Common.Interfaces;

namespace AccountSystem.Domain.Common.Entities;

public abstract class AuditableEntity : CreationAuditableEntity, IAuditable
{
    public Guid? LastUpdatedById { get; set; }
    public DateTimeOffset? LastUpdatedDate { get; set; }
}
