using System.Security.Claims;
using AccountSystem.Application.Abstractions;

namespace AccountSystem.API.Security;

internal class HttpCurrentUser : ICurrentUser
{
    private static readonly Guid SeedUserId = Guid.Parse("00000000-0000-0000-0000-000000000001");
    internal const string UserIdClaim = "accountsystem_user_id";
    private readonly IHttpContextAccessor _httpContextAccessor;

    public HttpCurrentUser(IHttpContextAccessor httpContextAccessor)
    {
        _httpContextAccessor = httpContextAccessor;
    }

    public Guid? UserId
    {
        get
        {
            var principal = _httpContextAccessor.HttpContext?.User;
            if (principal?.Identity?.IsAuthenticated != true)
            {
                return null;
            }

            return GetUserId(principal)
                ?? throw new UnauthorizedAccessException("La identidad autenticada no contiene un identificador válido.");
        }
    }

    internal static Guid? GetUserId(ClaimsPrincipal? principal)
    {
        var ids = principal?.FindAll(UserIdClaim).Take(2).ToArray();
        if (ids?.Length == 1 && Guid.TryParse(ids[0].Value, out var id) && id != Guid.Empty && id != SeedUserId)
        {
            return id;
        }

        return null;
    }
}
