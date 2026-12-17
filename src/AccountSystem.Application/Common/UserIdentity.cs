namespace AccountSystem.Application.Common;

public static class UserIdentity
{
    private static readonly Guid SeedUserId = Guid.Parse("00000000-0000-0000-0000-000000000001");

    public static bool IsValid(Guid id)
    {
        return id != Guid.Empty && id != SeedUserId;
    }
}
