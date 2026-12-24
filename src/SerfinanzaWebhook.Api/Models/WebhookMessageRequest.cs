using System.Text.Json.Serialization;

namespace SerfinanzaWebhook.Api.Models;

public sealed class WebhookMessageRequest
{
    [JsonPropertyName("from")]
    public string? From { get; init; }

    [JsonPropertyName("messageId")]
    public string? MessageId { get; init; }

    [JsonPropertyName("name")]
    public string? Name { get; init; }

    [JsonPropertyName("type")]
    public string? Type { get; init; }

    [JsonPropertyName("text")]
    public string? Text { get; init; }
}
