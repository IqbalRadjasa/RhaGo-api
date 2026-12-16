namespace RhaGo.Api.DTOs;

public record CreateProductRequest(
    string Name,
    string Slug,
    string Description,
    decimal Price,
    int StockQuantity,
    bool IsActive = true
);