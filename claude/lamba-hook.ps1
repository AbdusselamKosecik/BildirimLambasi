# Claude Code hook'u -> Bildirim Lambasi (http://localhost:9998/)
# Kullanim (settings.json):  powershell -NoProfile -ExecutionPolicy Bypass -File <bu dosya> stop|question|notification
# Claude Code olay verisini stdin'den JSON olarak verir. Lamba kapaliysa sessizce cikar; Claude'u asla bloklamaz.
param([string]$Event = "")

$ErrorActionPreference = 'SilentlyContinue'
[Console]::InputEncoding = [Text.Encoding]::UTF8

$data = $null
try { $data = [Console]::In.ReadToEnd() | ConvertFrom-Json } catch {}

$project = if ($data.cwd) { Split-Path $data.cwd -Leaf } else { 'Claude' }
$check = [char]0x2713   # ✓
$sound = $true

switch ($Event) {
    'stop' {
        $title = "$check $project - Claude bitirdi"
    }
    'question' {
        $q = $data.tool_input.questions | Select-Object -First 1
        $text = if ($q.question) { $q.question } else { 'Claude soru soruyor' }
        $title = "? $project - $text"
    }
    'notification' {
        switch ($data.notification_type) {
            'idle_prompt' { exit 0 }   # Stop zaten bildirdi; 60 sn sonraki "bekliyor" tekrarini atla
            'permission_prompt' { $title = "! $project - Izin bekliyor: $($data.message)" }
            default { $title = "! $project - $($data.message)" }
        }
    }
    default { exit 0 }
}

$body = @{ title = $title; sound = $sound } | ConvertTo-Json -Compress
try {
    # 127.0.0.1: "localhost" IPv6'ya giderse eski surumlerde ~2 sn gecikme olur.
    Invoke-RestMethod -Method Post -Uri 'http://127.0.0.1:9998/' -TimeoutSec 2 `
        -ContentType 'application/json; charset=utf-8' `
        -Body ([Text.Encoding]::UTF8.GetBytes($body)) | Out-Null
} catch {}
exit 0
