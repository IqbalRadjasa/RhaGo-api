using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

using RhaGo.Api.DTOs;
using RhaGo.Api.Data;
using RhaGo.Api.Models;
using RhaGo.Api.Services;
using RegisterRequest = RhaGo.Api.DTOs.RegisterRequest;
using System.Drawing;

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

        var (accessToken, accessExpiresAtUtc) = tokenService.CreateAccessToken(user);
        var (rawRefreshToken, refreshTokenhash, refreshExpiresAtUtc) = tokenService.CreateRefreshToken();

        dbContext.RefreshTokens.Add(new RefreshToken
        {
            UserId = user.Id,
            TokenHash = refreshTokenhash,
            ExpiresAtUtc = refreshExpiresAtUtc,
            CreatedAtUtc = DateTime.UtcNow
        });
        await dbContext.SaveChangesAsync();

        return Ok(new
        {
            message = "Login successfully.",
            accessToken,
            accessExpiresAtUtc,
            refreshToken = rawRefreshToken,
            refreshExpiresAtUtc,
            tokenType = "Bearer",
            user = new
            {
                id = user.Id,
                fullname = user.Fullname,
                email = user.Email,
                role = user.Role
            }
        });
    }

    [HttpPost("refresh")]
    public async Task<IActionResult> Refresh([FromBody] RefreshTokenRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.RefreshToken))
        {
            return BadRequest(new {message = "Refresh token is required."});
        }

        var incomingHash = TokenService.HashToken(request.RefreshToken);
        var existingToken = await dbContext.RefreshTokens
            .Include(rt => rt.User)
            .FirstOrDefaultAsync(rt => rt.TokenHash == incomingHash);

        if (existingToken is null || !existingToken.IsActive)
        {
            return Unauthorized(new {message = "Invalid or expired refresh token."});
        }

        var (newAccessToken, accessExpiresAtUtc) = tokenService.CreateAccessToken(existingToken.User);
        var (newRawRefreshToken, newRefreshTokenHash, refreshExpiresAtUtc) = tokenService.CreateRefreshToken();

        existingToken.RevokedAtUtc = DateTime.UtcNow;
        existingToken.ReplacedByTokenHash = newRefreshTokenHash;

        dbContext.RefreshTokens.Add(new RefreshToken
        {
            UserId = existingToken.UserId,
            TokenHash = newRefreshTokenHash,
            ExpiresAtUtc = refreshExpiresAtUtc,
            CreatedAtUtc = DateTime.UtcNow
        });

        await dbContext.SaveChangesAsync();

        return Ok(new
        {
            accessToken = newAccessToken,
            accessExpiresAtUtc,
            refreshToken = newRawRefreshToken,
            refreshExpiresAtUtc,
            tokenType = "Bearer"
        });
    }

    [HttpPost("logout")]
    public async Task<IActionResult> Logout([FromBody] RefreshTokenRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.RefreshToken))
        {
            return BadRequest(new {message = "Refresh token is required."});
        }

        var incomingHash = TokenService.HashToken(request.RefreshToken);
        var existingToken = await dbContext.RefreshTokens
            .FirstOrDefaultAsync(rt => rt.TokenHash == incomingHash);

        if (existingToken is not null && !existingToken.IsRevoked)
        {
            existingToken.RevokedAtUtc = DateTime.UtcNow;
            await dbContext.SaveChangesAsync();
        }

        return Ok(new {message = "Logged out successfully."});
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