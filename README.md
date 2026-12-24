# Banco Serfinanza – Prueba Técnica Backend (WhatsApp Webhook en ASP.NET Core)

Simulacro completo de la prueba técnica **Desarrollador Backend: APIs, endpoints y webhooks** implementado en **C# / ASP.NET Core (.NET 11)**.

El servicio expone un webhook que simula la recepción de mensajes de WhatsApp, administra una conversación basada en estados en memoria, consulta los productos del cliente en la API externa [DummyJSON](https://dummyjson.com/), garantiza idempotencia por `messageId`, enmascara los teléfonos en los logs y expone un endpoint de consulta para el equipo de soporte.

---

## Documentación del simulacro

- **[DISENO.md](DISENO.md)** — **Parte 1:** Diseño de la solución (tabla de endpoints, flujo de estados, manejo de duplicados, orden de llamadas a DummyJSON y estrategia de logs).
- **[GUIA_DEFENSA_Y_FUNDAMENTOS.md](GUIA_DEFENSA_Y_FUNDAMENTOS.md)** — **Partes 3 y 4:** Mapa de defensa del código y respuestas detalladas de fundamentos HTTP, idempotencia, webhooks bajo carga y manejo de `429 Too Many Requests`.
- **[demo.http](demo.http)** y **[demo-curl.ps1](demo-curl.ps1)** — Colección de peticiones y script de demostración en vivo.

---

## Endpoints

### 1. Webhook de WhatsApp
`POST /api/webhook/whatsapp`

**Entrada:**
```json
{
  "from": "573001234567",
  "messageId": "msg-0001",
  "name": "Emily",
  "type": "text",
  "text": "hola"
}
```

**Respuestas:**
- `200 OK`: mensaje procesado (`status: "processed"`) o duplicado ignorado (`status: "duplicate"`). La respuesta del bot también se imprime en los logs de consola simulando el canal de WhatsApp.
- `400 Bad Request`: falta `from` o `messageId`, vienen vacíos o el JSON está malformado.

### 2. Consulta de estado (Soporte)
`GET /api/conversations/{phone}`

**Respuesta `200 OK`:**
```json
{
  "phone": "57300****567",
  "state": "ESPERANDO_ID",
  "lastMessageAt": "2026-12-24T19:05:07.3113286+00:00"
}
```
- `404 Not Found`: no existe conversación registrada para ese cliente.
- `400 Bad Request`: parámetro `phone` vacío.

### 3. Health check
`GET /health` → `200 OK` (`{"status":"ok"}`).

---

## Flujo de estados implementado

| Estado actual | Entrada | Respuesta del bot | Nuevo estado |
| --- | --- | --- | --- |
| `INICIO` | Cualquier texto | Saludo con `name` + menú (`1) Mis productos`, `2) Asesor`) | `MENU` |
| `MENU` | `1` | Pide el número de cliente | `ESPERANDO_ID` |
| `MENU` | `2` | Informa transferencia a un asesor | `INICIO` |
| `MENU` | Otro valor | Opción no válida + menú | `MENU` |
| `ESPERANDO_ID` | No numérico | Explica formato (solo números) | `ESPERANDO_ID` |
| `ESPERANDO_ID` | ID existente | Lista productos, `price × quantity` por línea, total y menú (o "No tienes productos registrados" + menú) | `MENU` |
| `ESPERANDO_ID` | ID inexistente (`404`) | Cliente no encontrado; pide número de nuevo | `ESPERANDO_ID` |
| Cualquier consulta | API externa falla / timeout / `429` | Disculpa, intentar más tarde + menú | `MENU` |

> **Nota sobre DummyJSON:** En el dataset actual de `dummyjson.com`, los 208 usuarios tienen carritos asignados; sin embargo, el caso de `carts` vacío (`[]`) está completamente implementado y verificado mediante pruebas unitarias e integración (`DummyJsonCustomerClientTests` y `ConversationFlowTests`).

---

## Estructura del proyecto

```text
serfinanza-whatsapp-webhook/
├── DISENO.md
├── GUIA_DEFENSA_Y_FUNDAMENTOS.md
├── README.md
├── demo.http
├── demo-curl.ps1
├── SerfinanzaWebhook.slnx
├── src/
│   └── SerfinanzaWebhook.Api/
│       ├── Controllers/
│       │   ├── ConversationsController.cs
│       │   └── WebhookController.cs
│       ├── Middleware/
│       │   └── MaskedRequestLoggingMiddleware.cs
│       ├── Models/
│       │   ├── ClientConversation.cs
│       │   ├── ConversationState.cs
│       │   ├── ConversationStatusResponse.cs
│       │   ├── ErrorResponse.cs
│       │   ├── WebhookMessageRequest.cs
│       │   ├── WebhookResponse.cs
│       │   └── External/DummyJsonModels.cs
│       ├── Services/
│       │   ├── DummyJsonCustomerClient.cs
│       │   ├── IConversationStore.cs
│       │   ├── ICustomerProductsClient.cs
│       │   ├── InMemoryConversationStore.cs
│       │   ├── IWebhookConversationService.cs
│       │   └── WebhookConversationService.cs
│       ├── Utils/
│       │   └── PhoneMasker.cs
│       ├── Program.cs
│       └── appsettings.json
└── tests/
    └── SerfinanzaWebhook.Tests/
        ├── ConversationFlowTests.cs
        ├── DummyJsonCustomerClientTests.cs
        ├── PhoneMaskerTests.cs
        └── WebhookApiIntegrationTests.cs
```

---

## Cómo ejecutar

### Requisitos
- [.NET SDK](https://dotnet.microsoft.com/download) (proyecto configurado en `net11.0`; compatible con .NET 8+ ajustando `<TargetFramework>` en los `.csproj`).

### 1. Ejecutar las pruebas automatizadas (33 pruebas xUnit)
```bash
dotnet test
```

### 2. Iniciar el servidor localmente
```bash
dotnet run --project src/SerfinanzaWebhook.Api --urls http://localhost:5000
```

### 3. Probar el flujo completo en otra terminal
En PowerShell:
```powershell
.\demo-curl.ps1 -BaseUrl http://localhost:5000
```

O con `curl`:
```bash
# 1) Saludo inicial (INICIO -> MENU)
curl -X POST http://localhost:5000/api/webhook/whatsapp \
  -H "Content-Type: application/json" \
  -d '{"from":"573001234567","messageId":"msg-0001","name":"Emily","type":"text","text":"hola"}'

# 2) Opción 1 (MENU -> ESPERANDO_ID)
curl -X POST http://localhost:5000/api/webhook/whatsapp \
  -H "Content-Type: application/json" \
  -d '{"from":"573001234567","messageId":"msg-0002","name":"Emily","type":"text","text":"1"}'

# 3) Consultar estado (Soporte)
curl http://localhost:5000/api/conversations/573001234567

# 4) Enviar ID de cliente existente en DummyJSON (ESPERANDO_ID -> MENU)
curl -X POST http://localhost:5000/api/webhook/whatsapp \
  -H "Content-Type: application/json" \
  -d '{"from":"573001234567","messageId":"msg-0003","name":"Emily","type":"text","text":"1"}'
```

---

## Decisiones técnicas destacadas

- **Seguridad en logs:** ningún log (ni siquiera los de rutas HTTP de `GET /api/conversations/{phone}`) imprime el teléfono real; siempre se aplica `PhoneMasker.Mask` (`573001234567` → `57300****567`). Esto se valida explícitamente en `WebhookApiIntegrationTests`.
- **Precisión decimal:** los cálculos de `price × quantity` y el total general utilizan `decimal` y formato invariante (`CultureInfo.InvariantCulture`).
- **Concurrencia e idempotencia:** `ConcurrentDictionary` + `SemaphoreSlim` por cliente para evitar condiciones de carrera y duplicados.
- **HttpClient tipado:** configurado vía `IHttpClientFactory` con timeout de 5 segundos y manejo explícito de `404`, `429` (`Retry-After`), `5xx`, timeouts y fallos de red.
