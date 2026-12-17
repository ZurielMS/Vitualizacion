using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;

namespace InfrastructureControlCenter.API.Extensions;

public static class ClaimsPrincipalExtensions
{
    public static Guid GetUserId(this ClaimsPrincipal user)
    {
        var raw = user.FindFirstValue(ClaimTypes.NameIdentifier)
                  ?? user.FindFirstValue(JwtRegisteredClaimNames.Sub);
        return Guid.TryParse(raw, out var id)
            ? id
            : throw new UnauthorizedAccessException("Identificador de usuario inválido en el token.");
    }

    public static Guid GetOrganizationId(this ClaimsPrincipal user)
    {
        var raw = user.FindFirstValue("org_id");
        return Guid.TryParse(raw, out var id) ? id : Guid.Empty;
    }

    public static string? GetUsername(this ClaimsPrincipal user) =>
        user.FindFirstValue(JwtRegisteredClaimNames.UniqueName)
        ?? user.FindFirstValue(ClaimTypes.Name);
}
