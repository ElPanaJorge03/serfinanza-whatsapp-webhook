using SerfinanzaWebhook.Api.Models;

namespace SerfinanzaWebhook.Api.Services;

public interface IWebhookConversationService
{
    Task<WebhookResponse> ProcessMessageAsync(
        WebhookMessageRequest request,
        CancellationToken cancellationToken = default);
}
