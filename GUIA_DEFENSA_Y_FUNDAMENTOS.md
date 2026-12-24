# Partes 3 y 4 – Guía de Defensa del Código y Fundamentos

Documento de apoyo para las secciones orales de la prueba técnica de Banco Serfinanza.

---

## Parte 3 – Defensa del código (mapa rápido del proyecto)

### ¿Dónde está cada pieza y por qué se diseñó así?

| Tema que suele preguntar el evaluador | Archivo y punto exacto | Qué hace y por qué |
| --- | --- | --- |
| **Validación del webhook (`from` y `messageId`)** | `Controllers/WebhookController.cs` (`ReceiveWhatsAppMessage`) y `Program.cs` (`InvalidModelStateResponseFactory`) | Valida explícitamente que `from` y `messageId` existan y no sean vacíos; devuelve `400 Bad Request` uniforme incluso ante JSON malformado. |
| **Máquina de estados** | `Services/WebhookConversationService.cs` (`EvaluateTransitionAsync`, `HandleMenuState`, `HandleWaitingForIdStateAsync`) | Centraliza las transiciones (`INICIO`, `MENU`, `ESPERANDO_ID`) en funciones puras/claras para cada estado, siguiendo 1 a 1 la tabla del caso. |
| **Idempotencia (mensajes repetidos)** | `Services/InMemoryConversationStore.cs` (`TryMarkMessageAsProcessed`) y `WebhookConversationService.cs` | Usa `ConcurrentDictionary.TryAdd(messageId, 0)` de forma atómica antes de tocar el estado o llamar a DummyJSON. Si ya existe, responde `200 OK` (`status: "duplicate"`) para evitar que WhatsApp siga reintentando. Si ocurre una excepción inesperada antes de completar, libera el `messageId` con `UnmarkMessageAsProcessed`. |
| **Concurrencia por cliente** | `Services/InMemoryConversationStore.cs` (`GetClientLock`) | Un `SemaphoreSlim(1, 1)` por número de teléfono serializa mensajes concurrentes del mismo cliente sin bloquear a otros clientes. |
| **Consumo de la API externa y precisión financiera** | `Services/DummyJsonCustomerClient.cs` y `Models/External/DummyJsonModels.cs` | Usa `HttpClient` tipado (`IHttpClientFactory`) con timeout configurable (`5s`). Primero consulta `GET /users/{id}`; si responde `404` evita la segunda llamada. Solo si existe consulta `GET /carts/user/{id}`. Calcula `price * quantity` y la suma total usando `decimal` (evitando errores de redondeo binario de `float`/`double`). |
| **Endpoint de soporte** | `Controllers/ConversationsController.cs` (`GetConversationStatus`) | Consulta `IConversationStore.GetConversation(phone)` y devuelve `200` con estado + `lastMessageAt` (UTC ISO-8601), `404` si no hay historial o `400` si el parámetro está vacío. |
| **Enmascaramiento en logs** | `Utils/PhoneMasker.cs` y `Middleware/MaskedRequestLoggingMiddleware.cs` | Enmascara `573001234567` → `57300****567` tanto en logs de negocio como en la ruta `GET /api/conversations/{phone}` (y se ajusta `appsettings.json` para que ASP.NET Core no imprima URLs crudas sin enmascarar). |

### Cambios típicos que podría plantear el evaluador (cómo y dónde hacerlos)
1. **Agregar una nueva opción en el menú (ej. `3) Estado de solicitud`):**
   - Agregar un nuevo valor en `ConversationState` si requiere entrada del usuario, añadir el caso `"3"` en `HandleMenuState` y su manejador en `EvaluateTransitionAsync`, y actualizar `MenuPrompt`.
2. **Persistir en Redis o base de datos en lugar de memoria:**
   - Gracias a la interfaz `IConversationStore`, solo se crea una nueva implementación (ej. `RedisConversationStore` usando `SET key value NX EX` para idempotencia con TTL y hashes para el estado) y se cambia el registro en `Program.cs`, sin tocar el controlador ni la máquina de estados.
3. **Expirar sesiones inactivas tras X minutos (ej. 15 min):**
   - En `WebhookConversationService`, al leer `existingConversation`, si `_timeProvider.GetUtcNow() - existingConversation.LastMessageAt > TimeSpan.FromMinutes(15)`, reiniciar `currentState = ConversationState.Inicio`.
4. **Validar autenticidad del webhook real de WhatsApp (Meta):**
   - Agregar un middleware o filtro que valide el header `X-Hub-Signature-256` calculando el HMAC-SHA256 del cuerpo crudo con el secreto compartido (comparación en tiempo constante `CryptographicOperations.FixedTimeEquals`) y devolviendo `401 Unauthorized` si falla.

---

## Parte 4 – Fundamentos

### 1. Métodos HTTP y códigos de estado

**Métodos HTTP para CRUD:**
- **Crear:** `POST` (crea un nuevo recurso; el servidor suele asignar el ID).
- **Consultar:** `GET` (solo lectura, seguro e idempotente).
- **Actualizar:** `PUT` (reemplazo completo del recurso) o `PATCH` (actualización parcial).
- **Eliminar:** `DELETE`.

**Cuándo usar cada código:**
- **`200 OK`:** operación exitosa que devuelve respuesta (consulta `GET`, actualización exitosa o confirmación de recepción en webhook).
- **`201 Created`:** se creó un nuevo recurso exitosamente (idealmente acompañado del header `Location`).
- **`202 Accepted`:** la solicitud fue aceptada y validada, pero se procesará de forma asíncrona en segundo plano (típico en webhooks de alto tráfico o jobs largos).
- **`400 Bad Request`:** el cliente envió una solicitud inválida (JSON malformado, campos obligatorios faltantes como `from`/`messageId`, formatos incorrectos).
- **`401 Unauthorized`:** falta autenticación o las credenciales/token/firma son inválidos o expiraron.
- **`404 Not Found`:** el recurso solicitado no existe (por ejemplo, usuario inexistente en `/users/{id}` o cliente sin conversación en `/api/conversations/{phone}`).
- **`409 Conflict`:** la solicitud es válida en formato pero entra en conflicto con el estado actual del recurso (ej. correo duplicado al crear usuario o violación de concurrencia optimista).
- **`502 Bad Gateway`:** el servidor actúa como intermediario y recibió una respuesta inválida o corrupta de un servicio upstream/externo.
- **`503 Service Unavailable`:** el servicio está temporalmente no disponible (sobrecarga, mantenimiento o dependencia crítica caída); suele acompañarse de `Retry-After`.

---

### 2. Idempotencia

- **¿Qué significa?** Que ejecutar la misma solicitud una o múltiples veces produce el **mismo efecto final** sobre el estado del sistema que ejecutarla una sola vez (sin duplicar cobros, registros ni transiciones de estado).
- **¿Qué métodos HTTP son idempotentes por especificación?**
  - **Sí son idempotentes:** `GET`, `HEAD`, `OPTIONS`, `PUT`, `DELETE`.
  - **No lo son por defecto:** `POST` y `PATCH` (por eso deben diseñarse explícitamente con llaves de idempotencia como `messageId` o `Idempotency-Key`).
- **¿Por qué es crítica en un webhook?**
  - Los proveedores de webhooks (WhatsApp/Meta, Stripe, Twilio) garantizan entrega **at-least-once**: si hay latencia, corte de red o un timeout antes de que reciban el `200 OK`, reenviarán el mismo evento varias veces.
  - Sin idempotencia, un reintento volvería a ejecutar la transición de estado, llamaría varias veces a APIs externas o dispararía acciones duplicadas al cliente.
  - Además, al detectar un `messageId` ya procesado se debe devolver `200 OK` (no `500`), para que el proveedor dé por entregada la notificación y deje de reintentar.

---

### 3. Webhook bajo carga (50.000 mensajes/día + API externa lenta)

- **¿Por qué debe responder rápido y procesar después?**
  - Los proveedores de WhatsApp exigen respuesta en pocos segundos (típicamente 3–5 s; si demora más, marcan timeout y reintentan el mensaje, multiplicando la carga).
  - Si un worker HTTP queda bloqueado esperando una API externa lenta, los hilos/conexiones del servidor se saturan rápidamente en horas pico (50.000/día no se distribuyen uniforme; los picos pueden concentrar cientos de mensajes por minuto).
  - Responder rápido desacopla la **ingesta** del **procesamiento**, evita timeouts en cascada y mejora la resiliencia.

- **¿Cómo implementarlo?**
  1. **Endpoint receptor ligero:** valida firma/payload (`400`/`401`), verifica deduplicación rápida en Redis (`SET messageId 1 NX EX 86400`), publica el evento en una **cola de mensajes** (Azure Service Bus, RabbitMQ o AWS SQS) y responde inmediatamente **`200 OK` o `202 Accepted`**.
  2. **Workers consumidores en segundo plano:** leen de la cola con concurrencia controlada, consultan/actualizan el estado en almacenamiento distribuido (Redis/DB) usando bloqueo o particionamiento por `from` (session/partition key) para preservar el orden de cada cliente, y llaman a la API externa con timeouts, retries con backoff y circuit breaker.
  3. **Respuesta saliente asíncrona:** una vez listo el resultado, el worker llama a la API de envío de WhatsApp para entregar la respuesta al cliente.
  4. **Manejo de fallos persistentes:** reintentos controlados y **Dead-Letter Queue (DLQ)** con alertas y observabilidad para mensajes que fallen repetidamente.

---

### 4. Interpretar `HTTP/1.1 429 Too Many Requests`

```http
HTTP/1.1 429 Too Many Requests
Retry-After: 30
Content-Type: application/json

{"error": "rate_limit_exceeded", "message": "Límite de 100 solicitudes por minuto"}
```

- **¿Qué significa?**
  - Nuestro servicio superó la cuota permitida por la API externa (**100 solicitudes por minuto**).
  - El servidor externo rechaza temporalmente la petición (no es un error permanente de datos) y con el header `Retry-After: 30` indica explícitamente que debemos **esperar al menos 30 segundos** antes de volver a intentarlo.

- **¿Qué debe hacer tu código?**
  1. **No reintentar inmediatamente en bucle** (empeoraría el bloqueo y podría llevar a un baneo de IP/clave).
  2. **Leer y respetar `Retry-After`** (30 segundos; en caso de múltiples instancias, añadir un pequeño *jitter* aleatorio para evitar que todas reintenten al mismo milisegundo — *thundering herd*).
  3. **Registrar el evento en logs y métricas** (nivel `Warning`, incluyendo `Retry-After` y el endpoint afectado) para disparar alertas si es frecuente.
  4. **Decidir según el contexto de ejecución:**
     - **En flujo síncrono (como este webhook en demo):** no hacer esperar 30 s al cliente ni al proveedor; degradar con gracia respondiendo el mensaje de disculpa ("intenta más tarde") + menú y volver a `MENU`.
     - **En arquitectura asíncrona con colas:** reprogramar el mensaje en la cola con un retraso de 30 s + jitter (ej. `ScheduledEnqueueTime` en Service Bus o delay queue).
  5. **Prevención a mediano plazo:** implementar un *rate limiter* saliente por debajo de 100 req/min, caché de respuestas frecuentes (ej. existencia de usuario/productos con TTL corto) y *circuit breaker* compartido.
