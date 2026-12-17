namespace AccountSystem.Application.Abstractions;

public interface ITransferConflictDetector
{
    bool IsConflict(Exception exception);
}
