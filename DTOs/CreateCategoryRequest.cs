namespace RhaGo.Api.DTOs;

public record CreateCategoryRequest (
    string Name,
    string Slug,
    string Description,
    bool IsActive = true
);