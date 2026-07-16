namespace ProductCatalogApi.Helpers;

public static class RedisKeys
{
    public const string ProductIds = "catalog:product-ids";
    public static string Product(object id) => $"catalog:product:{id}";
}
