using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

using RhaGo.Api.DTOs;
using RhaGo.Api.Data;
using RhaGo.Api.Models;
using RhaGo.Api.Services;
using RegisterRequest = RhaGo.Api.DTOs.RegisterRequest;

namespace RhaGo.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public class AuthController(AppDbContext dbContext, TokenService tokenService) : ControllerBase
{
    private static readonly List<User> Users = [];
    private readonly PasswordHasher<User> _passwordHasher = new();

    [HttpPost("register")]
    public async Task<IActionResult> Register([FromBody] RegisterRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Fullname) ||
            string.IsNullOrWhiteSpace(request.Email) ||
            string.IsNullOrWhiteSpace(request.Password))
        {
            return BadRequest(new { message = "Email and password are required." });
        }

        var normalizedEmail = request.Email.Trim().ToLowerInvariant();
        if (Users.Any(u => u.Email == normalizedEmail))
        {
            return Conflict(new { message = "Email is already registered." });
        }

        var user = new User
        {
            Fullname = request.Fullname.Trim(),
            Email = normalizedEmail,
            Role = "Customer"
        };
        user.PasswordHash = _passwordHasher.HashPassword(user, request.Password);
        
        dbContext.Users.Add(user);
        await dbContext.SaveChangesAsync();

        return Created(string.Empty, new
        {
            id = user.Id,
            fullName = user.Fullname,
            email = user.Email,
            role = user.Role
        });
    }

    [HttpPost("login")]
    public async Task<IActionResult> Login([FromBody] LoginRequest request)
    {
        var normalizedEmail = request.Email.Trim().ToLowerInvariant();
        var user = await dbContext.Users.FirstOrDefaultAsync(u => u.Email == normalizedEmail);
        if (user is null)
        {
            return Unauthorized(new { message = "Invalid email or password." });
        }

        var result = _passwordHasher.VerifyHashedPassword(user, user.PasswordHash, request.Password);
        if (result == PasswordVerificationResult.Failed)
        {
            return Unauthorized(new { message = "Invalid email or password." });
        }

        var (accessToken, expireAtUtc) = tokenService.CreateAccessToken(user);

        return Ok(new
        {
            message = "Login successful.",
            accessToken,
            tokenType = "Bearer",
            expireAtUtc,
            user = new
            {
                id = user.Id,
                fullname = user.Fullname,
                email = user.Email,
                role = user.Role
            }
        });
    }

    [Authorize]
    [HttpGet("me")]
    public IActionResult Me()
    {
        var userId = User.FindFirst("sub")?.Value;
        var email = User.FindFirst("email")?.Value;
        var role = User.FindFirst("role")?.Value;

        return Ok(new
        {
            userId,
            email,
            role
        });
    }
}