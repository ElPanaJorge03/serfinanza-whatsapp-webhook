using System.Net.Http.Headers;
using Microsoft.AspNetCore.Mvc;
using SerfinanzaWebhook.Api.Middleware;
using SerfinanzaWebhook.Api.Models;
using SerfinanzaWebhook.Api.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services
    .AddControllers()
    .ConfigureApiBehaviorOptions(options =>
    {
        // Garantiza un formato uniforme 400 Bad Request incluso ante JSON malformado
        options.InvalidModelStateResponseFactory = context =>
        {
            var details = context.ModelState.Values
                .SelectMany(v => v.Errors)
                .Select(e => string.IsNullOrWhiteSpace(e.ErrorMessage) ? "JSON inválido o malformado." : e.ErrorMessage)
                .ToList();

            return new BadRequestObjectResult(new ErrorResponse
            {
                Error = "validation_error",
                Message = "La solicitud contiene datos inválidos o JSON malformado.",
                Details = details
            });
        };
    });

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<IConversationStore, InMemoryConversationStore>();
builder.Services.AddScoped<IWebhookConversationService, WebhookConversationService>();

var externalBaseUrl = builder.Configuration["ExternalApi:BaseUrl"] ?? "https://dummyjson.com/";
var timeoutSeconds = builder.Configuration.GetValue<int?>("ExternalApi:TimeoutSeconds") ?? 5;

builder.Services.AddHttpClient<ICustomerProductsClient, DummyJsonCustomerClient>(client =>
{
    client.BaseAddress = new Uri(externalBaseUrl);
    client.Timeout = TimeSpan.FromSeconds(timeoutSeconds);
    client.DefaultRequestHeaders.UserAgent.ParseAdd("SerfinanzaWebhookBot/1.0");
    client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
});

var app = builder.Build();

app.UseMiddleware<MaskedRequestLoggingMiddleware>();

app.MapGet("/health", () => Results.Ok(new { status = "ok" }));
app.MapControllers();

app.Run();

public partial class Program;
