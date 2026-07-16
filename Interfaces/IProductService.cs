using ProductCatalogApi.Models;

namespace ProductCatalogApi.Interfaces;

public interface IProductService
{
    Task EnsureCacheLoadedAsync();
    Task<int> LoadFromJsonAsync();
    Task<IReadOnlyCollection<Product>> GetAllAsync();
    Task<Product?> GetByIdAsync(int id);
    Task<Product> CreateAsync(CreateProductRequest request);
    Task<Product?> UpdateAsync(int id, UpdateProductRequest request);
    Task<bool> DeleteAsync(int id);
    Task ClearCacheAsync();
}
