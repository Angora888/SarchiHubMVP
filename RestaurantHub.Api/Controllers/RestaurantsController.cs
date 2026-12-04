using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using RestaurantHub.Api.Data;
using RestaurantHub.Api.Services;
using RestaurantHub.Core.Entities;
namespace RestaurantHub.Api.Controllers;

[ApiController]
[Route("api/[controller]")]

public class RestaurantsController : ControllerBase
{
    private readonly RestaurantHubContext _context;
    private readonly TenantAccessService _access;
    public RestaurantsController(RestaurantHubContext context, TenantAccessService access)
    {
        _context = context;
        _access = access;
    }
    [HttpGet]
    public async Task<ActionResult<IEnumerable<Restaurant>>> GetRestaurants()
    {
        return await _context.Restaurants.ToListAsync();
    }

    public record RestaurantInput(string Name, string? Description, string? Phone, string? Email, string? Address, bool Active = true, string? PublicId = null, bool PermitirPedidosOnline = true);
    [HttpPost]
    [Authorize(Roles = "Admin")]
    public async Task<ActionResult<Restaurant>> CreateRestaurant(RestaurantInput dto)
    {
        var actor = await _access.GetAdminAsync(User);
        if (actor == null || !_access.IsPlatformAdmin(actor)) return Forbid();
        if (string.IsNullOrWhiteSpace(dto.Name)) return BadRequest("Nombre requerido.");
        var restaurant = new Restaurant { Name = dto.Name, Description = dto.Description ?? "", Phone = dto.Phone ?? "", Email = dto.Email ?? "", Address = dto.Address ?? "", Active = dto.Active, PublicId = dto.PublicId ?? "", PermitirPedidosOnline = dto.PermitirPedidosOnline };
        _context.Restaurants.Add(restaurant);
        await _context.SaveChangesAsync();
        return CreatedAtAction(
            nameof(GetRestaurantById),
            new { id = restaurant.Id },
            restaurant);
    }

    [HttpGet("{id}")]
    public async Task<ActionResult<Restaurant>> GetRestaurantById(int id)
    {
        var restaurant = await _context.Restaurants.FindAsync(id);
        if (restaurant == null)
        {
            return NotFound();
        }
        return restaurant;
    }

    [HttpPut("{id}")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> UpdateRestaurant(int id, RestaurantInput dto)
    {
        var actor = await _access.GetAdminAsync(User);
        if (actor == null || !_access.CanManage(actor, id)) return Forbid();
        var restaurant = await _context.Restaurants.FindAsync(id);
        if (restaurant == null) return NotFound();
        if (string.IsNullOrWhiteSpace(dto.Name)) return BadRequest("Nombre requerido.");
        restaurant.Name = dto.Name;
        restaurant.Description = dto.Description ?? "";
        restaurant.Phone = dto.Phone ?? "";
        restaurant.Email = dto.Email ?? "";
        restaurant.Address = dto.Address ?? "";
        if (_access.IsPlatformAdmin(actor))
        {
            restaurant.Active = dto.Active;
            if (dto.PublicId != null) restaurant.PublicId = dto.PublicId;
        }
        await _context.SaveChangesAsync();
        return NoContent();
    }

    [HttpPut("configuracion/pedidos-online")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> ActualizarPedidosOnline(
    [FromBody] ActualizarPedidosOnlineDto dto)
    {
        var actor = await _access.GetAdminAsync(User);
        if (actor == null) return Forbid();
        var restaurantId = actor.RestaurantId;

        var restaurant = await _context.Restaurants
            .FirstOrDefaultAsync(r =>
                r.Id == restaurantId);

        if (restaurant == null)
        {
            return NotFound(
                "Restaurante no encontrado."
            );
        }

        restaurant.PermitirPedidosOnline =
            dto.PermitirPedidosOnline;

        await _context.SaveChangesAsync();

        return Ok(new
        {
            restaurant.Id,
            restaurant.PublicId,
            restaurant.Name,
            restaurant.PermitirPedidosOnline
        });
    }

    [HttpGet("configuracion")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> ObtenerConfiguracion()
    {
        var actor = await _access.GetAdminAsync(User);
        if (actor == null) return Forbid();
        var restaurantId = actor.RestaurantId;

        var restaurant = await _context.Restaurants
            .Where(r => r.Id == restaurantId)
            .Select(r => new
            {
                r.Id,
                r.PublicId,
                r.Name,
                r.PermitirPedidosOnline
            })
            .FirstOrDefaultAsync();

        if (restaurant == null)
        {
            return NotFound(
                "Restaurante no encontrado."
            );
        }

        return Ok(restaurant);
    }

    [HttpDelete("{id}")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> DeleteRestaurant(int id)
    {
        var actor = await _access.GetAdminAsync(User);
        if (actor == null || !_access.IsPlatformAdmin(actor)) return Forbid();
        var restaurant = await _context.Restaurants.FindAsync(id);
        if (restaurant == null)
            return NotFound();
        // Preserve historical orders and related records.
        restaurant.Active = false;
        restaurant.PermitirPedidosOnline = false;
        await _context.SaveChangesAsync();
        return NoContent();
    }

    [HttpPost("{id}/image")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> UploadImage(
   int id,
   IFormFile file)
    {
        var actor = await _access.GetAdminAsync(User);
        if (actor == null || !_access.CanManage(actor, id)) return Forbid();
        var restaurant = await _context.Restaurants.FindAsync(id);
        if (restaurant == null)
            return NotFound();
        if (file == null || file.Length == 0 || file.Length > 5 * 1024 * 1024)
            return BadRequest("Imagen requerida, máximo 5 MB.");
        var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
        if (extension is not (".jpg" or ".jpeg" or ".png" or ".webp"))
            return BadRequest("Formato de imagen no permitido.");
        var folder = Path.Combine(
            Directory.GetCurrentDirectory(),
            "wwwroot",
            "images",
            "restaurants");
        if (!Directory.Exists(folder))
            Directory.CreateDirectory(folder);
        var fileName =
            $"{Guid.NewGuid()}{Path.GetExtension(file.FileName)}";
        var path = Path.Combine(folder, fileName);
        using var stream = new FileStream(path, FileMode.Create);
        await file.CopyToAsync(stream);
        restaurant.ImageUrl =
            $"images/restaurants/{fileName}";
        await _context.SaveChangesAsync();
        return Ok(restaurant.ImageUrl);
    }
}