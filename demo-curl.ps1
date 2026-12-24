param(
    [string]$BaseUrl = "http://localhost:5000",
    [string]$Phone = "573001234567"
)

$ErrorActionPreference = "Stop"

function Invoke-WebhookStep {
    param(
        [string]$Title,
        [string]$MessageId,
        [string]$Text
    )

    Write-Host "`n=== $Title ===" -ForegroundColor Cyan
    $payload = @{
        from      = $Phone
        messageId = $MessageId
        name      = "Emily"
        type      = "text"
        text      = $Text
    } | ConvertTo-Json

    $resp = Invoke-RestMethod -Method Post -Uri "$BaseUrl/api/webhook/whatsapp" -ContentType "application/json" -Body $payload
    Write-Host ("Status: {0} | Estado: {1}" -f $resp.status, $resp.state) -ForegroundColor Green
    if ($resp.botReply) {
        Write-Host $resp.botReply
    } elseif ($resp.detail) {
        Write-Host $resp.detail -ForegroundColor Yellow
    }
}

Write-Host "=== 1) Validacion 400 (sin messageId) ===" -ForegroundColor Cyan
try {
    Invoke-WebRequest -Method Post -Uri "$BaseUrl/api/webhook/whatsapp" -ContentType "application/json" -Body "{`"from`":`"$Phone`",`"text`":`"hola`"}" | Out-Null
} catch {
    Write-Host ("HTTP {0} (esperado 400)" -f $_.Exception.Response.StatusCode.value__) -ForegroundColor Yellow
}

Invoke-WebhookStep -Title "2) INICIO -> hola" -MessageId "demo-001" -Text "hola"
Invoke-WebhookStep -Title "3) Duplicado demo-001 (debe ignorarse)" -MessageId "demo-001" -Text "1"
Invoke-WebhookStep -Title "4) MENU -> opcion invalida (9)" -MessageId "demo-002" -Text "9"
Invoke-WebhookStep -Title "5) MENU -> 1 (Mis productos)" -MessageId "demo-003" -Text "1"

Write-Host "`n=== 6) Consulta soporte GET /api/conversations/$Phone ===" -ForegroundColor Cyan
$status = Invoke-RestMethod -Uri "$BaseUrl/api/conversations/$Phone"
$status | ConvertTo-Json | Write-Host

Invoke-WebhookStep -Title "7) ESPERANDO_ID -> no numerico (abc)" -MessageId "demo-004" -Text "abc"
Invoke-WebhookStep -Title "8) ESPERANDO_ID -> ID inexistente (99999)" -MessageId "demo-005" -Text "99999"
Invoke-WebhookStep -Title "9) ESPERANDO_ID -> ID existente DummyJSON (1)" -MessageId "demo-006" -Text "1"
Invoke-WebhookStep -Title "10) MENU -> 2 (Asesor)" -MessageId "demo-007" -Text "2"

Write-Host "`n=== 11) Consulta soporte cliente inexistente (esperado 404) ===" -ForegroundColor Cyan
try {
    Invoke-WebRequest -Uri "$BaseUrl/api/conversations/573009999999" | Out-Null
} catch {
    Write-Host ("HTTP {0} (esperado 404)" -f $_.Exception.Response.StatusCode.value__) -ForegroundColor Yellow
}
