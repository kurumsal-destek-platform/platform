# Yedekten geri dönme provası: yedek al -> veritabanını sil -> yedekten kur -> satır sayılarını karşılaştır -> smoke testi.
#   powershell -ExecutionPolicy Bypass -File scripts\yedek-prova.ps1 -Onay
# DİKKAT: çalışan sistemin veritabanını siler ve az önce alınan yedekten geri yükler. Kullanıcılar bu sırada giremez.
# Başka bir kurulumda denemek için docker compose'un kendi değişkenleri kullanılır: COMPOSE_PROJECT_NAME, COMPOSE_FILE, COMPOSE_ENV_FILES
param(
    [switch]$Onay,        # verilmezse hiçbir şey yapılmaz
    [string]$Yedek = "",  # backups içindeki dosya adı; boşsa yeni yedek alınır
    [switch]$SmokeYok
)
$ErrorActionPreference = "Continue"
Set-Location (Split-Path $PSScriptRoot -Parent)
if (-not $Onay) {
    Write-Host "Bu prova veritabanını SİLİP yedekten geri yükler. Devam için -Onay ekleyin." -ForegroundColor Yellow
    exit 2
}
function Stop-Prova($m) { Write-Host "HATA: $m" -ForegroundColor Red; exit 1 }
function Invoke-Db($cmd) { docker compose exec -T backup sh -c $cmd; if ($LASTEXITCODE -ne 0) { Stop-Prova "komut başarısız: $cmd" } }

# Her tablonun gerçek satır sayısı (tahmini istatistik değil)
$say = "psql -h db -U platform -d platform -At -c `"select table_name || '=' || (xpath('/row/n/text()', query_to_xml(format('select count(*) as n from %I', table_name), false, true, '')))[1]::text from information_schema.tables where table_schema='public' and table_type='BASE TABLE' order by 1`""
$say = $say.Replace('"', '\"')

Write-Host "1) Uygulama durduruluyor (yedek ile karşılaştırma arasında veri değişmesin)"
docker compose stop api rag | Out-Null
if ($LASTEXITCODE -ne 0) { Stop-Prova "uygulama durdurulamadı" }
$once = Invoke-Db $say

if ($Yedek -eq "") {
    $Yedek = "platform-prova-$(Get-Date -Format yyyyMMdd-HHmmss).dump"
    Write-Host "2) Yedek alınıyor: $Yedek"
    $t = Get-Date
    Invoke-Db "pg_dump -h db -U platform -d platform -Fc -f /backups/$Yedek"
    $yedekSn = [math]::Round(((Get-Date) - $t).TotalSeconds, 1)
} else { $yedekSn = $null }
# Silmeden ÖNCE: yedek var mı ve içindekiler listelenebiliyor mu?
Invoke-Db "test -s /backups/$Yedek && pg_restore -l /backups/$Yedek > /dev/null"

Write-Host "3) Veritabanı siliniyor ve yedekten kuruluyor"
$t0 = Get-Date
Invoke-Db "dropdb -h db -U platform --force platform && createdb -h db -U platform platform"
Invoke-Db "pg_restore -h db -U platform -d platform --exit-on-error /backups/$Yedek"
$yukleSn = [math]::Round(((Get-Date) - $t0).TotalSeconds, 1)
$sonra = Invoke-Db $say

Write-Host "4) Uygulama açılıyor"
docker compose start api rag | Out-Null
$adres = "http://" + (docker compose port api 8080) + "/health/ready"
$hazir = $false
foreach ($i in 1..60) {
    try { if ((Invoke-WebRequest $adres -UseBasicParsing -TimeoutSec 3).StatusCode -eq 200) { $hazir = $true; break } } catch { Start-Sleep 1 }
}
if (-not $hazir) { Stop-Prova "API 60 denemede hazır olmadı: docker compose logs api" }
$toplamSn = [math]::Round(((Get-Date) - $t0).TotalSeconds, 1)

$fark = Compare-Object @($once) @($sonra)
if ($yedekSn -and $fark) { $fark | Format-Table | Out-String | Write-Host; Stop-Prova "satır sayıları yedekten önceyle aynı değil" }
Write-Host ("Satır sayıları: {0} tablo, {1}" -f @($sonra).Count, $(if ($fark) { "yedek eski olduğu için farklı olabilir" } else { "hepsi aynı" }))
if ($yedekSn) { Write-Host "Yedek alma: $yedekSn sn" }
Write-Host "Geri yükleme: $yukleSn sn · silmeden uygulamanın açılmasına kadar: $toplamSn sn" -ForegroundColor Green

if (-not $SmokeYok) {
    Write-Host "5) Smoke testi"
    docker compose exec -T rag python scripts/smoke_test.py
    exit $LASTEXITCODE
}
