using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using RestaurantHub.Api.Data;
using RestaurantHub.Api.DTOs;
using RestaurantHub.Api.Models;
using System.Security.Claims;

namespace RestaurantHub.Api.Controllers;

[ApiController]
[Authorize(Roles = "Admin")]
[Route("api/[controller]")]
public class UsuariosController : ControllerBase
{
    private readonly RestaurantHubContext _context;
    private readonly IConfiguration _configuration;
    public UsuariosController(RestaurantHubContext context, IConfiguration configuration)
    {
        _context = context;
        _configuration = configuration;
    }

    // Global administration is explicitly provisioned by trusted server configuration.
    private async Task<Usuario?> Actor() =>
        int.TryParse(User.FindFirst(ClaimTypes.NameIdentifier)?.Value, out var id)
        && int.TryParse(User.FindFirst("RestaurantId")?.Value, out var tenant)
        ? await _context.Usuarios.AsNoTracking().FirstOrDefaultAsync(u =>
            u.Id == id && u.RestaurantId == tenant && u.Activo && u.Rol == "Admin")
        : null;

    private bool Global(Usuario actor) =>
        (_configuration.GetSection("Security:PlatformAdminUserIds").Get<int[]>() ?? Array.Empty<int>()).Contains(actor.Id);

    private static bool ValidRole(string role) => role is "Admin" or "Cliente" or "Mesero";
    private static object Safe(Usuario u) => new { u.Id, u.Nombre, u.Apellidos, u.Correo, u.Rol, u.RestaurantId, u.Activo };

    public record CreateUser(string Nombre, string Correo, string Password, string Rol, int RestaurantId, string? Apellidos);

    [HttpGet]
    [HttpGet("admin")]
    public async Task<IActionResult> GetUsuarios()
    {
        var actor = await Actor();
        if (actor == null) return Forbid();
        var global = Global(actor);
        var users = await _context.Usuarios.AsNoTracking()
            .Where(u => global || u.RestaurantId == actor.RestaurantId)
            .OrderBy(u => u.Nombre)
            .Select(u => new { u.Id, u.Nombre, u.Apellidos, u.Correo, u.Rol, u.RestaurantId, u.Activo,
                Restaurante = u.Restaurant!.Name }).ToListAsync();
        return Ok(users);
    }

    [HttpGet("{id:int}")]
    public async Task<IActionResult> GetUsuario(int id)
    {
        var actor = await Actor();
        if (actor == null) return Forbid();
        var global = Global(actor);
        var user = await _context.Usuarios.AsNoTracking().FirstOrDefaultAsync(u =>
            u.Id == id && (global || u.RestaurantId == actor.RestaurantId));
        return user == null ? NotFound() : Ok(Safe(user));
    }

    [HttpPost]
    public async Task<IActionResult> CrearUsuario(CreateUser dto)
    {
        var actor = await Actor();
        if (actor == null) return Forbid();
        if (!Global(actor) && dto.RestaurantId != actor.RestaurantId) return Forbid();
        if (!ValidRole(dto.Rol) || string.IsNullOrWhiteSpace(dto.Nombre) ||
            string.IsNullOrWhiteSpace(dto.Correo) || string.IsNullOrWhiteSpace(dto.Password))
            return BadRequest("Datos de usuario inválidos.");
        if (!await _context.Restaurants.AnyAsync(r => r.Id == dto.RestaurantId)) return BadRequest("Restaurante inválido.");
        var user = new Usuario { Nombre = dto.Nombre, Apellidos = dto.Apellidos ?? "", Correo = dto.Correo,
            Password = BCrypt.Net.BCrypt.HashPassword(dto.Password), Rol = dto.Rol, RestaurantId = dto.RestaurantId, Activo = true };
        _context.Usuarios.Add(user);
        await _context.SaveChangesAsync();
        return CreatedAtAction(nameof(GetUsuario), new { id = user.Id }, Safe(user));
    }

    [HttpPut("{id:int}")]
    public async Task<IActionResult> ActualizarUsuario(int id, UsuarioUpdateDto dto)
    {
        var actor = await Actor();
        if (actor == null) return Forbid();
        var global = Global(actor);
        var user = await _context.Usuarios.FirstOrDefaultAsync(u => u.Id == id && (global || u.RestaurantId == actor.RestaurantId));
        if (user == null) return NotFound();
        if (!global && (dto.RestaurantId != actor.RestaurantId || Global(user))) return Forbid();
        if (!ValidRole(dto.Rol) || string.IsNullOrWhiteSpace(dto.Nombre) || string.IsNullOrWhiteSpace(dto.Correo))
            return BadRequest("Datos de usuario inválidos.");
        if (id == actor.Id && (!dto.Activo || dto.Rol != "Admin" || dto.RestaurantId != actor.RestaurantId))
            return BadRequest("No puede desactivar o cambiar su propio acceso administrativo.");
        if (!await _context.Restaurants.AnyAsync(r => r.Id == dto.RestaurantId)) return BadRequest("Restaurante inválido.");
        user.Nombre = dto.Nombre; user.Correo = dto.Correo; user.Rol = dto.Rol;
        user.RestaurantId = dto.RestaurantId; user.Activo = dto.Activo;
        await _context.SaveChangesAsync();
        return Ok();
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> EliminarUsuario(int id)
    {
        var actor = await Actor();
        if (actor == null) return Forbid();
        var global = Global(actor);
        var user = await _context.Usuarios.FirstOrDefaultAsync(u => u.Id == id && (global || u.RestaurantId == actor.RestaurantId));
        if (user == null) return NotFound();
        if (id == actor.Id || Global(user)) return Forbid();
        _context.Usuarios.Remove(user);
        await _context.SaveChangesAsync();
        return NoContent();
    }

    [HttpPost("{id:int}/reset-password")]
    public async Task<IActionResult> ResetPassword(int id)
    {
        var actor = await Actor();
        if (actor == null) return Forbid();
        var global = Global(actor);
        var user = await _context.Usuarios.FirstOrDefaultAsync(u => u.Id == id && u.Rol == "Cliente" &&
            (global || u.RestaurantId == actor.RestaurantId));
        if (user == null) return NotFound();
        if (Global(user)) return Forbid();
        const string chars = "ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz23456789";
        var temporaryPassword = new string(Enumerable.Range(0, 20).Select(_ =>
            chars[System.Security.Cryptography.RandomNumberGenerator.GetInt32(chars.Length)]).ToArray());
        user.Password = BCrypt.Net.BCrypt.HashPassword(temporaryPassword);
        await _context.SaveChangesAsync();
        Response.Headers.CacheControl = "no-store";
        return Ok(new { temporaryPassword });
    }
}
