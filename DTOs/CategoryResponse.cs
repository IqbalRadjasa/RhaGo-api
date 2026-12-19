namespace RhaGo.Api.DTOs;

public record CategoryResponse (
    int Id,
    string Name,
    string Slug,
    string? Description,
    bool IsActive
);