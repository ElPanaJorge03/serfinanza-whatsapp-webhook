using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using SerfinanzaWebhook.Api.Models;
using SerfinanzaWebhook.Api.Models.External;
using SerfinanzaWebhook.Api.Services;

namespace SerfinanzaWebhook.Tests;

public class WebhookApiIntegrationTests
{
    private const string RawPhone = "573001234567";
    private const string MaskedPhone = "57300****567";

    [Fact]
    public async Task Webhook_RejectsMissingFromOrMessageId_With400BadRequest()
    {
        using var factory = CreateFactory();
        using var client = factory.CreateClient();

        var missingFrom = await client.PostAsJsonAsync("/api/webhook/whatsapp", new
        {
            messageId = "msg-no-from",
            name = "Emily",
            type = "text",
            text = "hola"
        });
        Assert.Equal(HttpStatusCode.BadRequest, missingFrom.StatusCode);

        var missingMessageId = await client.PostAsJsonAsync("/api/webhook/whatsapp", new
        {
            from = RawPhone,
            name = "Emily",
            type = "text",
            text = "hola"
        });
        Assert.Equal(HttpStatusCode.BadRequest, missingMessageId.StatusCode);

        var malformedJson = await client.PostAsync(
            "/api/webhook/whatsapp",
            new StringContent("{invalid-json", Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.BadRequest, malformedJson.StatusCode);
    }

    [Fact]
    public async Task EndToEndFlow_ConversationsEndpoint_Idempotency_AndMaskedLogs()
    {
        var logCollector = new InMemoryLogCollector();
        using var factory = CreateFactory(logCollector, customerId => customerId switch
        {
            1 => CustomerProductsResult.WithProducts([
                new CustomerProductLine("Tarjeta Crédito Oro", 50.00m, 2),
                new CustomerProductLine("Seguro Vida", 25.50m, 1)
            ]),
            2 => CustomerProductsResult.Empty(),
            _ => CustomerProductsResult.NotFound()
        });
        using var client = factory.CreateClient();

        // 1. Consulta antes de iniciar conversación -> 404
        var notFoundResp = await client.GetAsync($"/api/conversations/{RawPhone}");
        Assert.Equal(HttpStatusCode.NotFound, notFoundResp.StatusCode);

        // 2. INICIO -> MENU
        var r1 = await PostMessage(client, "msg-0001", "hola");
        Assert.Equal("processed", r1.Status);
        Assert.Equal("MENU", r1.State);

        // 3. Reenvío duplicado del mismo messageId -> 200 duplicate
        var r1Dup = await PostMessage(client, "msg-0001", "1");
        Assert.Equal("duplicate", r1Dup.Status);
        Assert.Equal("MENU", r1Dup.State);

        // 4. MENU -> ESPERANDO_ID
        var r2 = await PostMessage(client, "msg-0002", "1");
        Assert.Equal("ESPERANDO_ID", r2.State);

        // 5. Consulta de soporte muestra ESPERANDO_ID y teléfono enmascarado
        var statusResp = await client.GetAsync($"/api/conversations/{RawPhone}");
        Assert.Equal(HttpStatusCode.OK, statusResp.StatusCode);
        var statusBody = await statusResp.Content.ReadFromJsonAsync<ConversationStatusResponse>();
        Assert.NotNull(statusBody);
        Assert.Equal(MaskedPhone, statusBody.Phone);
        Assert.Equal("ESPERANDO_ID", statusBody.State);
        Assert.True(statusBody.LastMessageAt <= DateTimeOffset.UtcNow.AddSeconds(5));

        // 6. ID inexistente -> sigue en ESPERANDO_ID
        var r3 = await PostMessage(client, "msg-0003", "9999");
        Assert.Equal("ESPERANDO_ID", r3.State);

        // 7. ID existente con productos -> MENU con total $125.50
        var r4 = await PostMessage(client, "msg-0004", "1");
        Assert.Equal("MENU", r4.State);
        Assert.Contains("Total: $125.50", r4.BotReply);

        // 8. Opción 2 (Asesor) -> INICIO
        var r5 = await PostMessage(client, "msg-0005", "2");
        Assert.Equal("INICIO", r5.State);

        // 9. Verificar que ningún log filtró el teléfono real sin enmascarar
        var allLogs = logCollector.Entries.ToList();
        Assert.Contains(allLogs, entry => entry.Contains(MaskedPhone, StringComparison.Ordinal));
        Assert.DoesNotContain(allLogs, entry => entry.Contains(RawPhone, StringComparison.Ordinal));
    }

    [Fact]
    public async Task ConversationsEndpoint_WhenPhoneBlank_Returns400()
    {
        using var factory = CreateFactory();
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/api/conversations/%20%20");
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    private static async Task<WebhookResponse> PostMessage(HttpClient client, string messageId, string text)
    {
        var httpResponse = await client.PostAsJsonAsync("/api/webhook/whatsapp", new
        {
            from = RawPhone,
            messageId,
            name = "Emily",
            type = "text",
            text
        });

        Assert.Equal(HttpStatusCode.OK, httpResponse.StatusCode);
        var body = await httpResponse.Content.ReadFromJsonAsync<WebhookResponse>();
        Assert.NotNull(body);
        return body;
    }

    private static WebApplicationFactory<Program> CreateFactory(
        InMemoryLogCollector? logCollector = null,
        Func<int, CustomerProductsResult>? resolver = null)
    {
        return new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.ConfigureLogging(logging =>
            {
                if (logCollector is not null)
                {
                    logging.AddProvider(logCollector);
                }
            });

            builder.ConfigureServices(services =>
            {
                if (resolver is not null)
                {
                    services.RemoveAll<ICustomerProductsClient>();
                    services.AddSingleton<ICustomerProductsClient>(new DelegateCustomerClient(resolver));
                }
            });
        });
    }

    private sealed class DelegateCustomerClient(Func<int, CustomerProductsResult> resolver) : ICustomerProductsClient
    {
        public Task<CustomerProductsResult> GetCustomerProductsAsync(
            int customerId,
            CancellationToken cancellationToken = default)
            => Task.FromResult(resolver(customerId));
    }

    private sealed class InMemoryLogCollector : ILoggerProvider
    {
        public ConcurrentQueue<string> Entries { get; } = new();

        public ILogger CreateLogger(string categoryName) => new CollectorLogger(Entries);
        public void Dispose() { }

        private sealed class CollectorLogger(ConcurrentQueue<string> entries) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(
                LogLevel logLevel,
                EventId eventId,
                TState state,
                Exception? exception,
                Func<TState, Exception?, string> formatter)
            {
                entries.Enqueue(formatter(state, exception));
            }
        }
    }
}
