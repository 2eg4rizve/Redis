namespace ProductCatalogApi.Helpers;

public sealed class RedisOptions
{
    public const string SectionName = "Redis";
    public int ProductTtlHours { get; init; } = 24;
}
