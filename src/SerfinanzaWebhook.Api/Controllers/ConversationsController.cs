using Microsoft.AspNetCore.Mvc;
using SerfinanzaWebhook.Api.Models;
using SerfinanzaWebhook.Api.Services;
using SerfinanzaWebhook.Api.Utils;

namespace SerfinanzaWebhook.Api.Controllers;

[ApiController]
[Route("api/conversations")]
public sealed class ConversationsController : ControllerBase
{
    private readonly IConversationStore _store;
    private readonly ILogger<ConversationsController> _logger;

    public ConversationsController(
        IConversationStore store,
        ILogger<ConversationsController> logger)
    {
        _store = store;
        _logger = logger;
    }

    [HttpGet("{phone?}")]
    [ProducesResponseType(typeof(ConversationStatusResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ErrorResponse), StatusCodes.Status404NotFound)]
    public IActionResult GetConversationStatus([FromRoute] string? phone)
    {
        if (string.IsNullOrWhiteSpace(phone))
        {
            return BadRequest(new ErrorResponse
            {
                Error = "validation_error",
                Message = "El parámetro 'phone' es obligatorio."
            });
        }

        var normalizedPhone = phone.Trim();
        var maskedPhone = PhoneMasker.Mask(normalizedPhone);
        var conversation = _store.GetConversation(normalizedPhone);

        if (conversation is null)
        {
            _logger.LogInformation("Consulta de soporte: conversación no encontrada | phone={MaskedPhone}", maskedPhone);

            return NotFound(new ErrorResponse
            {
                Error = "conversation_not_found",
                Message = "No existe una conversación registrada para el cliente indicado."
            });
        }

        _logger.LogInformation(
            "Consulta de soporte: estado consultado | phone={MaskedPhone} | state={State}",
            maskedPhone, conversation.State.ToCode());

        return Ok(new ConversationStatusResponse
        {
            Phone = maskedPhone,
            State = conversation.State.ToCode(),
            LastMessageAt = conversation.LastMessageAt
        });
    }
}
