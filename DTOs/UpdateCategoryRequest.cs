namespace RhaGo.Api.DTOs;

public record UpdateCategoryRequest (
    string Name,
    string Slug,
    string Description,
    bool IsActive
);