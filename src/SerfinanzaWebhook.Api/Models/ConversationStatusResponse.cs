using System.Text.Json.Serialization;

namespace SerfinanzaWebhook.Api.Models;

public sealed class ConversationStatusResponse
{
    [JsonPropertyName("phone")]
    public required string Phone { get; init; }

    [JsonPropertyName("state")]
    public required string State { get; init; }

    [JsonPropertyName("lastMessageAt")]
    public required DateTimeOffset LastMessageAt { get; init; }
}
