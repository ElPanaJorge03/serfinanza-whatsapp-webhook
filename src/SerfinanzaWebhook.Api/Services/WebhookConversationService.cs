using System.Globalization;
using System.Text;
using SerfinanzaWebhook.Api.Models;
using SerfinanzaWebhook.Api.Models.External;
using SerfinanzaWebhook.Api.Utils;

namespace SerfinanzaWebhook.Api.Services;

public sealed class WebhookConversationService : IWebhookConversationService
{
    private const string MenuPrompt = "1) Mis productos\n2) Asesor";

    private readonly IConversationStore _store;
    private readonly ICustomerProductsClient _customerClient;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<WebhookConversationService> _logger;

    public WebhookConversationService(
        IConversationStore store,
        ICustomerProductsClient customerClient,
        TimeProvider timeProvider,
        ILogger<WebhookConversationService> logger)
    {
        _store = store;
        _customerClient = customerClient;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public async Task<WebhookResponse> ProcessMessageAsync(
        WebhookMessageRequest request,
        CancellationToken cancellationToken = default)
    {
        var phone = request.From!.Trim();
        var messageId = request.MessageId!.Trim();
        var name = string.IsNullOrWhiteSpace(request.Name) ? "cliente" : request.Name.Trim();
        var text = (request.Text ?? string.Empty).Trim();
        var maskedPhone = PhoneMasker.Mask(phone);

        // Idempotencia: detectar mensajes repetidos antes de alterar el estado o llamar APIs externas
        if (!_store.TryMarkMessageAsProcessed(messageId))
        {
            var existingState = _store.GetConversation(phone)?.State.ToCode();

            _logger.LogInformation(
                "Mensaje duplicado ignorado | messageId={MessageId} | phone={MaskedPhone} | state={State}",
                messageId, maskedPhone, existingState ?? "NONE");

            return new WebhookResponse
            {
                Status = "duplicate",
                MessageId = messageId,
                State = existingState,
                Detail = "Mensaje ya procesado anteriormente."
            };
        }

        var clientLock = _store.GetClientLock(phone);
        await clientLock.WaitAsync(cancellationToken);

        try
        {
            var currentState = _store.GetConversation(phone)?.State ?? ConversationState.Inicio;
            var (botReply, nextState) = await EvaluateTransitionAsync(
                currentState,
                name,
                text,
                cancellationToken);

            var now = _timeProvider.GetUtcNow();
            _store.SaveConversation(new ClientConversation(phone, nextState, now));

            _logger.LogInformation(
                "Mensaje procesado | messageId={MessageId} | phone={MaskedPhone} | transition={FromState}->{ToState}",
                messageId, maskedPhone, currentState.ToCode(), nextState.ToCode());

            // Simulación del canal de WhatsApp: escribir la respuesta del bot en el log / consola
            _logger.LogInformation(
                "[BOT -> {MaskedPhone}] {BotReply}",
                maskedPhone, botReply.ReplaceLineEndings(" | "));

            return new WebhookResponse
            {
                Status = "processed",
                MessageId = messageId,
                State = nextState.ToCode(),
                BotReply = botReply
            };
        }
        catch
        {
            // Si falló de forma inesperada antes de terminar, permitir reintento del proveedor
            _store.UnmarkMessageAsProcessed(messageId);
            throw;
        }
        finally
        {
            clientLock.Release();
        }
    }

    private async Task<(string BotReply, ConversationState NextState)> EvaluateTransitionAsync(
        ConversationState currentState,
        string name,
        string text,
        CancellationToken cancellationToken)
    {
        return currentState switch
        {
            ConversationState.Inicio => (
                $"¡Hola {name}! Bienvenido a Banco Serfinanza.\nElige una opción:\n{MenuPrompt}",
                ConversationState.Menu),

            ConversationState.Menu => HandleMenuState(text),

            ConversationState.EsperandoId => await HandleWaitingForIdStateAsync(text, cancellationToken),

            _ => (
                $"¡Hola {name}! Bienvenido a Banco Serfinanza.\nElige una opción:\n{MenuPrompt}",
                ConversationState.Menu)
        };
    }

    private static (string BotReply, ConversationState NextState) HandleMenuState(string text)
    {
        return text switch
        {
            "1" => (
                "Por favor ingresa tu número de cliente (solo números).",
                ConversationState.EsperandoId),

            "2" => (
                "Te estamos transfiriendo con un asesor. En breve se comunicará contigo.",
                ConversationState.Inicio),

            _ => (
                $"Opción no válida. Por favor elige una opción del menú:\n{MenuPrompt}",
                ConversationState.Menu)
        };
    }

    private async Task<(string BotReply, ConversationState NextState)> HandleWaitingForIdStateAsync(
        string text,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(text)
            || !text.All(char.IsAsciiDigit)
            || !int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var customerId))
        {
            return (
                "Formato inválido. El número de cliente debe contener solo números (ejemplo: 1). Inténtalo de nuevo.",
                ConversationState.EsperandoId);
        }

        var result = await _customerClient.GetCustomerProductsAsync(customerId, cancellationToken);

        return result.Status switch
        {
            CustomerProductsLookupStatus.FoundWithProducts => (
                FormatProductsReply(result),
                ConversationState.Menu),

            CustomerProductsLookupStatus.FoundEmpty => (
                $"No tienes productos registrados.\n\n¿En qué más te puedo ayudar?\n{MenuPrompt}",
                ConversationState.Menu),

            CustomerProductsLookupStatus.UserNotFound => (
                "Cliente no encontrado. Por favor verifica e ingresa tu número de cliente de nuevo.",
                ConversationState.EsperandoId),

            _ => (
                $"Disculpa, en este momento no podemos consultar tus productos. Por favor intenta más tarde.\n\n{MenuPrompt}",
                ConversationState.Menu)
        };
    }

    private static string FormatProductsReply(CustomerProductsResult result)
    {
        var sb = new StringBuilder();
        sb.Append("Estos son tus productos:\n");

        foreach (var product in result.Products)
        {
            var unitPrice = product.Price.ToString("F2", CultureInfo.InvariantCulture);
            var lineTotal = product.LineTotal.ToString("F2", CultureInfo.InvariantCulture);
            sb.Append($"- {product.Title} (x{product.Quantity} · ${unitPrice} c/u): ${lineTotal}\n");
        }

        var grandTotal = result.GrandTotal.ToString("F2", CultureInfo.InvariantCulture);
        sb.Append($"Total: ${grandTotal}\n\n");
        sb.Append($"¿En qué más te puedo ayudar?\n{MenuPrompt}");

        return sb.ToString();
    }
}
