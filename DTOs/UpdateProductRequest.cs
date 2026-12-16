namespace RhaGo.Api.DTOs;

public record UpdateProductRequest(
    string Name,
    string Slug,
    string Description,
    decimal Price,
    int StockQuantity,
    bool IsActive
);