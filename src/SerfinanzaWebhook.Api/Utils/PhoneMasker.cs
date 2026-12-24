namespace SerfinanzaWebhook.Api.Utils;

public static class PhoneMasker
{
    private const string ConversationsPrefix = "/api/conversations/";

    /// <summary>
    /// Enmascara un número telefónico para logs y respuestas de soporte.
    /// Ejemplo: "573001234567" -> "57300****567".
    /// </summary>
    public static string Mask(string? phone)
    {
        if (string.IsNullOrWhiteSpace(phone))
        {
            return "****";
        }

        var trimmed = phone.Trim();

        if (trimmed.Length <= 4)
        {
            return "****";
        }

        if (trimmed.Length <= 8)
        {
            return $"{trimmed[..2]}****{trimmed[^2..]}";
        }

        return $"{trimmed[..5]}****{trimmed[^3..]}";
    }

    /// <summary>
    /// Enmascara el parámetro {phone} cuando aparece en la ruta del endpoint de soporte.
    /// </summary>
    public static string MaskPath(string? path)
    {
        if (string.IsNullOrEmpty(path))
        {
            return string.Empty;
        }

        if (!path.StartsWith(ConversationsPrefix, StringComparison.OrdinalIgnoreCase))
        {
            return path;
        }

        var remainder = path[ConversationsPrefix.Length..];
        var slashIndex = remainder.IndexOf('/');
        var rawPhone = slashIndex >= 0 ? remainder[..slashIndex] : remainder;
        var suffix = slashIndex >= 0 ? remainder[slashIndex..] : string.Empty;

        var decodedPhone = Uri.UnescapeDataString(rawPhone);
        return $"{ConversationsPrefix}{Mask(decodedPhone)}{suffix}";
    }
}
