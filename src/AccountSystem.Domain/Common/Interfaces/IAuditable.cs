namespace AccountSystem.Domain.Common.Interfaces;

public interface IAuditable : ICreationAudit
{
    Guid? LastUpdatedById { get; set; }
    DateTimeOffset? LastUpdatedDate { get; set; }
}
