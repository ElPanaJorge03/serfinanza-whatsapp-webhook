using SerfinanzaWebhook.Api.Models;

namespace SerfinanzaWebhook.Api.Services;

public interface IConversationStore
{
    bool TryMarkMessageAsProcessed(string messageId);
    void UnmarkMessageAsProcessed(string messageId);
    ClientConversation? GetConversation(string phone);
    void SaveConversation(ClientConversation conversation);
    SemaphoreSlim GetClientLock(string phone);
}
