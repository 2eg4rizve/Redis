using System.ComponentModel.DataAnnotations;

namespace ProductCatalogApi.Models;

public sealed class Product
{
    [Range(1, int.MaxValue)]
    public int Id { get; init; }

    [Required, StringLength(100)]
    public required string Name { get; init; }

    [Required, StringLength(100)]
    public required string Category { get; init; }

    [Range(0, double.MaxValue)]
    public decimal Price { get; init; }

    [Range(0, int.MaxValue)]
    public int Stock { get; init; }
}
