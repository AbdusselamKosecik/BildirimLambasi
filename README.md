# Bildirim Lambası

Windows için ekranda her zaman üstte duran küçük bir lamba. **9998** portunu dinler;
bildirim gelince kırmızı yanıp söner, başlığı yanında gösterir ve ses çalar.
İsteğe bağlı bir **Pomodoro sayacı** da içerir.

## Kullanım

| Eylem | Sonuç |
|---|---|
| Sol tık (bildirim varken) | Lamba söner, yanıp sönme durur (son başlık ipucunda kalır) |
| Sol tık (bildirim yokken, Pomodoro aktif) | Sayacı başlatır / duraklatır |
| Sürükle | Lambayı taşır — konum kaydedilir |
| Sağ tık / tepsi simgesi | Menü: test, söndür, **Sessiz**, **Pomodoro**, konumu sıfırla, Windows ile başlat, çıkış |

Lamba ekranın sağ yarısındaysa başlık sola, sol yarısındaysa sağa doğru açılır.
Birden fazla bildirim birikirse son başlık ve `(+N)` gösterilir.

Lamba renkleri: **yeşil** dinliyor · **kırmızı (yanıp sönen)** bildirim ·
**turuncu** Pomodoro çalışma · **camgöbeği** Pomodoro mola · üstünde çizgi = sessiz.

## Bildirim gönderme

```bash
# JSON (önerilen)
curl -H "Content-Type: application/json" -d '{"title":"Derleme bitti"}' http://localhost:9998/

# JSON — bu bildirim için ses çalma
curl -H "Content-Type: application/json" -d '{"title":"Sessiz bildirim","sound":false}' http://localhost:9998/

# Sorgu dizesi (tarayıcıdan da olur)
curl "http://localhost:9998/?title=Merhaba&sound=0"

# Düz metin
curl -d "Merhaba" http://localhost:9998/
```

```powershell
Invoke-RestMethod -Method Post -Uri http://localhost:9998/ -ContentType 'application/json' `
  -Body (@{ title = 'Yedekleme tamamlandı' } | ConvertTo-Json)
```

- Başlık alanı: `title` (alternatifler: `baslik`, `message`, `text`)
- Ses alanı: `sound` / `ses` → `true/false`, `1/0`, `evet/hayır`
- Yanıtlar: `200 ok`, başlık yoksa `400` + kullanım örneği, CORS açık (`OPTIONS` → `204`)
- HTTP olmayan düz TCP metni de kabul edilir: `echo Merhaba | ncat localhost 9998`

Sunucu tüm ağ arayüzlerinde dinler; başka bir makineden göndermek için ilk açılışta
Windows Güvenlik Duvarı izni gerekir.

## Ayarlar

`%APPDATA%\BildirimLambasi\settings.json` (menü → *Ayar dosyasını aç*). Değişiklikten sonra uygulamayı yeniden başlatın.

| Alan | Varsayılan | Açıklama |
|---|---|---|
| `Port` | `9998` | Dinlenen port |
| `Muted` | `false` | Tüm bildirimler sessiz |
| `SoundFile` | `null` | Özel `.wav` yolu; boşsa Windows uyarı sesi |
| `PomodoroEnabled` | `false` | Pomodoro sayacı görünür/aktif |
| `PomodoroWorkMinutes` | `25` | Çalışma süresi |
| `PomodoroShortBreakMinutes` | `5` | Kısa mola |
| `PomodoroLongBreakMinutes` | `15` | Uzun mola |
| `PomodoroLongBreakEvery` | `4` | Kaç çalışmada bir uzun mola |
| `PomodoroAutoStart` | `false` | Aşama bitince sonrakini kendiliğinden başlat |

Pomodoro aşaması bitince lamba normal bir bildirim gibi yanıp söner (🍅 *Çalışma bitti → Mola*).

## Kurulum (Windows ile başlat)

```powershell
powershell -ExecutionPolicy Bypass -File .\install.ps1
```

`%LOCALAPPDATA%\Programs\BildirimLambasi\` altına tek dosya exe olarak kurar, `HKCU\...\Run`
kaydını yazar ve lambayı başlatır. Güncellemek için aynı komutu tekrar çalıştırın; ayarlar
(konum, sessiz, Pomodoro) korunur. Lambanın konumu sürükleme bitince ve kapanırken kaydedilir.

## Claude Code entegrasyonu

`claude/lamba-hook.ps1` Claude Code hook'larından gelen JSON'u okuyup lambaya gönderir:

| Olay | Lambada |
|---|---|
| `Stop` — Claude turu bitirdi | `✓ <proje> - Claude bitirdi` |
| `PreToolUse` / `AskUserQuestion` — soru soruyor | `? <proje> - <soru>` |
| `Notification` — izin bekliyor | `! <proje> - Izin bekliyor: ...` (60 sn'lik `idle_prompt` tekrarı atlanır) |

`~/.claude/settings.json` içine:

```json
"hooks": {
  "Stop": [{ "hooks": [{ "type": "command", "async": true, "timeout": 10,
    "command": "powershell -NoProfile -ExecutionPolicy Bypass -File \"X:/GitHub/Abdusselam/BildirimLambasi/claude/lamba-hook.ps1\" stop" }] }],
  "Notification": [{ "hooks": [{ "type": "command", "async": true, "timeout": 10,
    "command": "powershell -NoProfile -ExecutionPolicy Bypass -File \"X:/GitHub/Abdusselam/BildirimLambasi/claude/lamba-hook.ps1\" notification" }] }],
  "PreToolUse": [{ "matcher": "AskUserQuestion", "hooks": [{ "type": "command", "async": true, "timeout": 10,
    "command": "powershell -NoProfile -ExecutionPolicy Bypass -File \"X:/GitHub/Abdusselam/BildirimLambasi/claude/lamba-hook.ps1\" question" }] }]
}
```

Hook `127.0.0.1` kullanır ve lamba kapalıysa sessizce çıkar; `async` olduğu için Claude'u bekletmez.

## Derleme

.NET 10 SDK gerekir.

```powershell
dotnet build -c Release
# Tek dosya exe:
dotnet publish -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o publish
```

## Dosyalar

- `Program.cs` — giriş, tek örnek kilidi, menü, tepsi simgesi, otomatik başlatma
- `LampForm.cs` — lamba penceresi: çizim, yanıp sönme, sürükleme, ses
- `NotificationServer.cs` — `TcpListener` tabanlı küçük HTTP/TCP sunucu
- `RequestParser.cs` — sorgu / JSON / form / düz metin çözümleme
- `PomodoroTimer.cs` — UI'dan bağımsız Pomodoro mantığı
- `Settings.cs` — JSON ayarlar
