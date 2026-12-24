namespace RhaGo.Api.DTOs;

public record UpdateProductRequest(
    string Name,
    string Slug,
    string Description,
    decimal Price,
    int StockQuantity,
    int CategoryId,
    bool IsActive = true,
    bool IsFeatured = false
);