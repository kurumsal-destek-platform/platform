#!/usr/bin/env bash
# Yük testini baştan sona çalıştırır ve loadtest/sonuc/RAPOR.md üretir.
#   bash loadtest/calistir.sh                 (proje klasöründe)
# Ayarlar: HEDEF (talep sayısı, 100000), SURE (her koşunun sabit yük süresi, 90s), SEVIYELER ("50 100 200")
#          ASISTAN (asistan sorusu oranı, ör. 0.01; Ollama açık olmalı). Yol haritası ölçümü: SURE=10m SEVIYELER="200"
# DİKKAT: veritabanına ~100.000 deneme talebi ekler. Demo verisine dönmek için: docker compose down -v
set -euo pipefail
cd "$(dirname "$0")/.."
HEDEF=${HEDEF:-100000}
SURE=${SURE:-90s}
SEVIYELER=${SEVIYELER:-"50 100 200"}
SURE_INDEKS=${SURE_INDEKS:-90s}   # indeks karşılaştırma koşusu; asıl ölçüm uzun olsa da kısa kalır
DC="docker compose -f docker-compose.yml -f loadtest/docker-compose.loadtest.yml"
mkdir -p loadtest/sonuc

echo "1) Sistem kuruluyor"
$DC up -d --build
for i in $(seq 1 60); do curl -fsS http://127.0.0.1:5235/health/ready >/dev/null 2>&1 && break; sleep 5; done
curl -fsS http://127.0.0.1:5235/health/ready >/dev/null

echo "2) Test verisi: $HEDEF talep"
$DC exec -T db psql -q -U platform -d platform -v hedef="$HEDEF" < loadtest/veri-uret.sql
$DC exec -T db psql -At -U platform -d platform -c 'SELECT count(*) FROM "Tickets"' > loadtest/sonuc/talep-sayisi.txt

kos() {   # kos <etiket> <vus>
  echo "   → $1 ($2 eşzamanlı kullanıcı)"
  $DC --profile loadtest run --rm -e ETIKET="$1" -e VUS="$2" -e SURE="$SURE" -e ASISTAN="${ASISTAN:-0}" k6 run --quiet /lt/k6/esenn.js || true
  sleep 65   # giriş sınırı (dakikada 10) sıfırlansın
}

echo "3) Ölçümler (indeksler açık)"
for v in $SEVIYELER; do kos "indeksli-$v" "$v"; done

echo "4) Karşılaştırma: indeksler kaldırıldı"
$DC exec -T db psql -q -U platform -d platform < loadtest/indeks-kaldir.sql
SURE="$SURE_INDEKS" kos "indekssiz-100" 100
$DC exec -T db psql -q -U platform -d platform < loadtest/indeks-ekle.sql

echo "5) Sorgu planları"
$DC exec -T db psql -U platform -d platform < loadtest/sorgu-plani.sql > loadtest/sonuc/sorgu-plani.txt 2>&1 || true

echo "6) Rapor"
python3 loadtest/rapor.py loadtest/sonuc
echo "Hazır: loadtest/sonuc/RAPOR.md"
