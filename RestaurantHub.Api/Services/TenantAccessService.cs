using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using RestaurantHub.Api.Data;
using RestaurantHub.Api.Models;

namespace RestaurantHub.Api.Services;

public sealed class TenantAccessService(RestaurantHubContext context, IConfiguration configuration)
{
    public async Task<Usuario?> GetAdminAsync(ClaimsPrincipal principal)
    {
        if (principal.Identity?.IsAuthenticated != true || !principal.IsInRole("Admin") ||
            !int.TryParse(principal.FindFirst(ClaimTypes.NameIdentifier)?.Value, out var id) ||
            !int.TryParse(principal.FindFirst("RestaurantId")?.Value, out var tenant))
            return null;
        return await context.Usuarios.AsNoTracking().FirstOrDefaultAsync(u =>
            u.Id == id && u.RestaurantId == tenant && u.Activo && u.Rol == "Admin");
    }

    public bool IsPlatformAdmin(Usuario actor) =>
        (configuration.GetSection("Security:PlatformAdminUserIds").Get<int[]>() ?? Array.Empty<int>()).Contains(actor.Id);

    public bool CanManage(Usuario actor, int restaurantId) =>
        actor.RestaurantId == restaurantId || IsPlatformAdmin(actor);
}
