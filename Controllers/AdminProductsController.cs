using System.Drawing;
using System.Runtime;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Authentication.OAuth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using RhaGo.Api.Data;
using RhaGo.Api.DTOs;
using RhaGo.Api.Models;

namespace RhaGo.Api.Controllers;

[ApiController]
[Route("api/admin/products")]
[Authorize(Roles = "Admin")]
public class AdminProductsController(
    AppDbContext dbContext,
    IWebHostEnvironment environment) : ControllerBase
{
    private static readonly HashSet<string> AllowedExtensions =
    new(StringComparer.OrdinalIgnoreCase) { ".jpg", ".jpeg", ".png", ".webp" };

    private const long MaxFileSizeBytes = 5 * 1024 * 1024; // 5 MB

    [HttpPost]
    public async Task<ActionResult<ProductResponse>> CreateProduct([FromBody] CreateProductRequest request)
    {
        var normalizedSlug = request.Slug.Trim().ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(request.Name) || string.IsNullOrWhiteSpace(normalizedSlug))
        {
            return BadRequest(new { message = "Name and slug are required." });
        }

        if (request.Price < 0 || request.StockQuantity < 0)
        {
            return BadRequest(new { message = "Price and stock quantity cannot be negative." });
        }

        var slugExist = await dbContext.Products.AnyAsync(p => p.Slug == normalizedSlug);
        if (slugExist)
        {
            return Conflict(new { message = "A product with this slug already exists." });
        }

        var categoryExist = await dbContext.Categories.AnyAsync(c => c.Id == request.CategoryId && c.IsActive);
        if (!categoryExist)
            return BadRequest(new { message = "Selected category does not exist or is inactive" });

        var featuredProduct = await dbContext.Products.CountAsync(p => p.IsFeatured == true);
        if (featuredProduct == 10)
            return Conflict(new {message = "Cannot adding another product more than 10 to featured"});

        var product = new Product
        {
            Name = request.Name.Trim(),
            Slug = normalizedSlug,
            Description = request.Description.Trim(),
            Price = request.Price,
            StockQuantity = request.StockQuantity,
            CategoryId = request.CategoryId,
            IsActive = request.IsActive,
            IsFeatured = request.IsFeatured,
        };

        dbContext.Products.Add(product);
        await dbContext.SaveChangesAsync();

        var response = ToResponse(product);

        return CreatedAtAction(nameof(GetProductById), new { id = product.Id }, response);
    }

    [HttpGet]
    public async Task<ActionResult<PagedResponse<ProductResponse>>> GetAllProduct(
        [FromQuery] string? search = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 10)
    {
        if (page < 1) page = 1;
        if (pageSize < 1) pageSize = 10;
        if (pageSize > 15) pageSize = 50;

        var query = dbContext.Products
            .AsNoTracking();

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(p =>
                p.Name.ToLower().Contains(term) ||
                p.Description.ToLower().Contains(term));
        }

        var totalCount = await query.CountAsync();
        var totalPages = totalCount == 0 ? 0 : (int)Math.Ceiling(totalCount / (double)pageSize);

        var items = await query
            .OrderBy(p => p.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(p => new ProductResponse(
                p.Id,
                p.Name,
                p.Slug,
                p.Description,
                p.Price,
                p.StockQuantity,
                p.ImageUrl,
                p.IsActive,
                p.IsFeatured,
                p.Category.Id,
                p.Category.Name))
            .ToListAsync();

        var response = new PagedResponse<ProductResponse>(
            Items: items,
            Page: page,
            PageSize: pageSize,
            TotalCount: totalCount,
            TotalPages: totalPages
        );

        return Ok(response);
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<ProductResponse>> GetProductById(int id)
    {
        var product = await dbContext.Products
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == id);

        if (product is null)
        {
            return NotFound(new { message = "Product not found." });
        }

        return Ok(ToResponse(product));
    }

    [HttpPut("{id:int}")]
    public async Task<ActionResult<ProductResponse>> UpdateProduct(int id, [FromBody] UpdateProductRequest request)
    {
        var product = await dbContext.Products.FirstOrDefaultAsync(p => p.Id == id);
        if (product is null)
        {
            return NotFound(new { message = "Product not found." });
        }

        var normalizedSlug = request.Slug.Trim().ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(request.Name) || string.IsNullOrWhiteSpace(normalizedSlug))
        {
            return BadRequest(new { message = "Name and slug are required." });
        }

        if (request.Price < 0 || request.StockQuantity < 0)
        {
            return BadRequest(new { message = "Price and stock quantity cannot be negative." });
        }

        var slugTakenByOther = await dbContext.Products.AnyAsync(p => p.Slug == normalizedSlug && p.Id != id);
        if (slugTakenByOther)
        {
            return Conflict(new { message = "Another product already uses this slug." });
        }
        
        var featuredProduct = await dbContext.Products.CountAsync(p => p.IsFeatured == true && p.IsActive == true);
        if (featuredProduct == 10)
            return Conflict(new {message = "Cannot add another featured product more than 10."});

        product.Name = request.Name.Trim();
        product.Slug = normalizedSlug;
        product.Description = request.Description.Trim();
        product.Price = request.Price;
        product.StockQuantity = request.StockQuantity;
        product.IsActive = request.IsActive;
        product.IsFeatured = request.IsFeatured;

        await dbContext.SaveChangesAsync();
        return Ok(ToResponse(product));
    }

    [HttpPost("{id:int}/image")]
    [Consumes("multipart/form-data")]
    public async Task<ActionResult<ProductResponse>> UploadImage(
        int id,
        [FromForm] UploadProductImageRequest request)
    {
        var file = request.Image;
        if (file is null || file.Length == 0)
        {
            return BadRequest(new { message = "An image file is required." });
        }

        if (file.Length > MaxFileSizeBytes)
        {
            return BadRequest(new { message = "Image size must be 5 MB or less." });
        }

        var extension = Path.GetExtension(file.FileName);
        if (string.IsNullOrWhiteSpace(extension) || !AllowedExtensions.Contains(extension))
        {
            return BadRequest(new { message = "Only .jpg, .jpeg, .png, and .webp files are allowed." });
        }

        var product = await dbContext.Products.FirstOrDefaultAsync(p => p.Id == id);
        if (product is null)
        {
            return NotFound(new { message = "Product not found." });
        }

        var webRoot = environment.WebRootPath ?? Path.Combine(environment.ContentRootPath, "wwwroot");
        var uploadsFolder = Path.Combine(webRoot, "uploads", "products");
        Directory.CreateDirectory(uploadsFolder);

        var oldImageUrl = product.ImageUrl;

        var fileName = $"{Guid.NewGuid()}{extension.ToLowerInvariant()}";
        var fullPath = Path.Combine(uploadsFolder, fileName);

        await using (var stream = new FileStream(fullPath, FileMode.Create))
        {
            await file.CopyToAsync(stream);
        }


        product.ImageUrl = $"/uploads/products/{fileName}";
        await dbContext.SaveChangesAsync();

        DeleteProductImageFile(oldImageUrl);

        return Ok(ToResponse(product));
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> DeleteProduct(int id)
    {
        var product = await dbContext.Products.FirstOrDefaultAsync(p => p.Id == id);
        if (product is null)
        {
            return NotFound(new { message = "Product not found." });
        }

        var imageUrlToDelete = product.ImageUrl;

        dbContext.Products.Remove(product);
        await dbContext.SaveChangesAsync();

        DeleteProductImageFile(imageUrlToDelete);

        return NoContent();
    }

    private void DeleteProductImageFile(string? imageUrl)
    {
        if (string.IsNullOrWhiteSpace(imageUrl))
        {
            return;
        }

        var webRoot = environment.WebRootPath ?? Path.Combine(environment.ContentRootPath, "wwwroot");
        var uploadFolder = Path.GetFullPath(Path.Combine(webRoot, "uploads", "products"));

        var relativePath = imageUrl.TrimStart('/', '\\').Replace('\\', '/');
        var fileName = Path.GetFileName(relativePath);
        if (string.IsNullOrWhiteSpace(fileName))
        {
            return;
        }

        var fullPath = Path.GetFullPath(Path.Combine(uploadFolder, fileName));
        if (!fullPath.StartsWith(uploadFolder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        if (System.IO.File.Exists(fullPath))
        {
            System.IO.File.Delete(fullPath);
        }
    }

    [HttpPut("{id:int}/status/active")]
    public async Task<ActionResult<ProductResponse>> UpdateActiveStatus(int id, [FromBody] UpdateProductActiveStatusRequest request)
    {
        var product = await dbContext.Products.FirstOrDefaultAsync(p => p.Id == id);
        if (product is null)
        {
            return NotFound(new { message = "Product not found." });
        }

        product.IsActive = request.IsActive;

        await dbContext.SaveChangesAsync();
        return Ok(ToResponse(product));
    }

    [HttpPut("{id:int}/status/featured")]
    public async Task<ActionResult<ProductResponse>> UpdateFeaturedStatus(int id, [FromBody] UpdateProductFeaturedStatusRequest request)
    {
        var product = await dbContext.Products.FirstOrDefaultAsync(p => p.Id == id);
        if (product is null)
        {
            return NotFound(new { message = "Product not found." });
        }
        
        var featuredProduct = await dbContext.Products.CountAsync(p => p.IsFeatured == true);
        if (featuredProduct == 10)
            return Conflict(new {message = "Cannot adding another product more than 10 to featured."});

        product.IsFeatured = request.IsFeatured;

        await dbContext.SaveChangesAsync();
        return Ok(ToResponse(product));
    }

    private static ProductResponse ToResponse(Product product) =>
        new(
            product.Id,
            product.Name,
            product.Slug,
            product.Description,
            product.Price,
            product.StockQuantity,
            product.ImageUrl,
            product.IsActive,
            product.IsFeatured,
            product.CategoryId
        );
}