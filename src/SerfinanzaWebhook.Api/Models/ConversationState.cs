namespace SerfinanzaWebhook.Api.Models;

public enum ConversationState
{
    Inicio,
    Menu,
    EsperandoId
}

public static class ConversationStateExtensions
{
    public static string ToCode(this ConversationState state) => state switch
    {
        ConversationState.Inicio => "INICIO",
        ConversationState.Menu => "MENU",
        ConversationState.EsperandoId => "ESPERANDO_ID",
        _ => "INICIO"
    };
}
