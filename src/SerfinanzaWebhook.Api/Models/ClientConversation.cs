namespace SerfinanzaWebhook.Api.Models;

public sealed record ClientConversation(
    string Phone,
    ConversationState State,
    DateTimeOffset LastMessageAt);
