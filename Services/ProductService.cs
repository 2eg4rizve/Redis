using System.Text.Json;
using Microsoft.Extensions.Options;
using ProductCatalogApi.Helpers;
using ProductCatalogApi.Interfaces;
using ProductCatalogApi.Models;
using StackExchange.Redis;

namespace ProductCatalogApi.Services;

public sealed class ProductService : IProductService
{
    private static readonly SemaphoreSlim LoadLock = new(1, 1);
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly IDatabase _database;
    private readonly IWebHostEnvironment _environment;
    private readonly TimeSpan _ttl;

    public ProductService(IConnectionMultiplexer redis, IWebHostEnvironment environment, IOptions<RedisOptions> options)
    {
        _database = redis.GetDatabase();
        _environment = environment;
        _ttl = TimeSpan.FromHours(options.Value.ProductTtlHours);
    }

    public async Task EnsureCacheLoadedAsync()
    {
        if (await HasUsableProductsAsync()) return;
        await LoadFromJsonAsync();
    }

    public async Task<int> LoadFromJsonAsync()
    {
        await LoadLock.WaitAsync();
        try
        {
            var filePath = Path.Combine(_environment.ContentRootPath, "Data", "products.json");
            if (!File.Exists(filePath)) throw new FileNotFoundException("Seed file was not found.", filePath);
            await using var stream = File.OpenRead(filePath);
            var products = await JsonSerializer.DeserializeAsync<List<Product>>(stream, JsonOptions)
                ?? throw new InvalidDataException("products.json is empty or invalid.");
            if (products.Count == 0 || products.GroupBy(p => p.Id).Any(g => g.Key < 1 || g.Count() > 1))
                throw new InvalidDataException("Products require unique, positive IDs.");

            await ClearCacheCoreAsync();
            var batch = _database.CreateBatch();
            var tasks = new List<Task>(products.Count * 2);
            foreach (var product in products)
            {
                tasks.Add(batch.StringSetAsync(RedisKeys.Product(product.Id), JsonSerializer.Serialize(product, JsonOptions), _ttl));
                tasks.Add(batch.SetAddAsync(RedisKeys.ProductIds, product.Id));
            }
            batch.Execute();
            await Task.WhenAll(tasks);
            return products.Count;
        }
        finally { LoadLock.Release(); }
    }

    public async Task<IReadOnlyCollection<Product>> GetAllAsync()
    {
        await EnsureCacheLoadedAsync();
        var ids = await _database.SetMembersAsync(RedisKeys.ProductIds);
        var products = new List<Product>(ids.Length);
        foreach (var idValue in ids)
        {
            if (!int.TryParse(idValue.ToString(), out var id)) continue;
            var product = await ReadProductAsync(id);
            if (product is not null) products.Add(product);
            else await _database.SetRemoveAsync(RedisKeys.ProductIds, id);
        }
        return products.OrderBy(p => p.Id).ToArray();
    }

    public async Task<Product?> GetByIdAsync(int id)
    {
        await EnsureCacheLoadedAsync();
        return await ReadProductAsync(id);
    }

    public async Task<Product> CreateAsync(CreateProductRequest request)
    {
        await EnsureCacheLoadedAsync();
        var ids = await _database.SetMembersAsync(RedisKeys.ProductIds);
        var id = ids.Select(value => int.TryParse(value.ToString(), out var valueId) ? valueId : 0).DefaultIfEmpty().Max() + 1;
        var product = new Product { Id = id, Name = request.Name, Category = request.Category, Price = request.Price, Stock = request.Stock };
        await SaveProductAsync(product);
        return product;
    }

    public async Task<Product?> UpdateAsync(int id, UpdateProductRequest request)
    {
        await EnsureCacheLoadedAsync();
        if (await ReadProductAsync(id) is null) return null;
        var product = new Product { Id = id, Name = request.Name, Category = request.Category, Price = request.Price, Stock = request.Stock };
        await SaveProductAsync(product);
        return product;
    }

    public async Task<bool> DeleteAsync(int id)
    {
        await EnsureCacheLoadedAsync();
        var deleted = await _database.KeyDeleteAsync(RedisKeys.Product(id));
        if (deleted) await _database.SetRemoveAsync(RedisKeys.ProductIds, id);
        return deleted;
    }

    public Task ClearCacheAsync() => ClearCacheCoreAsync();

    private async Task SaveProductAsync(Product product)
    {
        await _database.StringSetAsync(RedisKeys.Product(product.Id), JsonSerializer.Serialize(product, JsonOptions), _ttl);
        await _database.SetAddAsync(RedisKeys.ProductIds, product.Id);
    }

    private async Task<Product?> ReadProductAsync(int id)
    {
        var json = await _database.StringGetAsync(RedisKeys.Product(id));
        return json.IsNullOrEmpty ? null : JsonSerializer.Deserialize<Product>(json.ToString(), JsonOptions);
    }

    private async Task<bool> HasUsableProductsAsync()
    {
        var ids = await _database.SetMembersAsync(RedisKeys.ProductIds);
        return ids.Length > 0 && await _database.KeyExistsAsync(RedisKeys.Product(ids[0].ToString()));
    }

    private async Task ClearCacheCoreAsync()
    {
        var ids = await _database.SetMembersAsync(RedisKeys.ProductIds);
        var keys = ids.Select(id => (RedisKey)RedisKeys.Product(id.ToString())).Append((RedisKey)RedisKeys.ProductIds).ToArray();
        if (keys.Length > 0) await _database.KeyDeleteAsync(keys);
    }
}
