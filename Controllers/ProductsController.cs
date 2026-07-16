using Microsoft.AspNetCore.Mvc;
using ProductCatalogApi.Interfaces;
using ProductCatalogApi.Models;

namespace ProductCatalogApi.Controllers;

[ApiController]
[Route("api/products")]
public sealed class ProductsController(IProductService products) : ControllerBase
{
    [HttpPost("load")]
    public async Task<ActionResult<object>> Load() => Ok(new { message = "Products loaded into Redis.", count = await products.LoadFromJsonAsync() });

    [HttpGet]
    public async Task<ActionResult<IReadOnlyCollection<Product>>> GetAll() => Ok(await products.GetAllAsync());

    [HttpGet("{id:int}")]
    public async Task<ActionResult<Product>> GetById(int id)
    {
        var product = await products.GetByIdAsync(id);
        return product is null ? NotFound(new { message = $"Product {id} was not found." }) : Ok(product);
    }

    [HttpPost]
    public async Task<ActionResult<Product>> Create(CreateProductRequest request)
    {
        var product = await products.CreateAsync(request);
        return CreatedAtAction(nameof(GetById), new { id = product.Id }, product);
    }

    [HttpPut("{id:int}")]
    public async Task<ActionResult<Product>> Update(int id, UpdateProductRequest request)
    {
        var product = await products.UpdateAsync(id, request);
        return product is null ? NotFound(new { message = $"Product {id} was not found." }) : Ok(product);
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id) => await products.DeleteAsync(id) ? NoContent() : NotFound(new { message = $"Product {id} was not found." });

    [HttpDelete("cache")]
    public async Task<ActionResult<object>> ClearCache()
    {
        await products.ClearCacheAsync();
        return Ok(new { message = "Redis product cache cleared." });
    }

    [HttpPost("reload")]
    public async Task<ActionResult<object>> Reload() => Ok(new { message = "Products reloaded from JSON into Redis.", count = await products.LoadFromJsonAsync() });
}
