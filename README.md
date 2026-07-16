# Product Catalog API — Redis learning project

This is a .NET 10 ASP.NET Core Web API. It has no database and no Entity Framework: `Data/products.json` is the seed source, while Redis is the runtime store/cache.

## Run it locally

1. Install Redis. On Windows, the simplest supported options are Docker Desktop or WSL:

   ```powershell
   docker run --name product-catalog-redis -p 6379:6379 -d redis:7-alpine
   # Later starts: docker start product-catalog-redis
   ```

   In WSL Ubuntu instead: `sudo apt update; sudo apt install redis-server; sudo service redis-server start`.

2. Verify it responds: `docker exec -it product-catalog-redis redis-cli ping` should print `PONG`.
3. In this project directory, restore and run:

   ```powershell
   dotnet restore
   dotnet run
   ```

4. Open the Swagger URL printed by `dotnet run` (usually `https://localhost:<port>/swagger`). Redis defaults to `localhost:6379`; change `ConnectionStrings:Redis` in `appsettings.json` if needed.

## Endpoints

| HTTP | Route | Result |
|---|---|---|
| POST | `/api/products/load` | Replace the Redis catalogue with the JSON seed data. |
| GET | `/api/products` | Return all Redis products. |
| GET | `/api/products/{id}` | Return one product, or 404. |
| POST | `/api/products` | Create a product and return 201. |
| PUT | `/api/products/{id}` | Update a product, or return 404. |
| DELETE | `/api/products/{id}` | Delete a product and return 204, or 404. |
| DELETE | `/api/products/cache` | Remove all catalogue Redis keys. |
| POST | `/api/products/reload` | Clear and re-seed Redis from `products.json`. |

For POST and PUT, send this body (without `id` for POST):

```json
{ "name": "Tablet", "category": "Electronics", "price": 299.99, "stock": 12 }
```

## Redis data design and commands

This project deliberately uses **Redis strings** rather than a hash. A string lets the whole product be stored exactly as one JSON document, making `StringSetAsync` and `StringGetAsync` natural and keeping serialization simple. A Redis hash is preferable when individual fields must be read or changed independently (`HGET`, `HSET`) and JSON serialization is not desired. The ID set is a small supporting index; it avoids the expensive production anti-pattern of `KEYS catalog:product:*`.

| .NET call | Redis command | Purpose |
|---|---|---|
| `StringSetAsync(key, json, ttl)` | `SET key json EX seconds` | Write one serialized product and give it a 24-hour TTL. A write/update refreshes that expiry. |
| `StringGetAsync(key)` | `GET key` | Retrieve a product JSON string to deserialize. |
| `KeyDeleteAsync(key)` | `DEL key` | Remove a product, or the keys used when clearing the cache. |
| `SetAddAsync(ProductIds, id)` | `SADD catalog:product-ids id` | Add its ID to the listing index. |
| `SetMembersAsync(ProductIds)` | `SMEMBERS catalog:product-ids` | Read IDs before fetching products or calculating the next ID. |
| `SetRemoveAsync(ProductIds, id)` | `SREM catalog:product-ids id` | Remove an ID when its product is deleted or expired. |
| `KeyExistsAsync(key)` | `EXISTS key` | Decide whether the cache has a usable product during automatic reload checks. |

Product keys expire after `Redis:ProductTtlHours` (24 by default). The ID set intentionally has no expiry. When a product has expired, `GET /api/products` removes its stale index entry. If the index is empty—or its first key is missing—the service reloads all 50 seed records automatically on the next request or during startup.

## Architecture and source walkthrough

The project separates HTTP delivery, application behavior, contracts, and infrastructure helpers. All code is asynchronous: every Redis and file I/O operation returns a `Task` and is awaited.

| File | What each part does |
|---|---|
| `ProductCatalogApi.csproj` | Declares the Web SDK, .NET 10 target, nullable checking, implicit framework usings, and the Redis/Swagger packages. |
| `Program.cs` | Creates the host; registers MVC, Swagger, options, the singleton Redis connection, and the product service; creates middleware/routes; then resolves the service and seeds only if Redis is empty before listening. |
| `appsettings.json` | Holds the Redis connection string and configurable product TTL. `abortConnect=false` permits startup when Redis takes a moment to become reachable. |
| `Models/Product.cs` | Defines the stored JSON shape. Data-annotation attributes validate IDs, required text, non-negative price, and stock. |
| `Models/CreateProductRequest.cs` | Defines the POST body and validation rules, intentionally excluding the server-generated ID. |
| `Models/UpdateProductRequest.cs` | Defines the complete PUT body and validates it before the controller calls the service. |
| `Interfaces/IProductService.cs` | The controller's dependency contract. It makes the HTTP layer independent of the Redis implementation. |
| `Helpers/RedisOptions.cs` | A typed representation of the `Redis` configuration section and default TTL. |
| `Helpers/RedisKeys.cs` | Keeps all Redis key naming in one place: one set index and one JSON string per product. |
| `Helpers/ExceptionHandlingMiddleware.cs` | Catches a Redis connection failure as HTTP 503 and unexpected failures as 500, logs both, and returns a safe JSON error. |
| `Services/ProductService.cs` | Implements every use case. It serializes JSON, coordinates concurrent seed requests with `SemaphoreSlim`, reloads an empty cache, manages the Redis set index, and performs CRUD. |
| `Controllers/ProductsController.cs` | Maps the required routes to the service and converts outcomes into 200, 201 + Location, 204, or 404 responses. `[ApiController]` automatically returns 400 for invalid models. |
| `Data/products.json` | The local, human-readable startup/reload seed with 50 unique products. |

### How a request flows

1. `Program.cs` reads `appsettings.json`, connects StackExchange.Redis once, and places `IProductService` in dependency injection.
2. Before serving requests, it calls `EnsureCacheLoadedAsync`. If no usable indexed Redis product exists, `ProductService` reads and validates the JSON file, clears catalogue keys, then batches JSON `SET` calls and ID `SADD` calls.
3. ASP.NET routes a request to `ProductsController`; model validation happens before its action runs.
4. The controller calls the interface. The Redis-backed service reads/writes the JSON string, maintains the set index, and refreshes TTL whenever it saves a product.
5. The controller produces the meaningful status code; the exception middleware turns Redis outages into 503 instead of leaking an exception.

## Useful Redis CLI inspection

```powershell
docker exec -it product-catalog-redis redis-cli
SMEMBERS catalog:product-ids
GET catalog:product:1
TTL catalog:product:1
```

The first command shows the index, the second shows the stored product JSON, and the third shows remaining seconds before expiry.
