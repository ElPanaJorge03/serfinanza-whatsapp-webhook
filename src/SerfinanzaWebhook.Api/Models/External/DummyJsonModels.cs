using System.Text.Json.Serialization;

namespace SerfinanzaWebhook.Api.Models.External;

public sealed class DummyJsonUser
{
    [JsonPropertyName("id")]
    public int Id { get; init; }

    [JsonPropertyName("firstName")]
    public string? FirstName { get; init; }

    [JsonPropertyName("lastName")]
    public string? LastName { get; init; }
}

public sealed class DummyJsonCartsResponse
{
    [JsonPropertyName("carts")]
    public List<DummyJsonCart> Carts { get; init; } = [];
}

public sealed class DummyJsonCart
{
    [JsonPropertyName("id")]
    public int Id { get; init; }

    [JsonPropertyName("products")]
    public List<DummyJsonProduct> Products { get; init; } = [];
}

public sealed class DummyJsonProduct
{
    [JsonPropertyName("id")]
    public int Id { get; init; }

    [JsonPropertyName("title")]
    public string Title { get; init; } = string.Empty;

    [JsonPropertyName("price")]
    public decimal Price { get; init; }

    [JsonPropertyName("quantity")]
    public int Quantity { get; init; }
}

public sealed record CustomerProductLine(
    string Title,
    decimal Price,
    int Quantity)
{
    public decimal LineTotal => Price * Quantity;
}

public enum CustomerProductsLookupStatus
{
    FoundWithProducts,
    FoundEmpty,
    UserNotFound,
    ApiError
}

public sealed class CustomerProductsResult
{
    public CustomerProductsLookupStatus Status { get; init; }
    public IReadOnlyList<CustomerProductLine> Products { get; init; } = [];
    public decimal GrandTotal { get; init; }
    public string? ErrorReason { get; init; }

    public static CustomerProductsResult WithProducts(IReadOnlyList<CustomerProductLine> products) => new()
    {
        Status = CustomerProductsLookupStatus.FoundWithProducts,
        Products = products,
        GrandTotal = products.Sum(p => p.LineTotal)
    };

    public static CustomerProductsResult Empty() => new()
    {
        Status = CustomerProductsLookupStatus.FoundEmpty
    };

    public static CustomerProductsResult NotFound() => new()
    {
        Status = CustomerProductsLookupStatus.UserNotFound
    };

    public static CustomerProductsResult Failure(string reason) => new()
    {
        Status = CustomerProductsLookupStatus.ApiError,
        ErrorReason = reason
    };
}
