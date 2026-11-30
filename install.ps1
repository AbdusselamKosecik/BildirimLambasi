# Bildirim Lambasi kurulumu:
#  1) Calisan ornegi kapatir
#  2) %LOCALAPPDATA%\Programs\BildirimLambasi altina tek dosya exe olarak publish eder
#  3) Windows ile baslat kaydini (HKCU\...\Run) bu exe'ye yazar
#  4) Lambayi baslatir
# Ayarlar (konum, sessiz, pomodoro) %APPDATA%\BildirimLambasi\settings.json'da kalir; kurulum onlara dokunmaz.
$ErrorActionPreference = 'Stop'
$target = Join-Path $env:LOCALAPPDATA 'Programs\BildirimLambasi'
$exe = Join-Path $target 'BildirimLambasi.exe'

Get-Process BildirimLambasi -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 500

dotnet publish "$PSScriptRoot\BildirimLambasi.csproj" -c Release -r win-x64 --self-contained false `
    -p:PublishSingleFile=true -o $target
if ($LASTEXITCODE -ne 0) { throw "publish basarisiz" }

Set-ItemProperty -Path 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' -Name 'BildirimLambasi' -Value "`"$exe`""

Start-Process $exe
Write-Host "Kuruldu: $exe (Windows ile baslar)"
