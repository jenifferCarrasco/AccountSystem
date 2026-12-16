namespace AccountSystem.Domain.Common.Interfaces;

public interface ICreationAudit
{
    Guid CreatedById { get; set; }
    DateTimeOffset CreatedDate { get; set; }
}
