using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using RhaGo.Api.Data;
using RhaGo.Api.DTOs;
using RhaGo.Api.Models;

namespace RhaGo.Api.Controllers;

[ApiController]
[Route("api/admin/categories")]
[Authorize(Roles = "Admin")]
public class AdminCategoriesController(AppDbContext dbContext) : ControllerBase
{
    [HttpPost]
    public async Task<ActionResult<CategoryResponse>> CreateCategory([FromBody] CreateCategoryRequest request)
    {
        var normalizedSlug = request.Slug.Trim().ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(request.Name) || string.IsNullOrWhiteSpace(normalizedSlug))
        {
            return BadRequest(new { message = "Name and slug are required." });
        }

        var slugExist = await dbContext.Categories.AnyAsync(c => c.Slug == normalizedSlug);
        if (slugExist)
        {
            return Conflict(new { message = "A category with this slug already exists." });
        }

        var category = new Category
        {
            Name = request.Name,
            Slug = normalizedSlug,
            Description = request.Description,
            IsActive = request.IsActive
        };

        dbContext.Categories.Add(category);
        await dbContext.SaveChangesAsync();

        var response = new CategoryResponse(
            Id: category.Id,
            Name: category.Name,
            Slug: category.Slug,
            Description: category.Description,
            IsActive: category.IsActive
        );

        return Ok(response);
    }

    [HttpGet]
    public async Task<ActionResult<PagedResponse<CategoryResponse>>> GetCategories(
        [FromQuery] string? search = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 10)
    {
        if (page < 1) page = 1;
        if (pageSize < 1) pageSize = 10;
        if (pageSize > 15) pageSize = 50;

        var query = dbContext.Categories
            .AsNoTracking();

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(p =>
                p.Name.ToLower().Contains(term) ||
                p.Slug.ToLower().Contains(term) ||
                p.Description.ToLower().Contains(term));
        }

        var totalCount = await query.CountAsync();
        var totalPages = totalCount == 0 ? 0 : (int)Math.Ceiling(totalCount / (double)pageSize);

        var items = await query
            .OrderBy(c => c.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(c => new CategoryResponse(
                c.Id,
                c.Name,
                c.Slug,
                c.Description,
                c.IsActive))
            .ToListAsync();


        var response = new PagedResponse<CategoryResponse>(
            Items: items,
            Page: page,
            PageSize: pageSize,
            TotalCount: totalCount,
            TotalPages: totalPages
        );

        return Ok(response);
    }

    [HttpPut("{id:int}")]
    public async Task<ActionResult<CategoryResponse>> UpdateCategory(int id, [FromBody] UpdateCategoryRequest request)
    {
        var category = await dbContext.Categories.FirstOrDefaultAsync(c => c.Id == id);
        if (category is null)
            return NotFound(new { message = "Category not found" });


        var normalizedSlug = request.Slug.Trim().ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(request.Name) || string.IsNullOrWhiteSpace(normalizedSlug))
        {
            return BadRequest(new { message = "Name and slug are required." });
        }

        var slugTakenByOther = await dbContext.Categories.AnyAsync(c => c.Slug == normalizedSlug && c.Id != id);
        if (slugTakenByOther)
        {
            return Conflict(new { message = "Another category already uses this slug." });
        }

        category.Name = request.Name;
        category.Slug = normalizedSlug;
        category.Description = request.Description;
        category.IsActive = request.IsActive;

        await dbContext.SaveChangesAsync();
        return Ok(ToResponse(category));
    }

    [HttpDelete("{id:int}")]
        public async Task<IActionResult> DeleteCategory(int id)
    {
        var category = await dbContext.Categories.FirstOrDefaultAsync(c => c.Id == id);
        if (category is null)
            return NotFound(new { message = "Category not found" });

        dbContext.Categories.Remove(category);
        await dbContext.SaveChangesAsync();

        return NoContent();
    }

    private static CategoryResponse ToResponse(Category category) =>
    new(
        category.Id,
        category.Name,
        category.Slug,
        category.Description,
        category.IsActive
    );
}