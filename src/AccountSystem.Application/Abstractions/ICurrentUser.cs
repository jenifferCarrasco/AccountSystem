namespace AccountSystem.Application.Abstractions;

public interface ICurrentUser
{
    Guid? UserId { get; }
}
