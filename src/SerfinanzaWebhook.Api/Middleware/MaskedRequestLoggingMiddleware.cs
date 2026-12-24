using System.Diagnostics;
using System.Net;
using System.Text.Json;
using SerfinanzaWebhook.Api.Models;
using SerfinanzaWebhook.Api.Utils;

namespace SerfinanzaWebhook.Api.Middleware;

public sealed class MaskedRequestLoggingMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<MaskedRequestLoggingMiddleware> _logger;

    public MaskedRequestLoggingMiddleware(
        RequestDelegate next,
        ILogger<MaskedRequestLoggingMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        var stopwatch = Stopwatch.StartNew();
        var safePath = PhoneMasker.MaskPath(context.Request.Path.Value);

        try
        {
            await _next(context);

            _logger.LogInformation(
                "HTTP {Method} {Path} -> {StatusCode} ({ElapsedMs} ms)",
                context.Request.Method,
                safePath,
                context.Response.StatusCode,
                stopwatch.ElapsedMilliseconds);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Error no controlado en HTTP {Method} {Path} tras {ElapsedMs} ms",
                context.Request.Method,
                safePath,
                stopwatch.ElapsedMilliseconds);

            if (!context.Response.HasStarted)
            {
                context.Response.StatusCode = (int)HttpStatusCode.InternalServerError;
                context.Response.ContentType = "application/json";

                var payload = new ErrorResponse
                {
                    Error = "internal_server_error",
                    Message = "Ocurrió un error interno al procesar la solicitud."
                };

                await context.Response.WriteAsync(JsonSerializer.Serialize(payload));
            }
        }
    }
}
