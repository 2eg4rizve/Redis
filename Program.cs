using ProductCatalogApi.Helpers;
using ProductCatalogApi.Interfaces;
using ProductCatalogApi.Services;
using StackExchange.Redis;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
builder.Services.Configure<RedisOptions>(builder.Configuration.GetSection(RedisOptions.SectionName));

var redisConnection = builder.Configuration.GetConnectionString("Redis")
    ?? throw new InvalidOperationException("Connection string 'Redis' is missing.");
builder.Services.AddSingleton<IConnectionMultiplexer>(_ => ConnectionMultiplexer.Connect(redisConnection));
builder.Services.AddSingleton<IProductService, ProductService>();

var app = builder.Build();

app.UseMiddleware<ExceptionHandlingMiddleware>();
app.UseSwagger();
app.UseSwaggerUI();
app.UseHttpsRedirection();
app.MapControllers();

// Seed only when the Redis catalogue has no usable product keys; existing cache is preserved.
using (var scope = app.Services.CreateScope())
{
    var products = scope.ServiceProvider.GetRequiredService<IProductService>();
    await products.EnsureCacheLoadedAsync();
}

await app.RunAsync();
