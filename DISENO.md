# Parte 1 – Diseño de la solución

**Prueba técnica – Desarrollador Backend: APIs, endpoints y webhooks (Banco Serfinanza)**  
**Stack elegido:** C# / ASP.NET Core (.NET)

---

## 1. Endpoints

| Endpoint | Método HTTP | Ruta | Qué recibe | Qué responde | Códigos de respuesta y cuándo |
| --- | --- | --- | --- | --- | --- |
| **Webhook (WhatsApp)** | `POST` | `/api/webhook/whatsapp` | JSON con `from` *(obligatorio)*, `messageId` *(obligatorio)*, `name`, `type` y `text`. | JSON con `status` (`"processed"` o `"duplicate"`), `messageId`, `state` actual y `botReply` (la respuesta del bot también se imprime/registra en consola/log). | **`200 OK`**: mensaje procesado correctamente o mensaje duplicado ya procesado (se responde `200` para detener reintentos del proveedor).<br>**`400 Bad Request`**: falta `from` o `messageId`, vienen vacíos o el JSON está malformado.<br>**`500 Internal Server Error`**: error interno inesperado no controlado. |
| **Consulta del estado (Soporte)** | `GET` | `/api/conversations/{phone}` | Parámetro de ruta `{phone}` con el número del cliente (ej. `573001234567`). | JSON con `phone` (enmascarado), `state` (`INICIO`, `MENU` o `ESPERANDO_ID`) y `lastMessageAt` (fecha/hora UTC en formato ISO-8601 del último mensaje recibido). | **`200 OK`**: existe una conversación registrada para el cliente.<br>**`400 Bad Request`**: el parámetro `phone` está vacío o es inválido.<br>**`404 Not Found`**: no existe ninguna conversación registrada para ese cliente. |

> **Nota sobre fallos de la API externa (`dummyjson.com`):** si la API externa falla, tarda demasiado (timeout) o responde con error (`5xx`/`429`), el webhook **no** devuelve error `5xx` al proveedor de WhatsApp; maneja el error internamente, responde al cliente con el mensaje de disculpa + menú, pasa el estado a `MENU` y responde `200 OK` al proveedor para evitar tormentas de reintentos.

---

## 2. Flujo de la conversación y almacenamiento del estado

### ¿Dónde y cómo se guarda el estado de cada cliente?
- Se almacena **en memoria** mediante un servicio singleton thread-safe (`ConcurrentDictionary<string, ClientConversation>`) indexado por el número de teléfono del cliente (`from`).
- Cada registro guarda:
  - `Phone`: identificador del cliente (`from`).
  - `State`: estado actual (`INICIO`, `MENU`, `ESPERANDO_ID`).
  - `LastMessageAt`: marca de tiempo UTC (`DateTimeOffset`) del último mensaje válido procesado.
- Para evitar condiciones de carrera si el mismo cliente envía dos mensajes casi al mismo tiempo, se sincroniza el acceso por teléfono con un `SemaphoreSlim` por cliente.
- *(Evolución a producción: reemplazar la implementación de `IConversationStore` por Redis con TTL o base de datos relacional sin cambiar la lógica de negocio).*

### ¿Cómo se decide a qué estado pasa con cada mensaje?
- Si el cliente (`from`) no existe aún en el diccionario, se asume el estado inicial `INICIO`.
- Se normaliza `text` con `.Trim()` y se evalúa la dupla `(estadoActual, texto)` según la tabla de transiciones:

| Estado actual | Entrada del cliente | Acción / Respuesta del bot | Nuevo estado |
| --- | --- | --- | --- |
| `INICIO` | Cualquier texto | Saludo usando `name` + menú (`1) Mis productos`, `2) Asesor`). | `MENU` |
| `MENU` | `"1"` | Solicita el número de cliente (solo números). | `ESPERANDO_ID` |
| `MENU` | `"2"` | Informa la transferencia a un asesor. | `INICIO` |
| `MENU` | Cualquier otro valor | Indica opción no válida y vuelve a mostrar el menú. | `MENU` |
| `ESPERANDO_ID` | Texto no numérico (vacío, letras, símbolos o negativos) | Explica el formato permitido (solo números) sin llamar a la API externa. | `ESPERANDO_ID` |
| `ESPERANDO_ID` | ID numérico existente en API | Muestra productos (`title`, cantidad, precio, subtotal `price × quantity`) y total (suma de líneas) + menú, o informa que no tiene productos + menú. | `MENU` |
| `ESPERANDO_ID` | ID numérico inexistente (`404`) | Informa que el cliente no fue encontrado y pide ingresar el número nuevamente. | `ESPERANDO_ID` |
| `ESPERANDO_ID` | Error de red, timeout, `429` o `5xx` en la API externa | Pide disculpas, sugiere intentar más tarde y muestra el menú. | `MENU` |

- Al completar la transición de un mensaje nuevo, se actualizan `State` y `LastMessageAt` y se escribe la respuesta del bot en consola/log.

---

## 3. Manejo de mensajes repetidos (Idempotencia)

- **Detección:** se mantiene un conjunto en memoria thread-safe (`ConcurrentDictionary<string, byte>`) con los `messageId` ya procesados.
- **Operación atómica:** antes de ejecutar la máquina de estados, se intenta registrar el `messageId` con `TryAdd(messageId, 0)`.
- **Qué se hace cuando ya fue procesado (`TryAdd == false`):**
  1. **No** se vuelve a ejecutar la transición de estado.
  2. **No** se consulta nuevamente la API externa ni se altera `LastMessageAt`.
  3. Se registra en el log un evento de duplicado con el `messageId` y el teléfono enmascarado.
  4. Se responde **`200 OK`** con `{"status": "duplicate", ...}` para confirmar recepción al proveedor de WhatsApp y evitar que siga reintentando el mismo mensaje.
- *(Si ocurriera una excepción inesperada no controlada antes de completar el procesamiento, se libera el `messageId` para permitir un reintento legítimo; en producción los `messageId` se guardarían en Redis con TTL, p. ej. 24–72 h).*

---

## 4. Consumo de la API externa (`dummyjson.com`)

### Orden de llamadas
1. **Primero:** `GET https://dummyjson.com/users/{id}` — valida que el cliente exista antes de consultar sus productos.
2. **Segundo (solo si la primera devuelve `200 OK`):** `GET https://dummyjson.com/carts/user/{id}` — obtiene el arreglo `carts` y recorre los `products` de cada carrito.

### Manejo de escenarios
- **Si `/users/{id}` responde `404 Not Found`:**
  - **No** se llama a `/carts/user/{id}`.
  - El bot responde que el cliente no fue encontrado y pide el número de nuevo.
  - La conversación permanece en `ESPERANDO_ID`.
- **Si `/carts/user/{id}` responde `200 OK` con `carts` vacío (o sin productos):**
  - El bot informa que el cliente no tiene productos registrados y muestra el menú.
  - La conversación pasa a `MENU`.
- **Si `/carts/user/{id}` trae productos:**
  - Se calcula cada línea con precisión decimal (`decimal`): `subtotal = price × quantity`.
  - Se calcula el total como la suma de todas las líneas (`sum(price × quantity)`).
  - Se muestra el detalle, el total y el menú, y la conversación pasa a `MENU`.
- **Si cualquiera de las dos APIs falla o no responde (timeout configurado de 5 s, error de red/DNS, `5xx`, `429 Too Many Requests`, o JSON inválido):**
  - Se registra el fallo técnico en logs (endpoint, código HTTP o tipo de excepción y duración).
  - El bot responde con mensaje de disculpa, pide intentar más tarde y muestra el menú.
  - La conversación pasa a `MENU`.

---

## 5. Estrategia de Logs

### Qué se registra en el log
- Marca de tiempo y nivel de severidad (`Information`, `Warning`, `Error`).
- `messageId` del mensaje entrante.
- Teléfono del cliente **siempre enmascarado** (ej. `573001234567` → `57300****567`), incluso en las rutas de `GET /api/conversations/{phone}`.
- Transición de estado (`estadoAnterior -> estadoNuevo`) y detección de mensajes duplicados.
- Resultado de las llamadas a la API externa (servicio llamado, código HTTP y tiempo de respuesta en ms).
- Respuesta generada por el bot (para simular el canal de salida según los requisitos de la prueba).
- Errores técnicos y motivos de rechazo (`400`, timeouts, `429`, `5xx`).

### Qué datos NUNCA deben quedar en el log
- Número de teléfono completo sin enmascarar ni otros datos personales identificables (PII: documento de identidad, correo, dirección).
- Credenciales, tokens de autenticación, API keys, secretos de firma del webhook o encabezados `Authorization`.
- Datos financieros sensibles en un entorno real (números de tarjeta, claves, saldos confidenciales de cuentas).
- Cuerpos completos de mensajes sin sanitizar cuando puedan contener información sensible del cliente.
