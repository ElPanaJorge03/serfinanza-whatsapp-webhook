using System.Net;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using SerfinanzaWebhook.Api.Models.External;
using SerfinanzaWebhook.Api.Services;

namespace SerfinanzaWebhook.Tests;

public class DummyJsonCustomerClientTests
{
    [Fact]
    public async Task GetCustomerProductsAsync_CallsUsersThenCarts_AndCalculatesLineAndGrandTotals()
    {
        var requestedPaths = new List<string>();
        var handler = new StubHttpMessageHandler((request, _) =>
        {
            var path = request.RequestUri!.AbsolutePath;
            requestedPaths.Add(path);

            if (path == "/users/1")
            {
                return Task.FromResult(JsonResponse(HttpStatusCode.OK, """{"id":1,"firstName":"Emily"}"""));
            }

            if (path == "/carts/user/1")
            {
                return Task.FromResult(JsonResponse(HttpStatusCode.OK, """
                {
                  "carts": [
                    {
                      "id": 1,
                      "products": [
                        { "id": 10, "title": "Blue Frock", "price": 29.99, "quantity": 4 },
                        { "id": 11, "title": "iPhone 6", "price": 299.99, "quantity": 2 }
                      ]
                    },
                    {
                      "id": 2,
                      "products": [
                        { "id": 12, "title": "Baseball Ball", "price": 8.50, "quantity": 2 }
                      ]
                    }
                  ]
                }
                """));
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        });

        var client = CreateClient(handler);
        var result = await client.GetCustomerProductsAsync(1);

        Assert.Equal(new[] { "/users/1", "/carts/user/1" }, requestedPaths);
        Assert.Equal(CustomerProductsLookupStatus.FoundWithProducts, result.Status);
        Assert.Equal(3, result.Products.Count);
        Assert.Equal(119.96m, result.Products[0].LineTotal);
        Assert.Equal(599.98m, result.Products[1].LineTotal);
        Assert.Equal(17.00m, result.Products[2].LineTotal);
        Assert.Equal(736.94m, result.GrandTotal);
    }

    [Fact]
    public async Task GetCustomerProductsAsync_WhenUserReturns404_DoesNotCallCartsAndReturnsUserNotFound()
    {
        var requestedPaths = new List<string>();
        var handler = new StubHttpMessageHandler((request, _) =>
        {
            requestedPaths.Add(request.RequestUri!.AbsolutePath);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        });

        var client = CreateClient(handler);
        var result = await client.GetCustomerProductsAsync(99999);

        Assert.Equal(new[] { "/users/99999" }, requestedPaths);
        Assert.Equal(CustomerProductsLookupStatus.UserNotFound, result.Status);
    }

    [Fact]
    public async Task GetCustomerProductsAsync_WhenCartsEmpty_ReturnsFoundEmpty()
    {
        var handler = new StubHttpMessageHandler((request, _) =>
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path == "/users/2")
            {
                return Task.FromResult(JsonResponse(HttpStatusCode.OK, """{"id":2,"firstName":"Carlos"}"""));
            }

            return Task.FromResult(JsonResponse(HttpStatusCode.OK, """{"carts":[]}"""));
        });

        var client = CreateClient(handler);
        var result = await client.GetCustomerProductsAsync(2);

        Assert.Equal(CustomerProductsLookupStatus.FoundEmpty, result.Status);
    }

    [Fact]
    public async Task GetCustomerProductsAsync_WhenApiReturns429Or500_ReturnsApiError()
    {
        var handler429 = new StubHttpMessageHandler((_, _) =>
        {
            var resp = JsonResponse(HttpStatusCode.TooManyRequests, """{"error":"rate_limit_exceeded"}""");
            resp.Headers.Add("Retry-After", "30");
            return Task.FromResult(resp);
        });

        var result429 = await CreateClient(handler429).GetCustomerProductsAsync(1);
        Assert.Equal(CustomerProductsLookupStatus.ApiError, result429.Status);
        Assert.Equal("rate_limit_exceeded", result429.ErrorReason);

        var handler500 = new StubHttpMessageHandler((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.InternalServerError)));

        var result500 = await CreateClient(handler500).GetCustomerProductsAsync(1);
        Assert.Equal(CustomerProductsLookupStatus.ApiError, result500.Status);
    }

    [Fact]
    public async Task GetCustomerProductsAsync_WhenTimeoutOccurs_ReturnsApiError()
    {
        var handler = new StubHttpMessageHandler((_, _) =>
            throw new TaskCanceledException("The request timed out."));

        var client = CreateClient(handler);
        var result = await client.GetCustomerProductsAsync(1);

        Assert.Equal(CustomerProductsLookupStatus.ApiError, result.Status);
        Assert.Equal("timeout", result.ErrorReason);
    }

    [Fact]
    public async Task GetCustomerProductsAsync_WhenNetworkFails_ReturnsApiError()
    {
        var handler = new StubHttpMessageHandler((_, _) =>
            throw new HttpRequestException("No such host"));

        var client = CreateClient(handler);
        var result = await client.GetCustomerProductsAsync(1);

        Assert.Equal(CustomerProductsLookupStatus.ApiError, result.Status);
        Assert.Equal("network_error", result.ErrorReason);
    }

    private static DummyJsonCustomerClient CreateClient(HttpMessageHandler handler)
    {
        var httpClient = new HttpClient(handler)
        {
            BaseAddress = new Uri("https://dummyjson.com/")
        };
        return new DummyJsonCustomerClient(httpClient, NullLogger<DummyJsonCustomerClient>.Instance);
    }

    private static HttpResponseMessage JsonResponse(HttpStatusCode statusCode, string json)
        => new(statusCode)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        };

    private sealed class StubHttpMessageHandler(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handler) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) => handler(request, cancellationToken);
    }
}
