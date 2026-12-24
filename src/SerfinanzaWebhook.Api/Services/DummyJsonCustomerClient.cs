using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using SerfinanzaWebhook.Api.Models.External;

namespace SerfinanzaWebhook.Api.Services;

public sealed class DummyJsonCustomerClient : ICustomerProductsClient
{
    private readonly HttpClient _httpClient;
    private readonly ILogger<DummyJsonCustomerClient> _logger;

    public DummyJsonCustomerClient(HttpClient httpClient, ILogger<DummyJsonCustomerClient> logger)
    {
        _httpClient = httpClient;
        _logger = logger;
    }

    public async Task<CustomerProductsResult> GetCustomerProductsAsync(
        int customerId,
        CancellationToken cancellationToken = default)
    {
        var stopwatch = Stopwatch.StartNew();

        try
        {
            // 1. Verificar primero si el cliente existe
            using var userResponse = await _httpClient.GetAsync($"users/{customerId}", cancellationToken);

            if (userResponse.StatusCode == HttpStatusCode.NotFound)
            {
                _logger.LogInformation(
                    "Consulta DummyJSON /users/{CustomerId} -> 404 NotFound en {ElapsedMs} ms",
                    customerId, stopwatch.ElapsedMilliseconds);
                return CustomerProductsResult.NotFound();
            }

            if (userResponse.StatusCode == HttpStatusCode.TooManyRequests)
            {
                var retryAfter = userResponse.Headers.RetryAfter?.ToString() ?? "N/A";
                _logger.LogWarning(
                    "Consulta DummyJSON /users/{CustomerId} -> 429 TooManyRequests (Retry-After={RetryAfter}) en {ElapsedMs} ms",
                    customerId, retryAfter, stopwatch.ElapsedMilliseconds);
                return CustomerProductsResult.Failure("rate_limit_exceeded");
            }

            if (!userResponse.IsSuccessStatusCode)
            {
                _logger.LogWarning(
                    "Consulta DummyJSON /users/{CustomerId} falló con status {StatusCode} en {ElapsedMs} ms",
                    customerId, (int)userResponse.StatusCode, stopwatch.ElapsedMilliseconds);
                return CustomerProductsResult.Failure($"users_http_{(int)userResponse.StatusCode}");
            }

            // 2. Solo si el cliente existe, consultar sus carritos/productos
            using var cartsResponse = await _httpClient.GetAsync($"carts/user/{customerId}", cancellationToken);

            if (cartsResponse.StatusCode == HttpStatusCode.TooManyRequests)
            {
                var retryAfter = cartsResponse.Headers.RetryAfter?.ToString() ?? "N/A";
                _logger.LogWarning(
                    "Consulta DummyJSON /carts/user/{CustomerId} -> 429 TooManyRequests (Retry-After={RetryAfter}) en {ElapsedMs} ms",
                    customerId, retryAfter, stopwatch.ElapsedMilliseconds);
                return CustomerProductsResult.Failure("rate_limit_exceeded");
            }

            if (!cartsResponse.IsSuccessStatusCode)
            {
                _logger.LogWarning(
                    "Consulta DummyJSON /carts/user/{CustomerId} falló con status {StatusCode} en {ElapsedMs} ms",
                    customerId, (int)cartsResponse.StatusCode, stopwatch.ElapsedMilliseconds);
                return CustomerProductsResult.Failure($"carts_http_{(int)cartsResponse.StatusCode}");
            }

            var cartsPayload = await cartsResponse.Content.ReadFromJsonAsync<DummyJsonCartsResponse>(
                cancellationToken: cancellationToken);

            if (cartsPayload is null || cartsPayload.Carts.Count == 0)
            {
                _logger.LogInformation(
                    "Consulta DummyJSON cliente {CustomerId} -> 200 OK sin carritos en {ElapsedMs} ms",
                    customerId, stopwatch.ElapsedMilliseconds);
                return CustomerProductsResult.Empty();
            }

            var productLines = cartsPayload.Carts
                .SelectMany(cart => cart.Products ?? [])
                .Select(product => new CustomerProductLine(product.Title, product.Price, product.Quantity))
                .ToList();

            if (productLines.Count == 0)
            {
                _logger.LogInformation(
                    "Consulta DummyJSON cliente {CustomerId} -> 200 OK sin productos en {ElapsedMs} ms",
                    customerId, stopwatch.ElapsedMilliseconds);
                return CustomerProductsResult.Empty();
            }

            _logger.LogInformation(
                "Consulta DummyJSON cliente {CustomerId} -> 200 OK ({ProductCount} productos) en {ElapsedMs} ms",
                customerId, productLines.Count, stopwatch.ElapsedMilliseconds);

            return CustomerProductsResult.WithProducts(productLines);
        }
        catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogError(
                ex,
                "Timeout al consultar DummyJSON para cliente {CustomerId} tras {ElapsedMs} ms",
                customerId, stopwatch.ElapsedMilliseconds);
            return CustomerProductsResult.Failure("timeout");
        }
        catch (HttpRequestException ex)
        {
            _logger.LogError(
                ex,
                "Error de red al consultar DummyJSON para cliente {CustomerId} tras {ElapsedMs} ms",
                customerId, stopwatch.ElapsedMilliseconds);
            return CustomerProductsResult.Failure("network_error");
        }
        catch (JsonException ex)
        {
            _logger.LogError(
                ex,
                "Respuesta JSON inválida desde DummyJSON para cliente {CustomerId} tras {ElapsedMs} ms",
                customerId, stopwatch.ElapsedMilliseconds);
            return CustomerProductsResult.Failure("invalid_json");
        }
    }
}
