namespace RhaGo.Api.DTOs;

public record ProductResponse(
    int Id,
    string Name,
    string Slug,
    string Description,
    decimal Price,
    int StockQuantity,
    string? ImageUrl,
    bool IsActive,
    bool IsFeatured,
    int CategoryId,
    string? CategoryName = null
);