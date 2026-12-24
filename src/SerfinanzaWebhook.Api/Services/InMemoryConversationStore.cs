using System.Collections.Concurrent;
using SerfinanzaWebhook.Api.Models;

namespace SerfinanzaWebhook.Api.Services;

public sealed class InMemoryConversationStore : IConversationStore
{
    private readonly ConcurrentDictionary<string, ClientConversation> _conversations = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, byte> _processedMessages = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _clientLocks = new(StringComparer.Ordinal);

    public bool TryMarkMessageAsProcessed(string messageId)
        => _processedMessages.TryAdd(messageId, 0);

    public void UnmarkMessageAsProcessed(string messageId)
        => _processedMessages.TryRemove(messageId, out _);

    public ClientConversation? GetConversation(string phone)
        => _conversations.TryGetValue(phone, out var conversation) ? conversation : null;

    public void SaveConversation(ClientConversation conversation)
        => _conversations[conversation.Phone] = conversation;

    public SemaphoreSlim GetClientLock(string phone)
        => _clientLocks.GetOrAdd(phone, _ => new SemaphoreSlim(1, 1));
}
