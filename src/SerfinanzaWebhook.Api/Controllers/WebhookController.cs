using Microsoft.AspNetCore.Mvc;
using SerfinanzaWebhook.Api.Models;
using SerfinanzaWebhook.Api.Services;
using SerfinanzaWebhook.Api.Utils;

namespace SerfinanzaWebhook.Api.Controllers;

[ApiController]
[Route("api/webhook")]
public sealed class WebhookController : ControllerBase
{
    private readonly IWebhookConversationService _conversationService;
    private readonly ILogger<WebhookController> _logger;

    public WebhookController(
        IWebhookConversationService conversationService,
        ILogger<WebhookController> logger)
    {
        _conversationService = conversationService;
        _logger = logger;
    }

    [HttpPost("whatsapp")]
    [ProducesResponseType(typeof(WebhookResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ErrorResponse), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> ReceiveWhatsAppMessage(
        [FromBody] WebhookMessageRequest? request,
        CancellationToken cancellationToken)
    {
        var errors = new List<string>();

        if (request is null)
        {
            errors.Add("El cuerpo de la solicitud es obligatorio.");
        }
        else
        {
            if (string.IsNullOrWhiteSpace(request.From))
            {
                errors.Add("El campo 'from' es obligatorio.");
            }

            if (string.IsNullOrWhiteSpace(request.MessageId))
            {
                errors.Add("El campo 'messageId' es obligatorio.");
            }
        }

        if (errors.Count > 0)
        {
            _logger.LogWarning(
                "Webhook rechazado (400) | phone={MaskedPhone} | messageId={MessageId} | errors={Errors}",
                PhoneMasker.Mask(request?.From),
                request?.MessageId ?? "N/A",
                string.Join("; ", errors));

            return BadRequest(new ErrorResponse
            {
                Error = "validation_error",
                Message = "Los campos 'from' y 'messageId' son obligatorios.",
                Details = errors
            });
        }

        var response = await _conversationService.ProcessMessageAsync(request!, cancellationToken);
        return Ok(response);
    }
}
