using Microsoft.Extensions.Logging.Abstractions;
using SerfinanzaWebhook.Api.Models;
using SerfinanzaWebhook.Api.Models.External;
using SerfinanzaWebhook.Api.Services;

namespace SerfinanzaWebhook.Tests;

public class ConversationFlowTests
{
    private const string Phone = "573001234567";

    [Fact]
    public async Task Inicio_AnyText_GreetsWithNameShowsMenuAndMovesToMenu()
    {
        var (service, store, _) = CreateService();

        var response = await service.ProcessMessageAsync(Msg("msg-1", "hola"));

        Assert.Equal("processed", response.Status);
        Assert.Equal("MENU", response.State);
        Assert.Contains("Emily", response.BotReply);
        Assert.Contains("1) Mis productos", response.BotReply);
        Assert.Contains("2) Asesor", response.BotReply);
        Assert.Equal(ConversationState.Menu, store.GetConversation(Phone)!.State);
    }

    [Fact]
    public async Task Menu_Option1_AsksForClientIdAndMovesToEsperandoId()
    {
        var (service, _, _) = CreateService();
        await service.ProcessMessageAsync(Msg("msg-1", "hola"));

        var response = await service.ProcessMessageAsync(Msg("msg-2", "1"));

        Assert.Equal("ESPERANDO_ID", response.State);
        Assert.Contains("número de cliente", response.BotReply, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Menu_Option2_TransfersToAdvisorAndReturnsToInicio()
    {
        var (service, _, _) = CreateService();
        await service.ProcessMessageAsync(Msg("msg-1", "hola"));

        var response = await service.ProcessMessageAsync(Msg("msg-2", "2"));

        Assert.Equal("INICIO", response.State);
        Assert.Contains("asesor", response.BotReply, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Menu_InvalidOption_StaysInMenuAndShowsMenuAgain()
    {
        var (service, _, _) = CreateService();
        await service.ProcessMessageAsync(Msg("msg-1", "hola"));

        var response = await service.ProcessMessageAsync(Msg("msg-2", "99"));

        Assert.Equal("MENU", response.State);
        Assert.Contains("no válida", response.BotReply, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("1) Mis productos", response.BotReply);
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("-5")]
    [InlineData("12.3")]
    [InlineData("1a")]
    [InlineData("")]
    public async Task EsperandoId_NonNumeric_ExplainsFormatStaysInEsperandoIdAndSkipsApi(string invalidInput)
    {
        var (service, _, fakeClient) = CreateService();
        await service.ProcessMessageAsync(Msg("msg-1", "hola"));
        await service.ProcessMessageAsync(Msg("msg-2", "1"));

        var response = await service.ProcessMessageAsync(Msg("msg-3", invalidInput));

        Assert.Equal("ESPERANDO_ID", response.State);
        Assert.Contains("solo números", response.BotReply, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(0, fakeClient.CallCount);
    }

    [Fact]
    public async Task EsperandoId_ExistingIdWithProducts_ShowsProductsTotalMenuAndMovesToMenu()
    {
        var products = new[]
        {
            new CustomerProductLine("Blue Frock", 29.99m, 2),
            new CustomerProductLine("Baseball Ball", 10.00m, 3)
        };
        var (service, _, _) = CreateService(_ => CustomerProductsResult.WithProducts(products));

        await service.ProcessMessageAsync(Msg("msg-1", "hola"));
        await service.ProcessMessageAsync(Msg("msg-2", "1"));

        var response = await service.ProcessMessageAsync(Msg("msg-3", "1"));

        Assert.Equal("MENU", response.State);
        Assert.Contains("Blue Frock", response.BotReply);
        Assert.Contains("$59.98", response.BotReply);
        Assert.Contains("Baseball Ball", response.BotReply);
        Assert.Contains("$30.00", response.BotReply);
        Assert.Contains("Total: $89.98", response.BotReply);
        Assert.Contains("1) Mis productos", response.BotReply);
    }

    [Fact]
    public async Task EsperandoId_ExistingIdWithoutProducts_ShowsNoProductsMenuAndMovesToMenu()
    {
        var (service, _, _) = CreateService(_ => CustomerProductsResult.Empty());

        await service.ProcessMessageAsync(Msg("msg-1", "hola"));
        await service.ProcessMessageAsync(Msg("msg-2", "1"));

        var response = await service.ProcessMessageAsync(Msg("msg-3", "2"));

        Assert.Equal("MENU", response.State);
        Assert.Contains("No tienes productos", response.BotReply, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("1) Mis productos", response.BotReply);
    }

    [Fact]
    public async Task EsperandoId_NonExistentId_AsksAgainAndStaysInEsperandoId()
    {
        var (service, _, _) = CreateService(_ => CustomerProductsResult.NotFound());

        await service.ProcessMessageAsync(Msg("msg-1", "hola"));
        await service.ProcessMessageAsync(Msg("msg-2", "1"));

        var response = await service.ProcessMessageAsync(Msg("msg-3", "99999"));

        Assert.Equal("ESPERANDO_ID", response.State);
        Assert.Contains("Cliente no encontrado", response.BotReply, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task EsperandoId_ApiFailure_ApologizesShowsMenuAndMovesToMenu()
    {
        var (service, _, _) = CreateService(_ => CustomerProductsResult.Failure("timeout"));

        await service.ProcessMessageAsync(Msg("msg-1", "hola"));
        await service.ProcessMessageAsync(Msg("msg-2", "1"));

        var response = await service.ProcessMessageAsync(Msg("msg-3", "1"));

        Assert.Equal("MENU", response.State);
        Assert.Contains("Disculpa", response.BotReply, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("más tarde", response.BotReply, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("1) Mis productos", response.BotReply);
    }

    [Fact]
    public async Task DuplicateMessageId_IsIgnoredWithoutChangingStateOrCallingApi()
    {
        var fakeTime = new FakeTimeProvider(new DateTimeOffset(2026, 12, 24, 19, 0, 0, TimeSpan.Zero));
        var (service, store, fakeClient) = CreateService(_ => CustomerProductsResult.Empty(), fakeTime);

        var first = await service.ProcessMessageAsync(Msg("msg-dup", "hola"));
        var firstTimestamp = store.GetConversation(Phone)!.LastMessageAt;

        fakeTime.Advance(TimeSpan.FromMinutes(5));
        var second = await service.ProcessMessageAsync(Msg("msg-dup", "1"));

        Assert.Equal("processed", first.Status);
        Assert.Equal("duplicate", second.Status);
        Assert.Equal("MENU", store.GetConversation(Phone)!.State.ToCode());
        Assert.Equal(firstTimestamp, store.GetConversation(Phone)!.LastMessageAt);
        Assert.Equal(0, fakeClient.CallCount);
    }

    private static WebhookMessageRequest Msg(string id, string text) => new()
    {
        From = Phone,
        MessageId = id,
        Name = "Emily",
        Type = "text",
        Text = text
    };

    private static (WebhookConversationService Service, InMemoryConversationStore Store, FakeCustomerClient Client)
        CreateService(Func<int, CustomerProductsResult>? resolver = null, TimeProvider? timeProvider = null)
    {
        var store = new InMemoryConversationStore();
        var client = new FakeCustomerClient(resolver ?? (_ => CustomerProductsResult.Empty()));
        var service = new WebhookConversationService(
            store,
            client,
            timeProvider ?? TimeProvider.System,
            NullLogger<WebhookConversationService>.Instance);

        return (service, store, client);
    }

    private sealed class FakeCustomerClient(Func<int, CustomerProductsResult> resolver) : ICustomerProductsClient
    {
        public int CallCount { get; private set; }

        public Task<CustomerProductsResult> GetCustomerProductsAsync(
            int customerId,
            CancellationToken cancellationToken = default)
        {
            CallCount++;
            return Task.FromResult(resolver(customerId));
        }
    }

    private sealed class FakeTimeProvider(DateTimeOffset initialUtc) : TimeProvider
    {
        private DateTimeOffset _utcNow = initialUtc;
        public override DateTimeOffset GetUtcNow() => _utcNow;
        public void Advance(TimeSpan delta) => _utcNow = _utcNow.Add(delta);
    }
}
