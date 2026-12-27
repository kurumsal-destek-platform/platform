#!/usr/bin/env bash
# OWASP ZAP güvenlik taraması: (1) arayüz için pasif tarama, (2) API'nin tüm uçlarına oturum açmış aktif tarama.
#   bash security/zap/calistir.sh            (proje klasöründe)
# Çıktı: security/zap/sonuc/ (HTML + Markdown + JSON raporlar)
set -uo pipefail
cd "$(dirname "$0")/../.."
DC="docker compose -f docker-compose.yml -f security/docker-compose.scan.yml"
OUT=security/zap/sonuc
ZAP=${ZAP_IMAGE:-ghcr.io/zaproxy/zaproxy:stable}
mkdir -p $OUT && chmod 777 $OUT

$DC up -d --build
for i in $(seq 1 60); do curl -fsS http://127.0.0.1:5235/health/ready >/dev/null 2>&1 && break; sleep 5; done

# Token gövdede dönmez (AUTH_BODY_TOKEN=false); httpOnly çerezden okunur
TOKEN=$(curl -fsS -o /dev/null -c - http://127.0.0.1:5173/api/auth/login -H 'Content-Type: application/json' \
  -d '{"email":"admin@anka.com","password":"Demo123!"}' | awk '$6=="esenn_at"{print $7}')
curl -fsS http://127.0.0.1:5173/swagger/v1/swagger.json -o $OUT/swagger-tam.json
python3 security/zap/kapsam.py $OUT/swagger-tam.json $OUT/openapi.json http://127.0.0.1:5173

echo "1) Arayüz: pasif tarama"
docker run --rm --network host -v "$PWD/$OUT:/zap/wrk:rw" -v "$PWD/security/zap/kurallar.tsv:/zap/kurallar.tsv:ro" $ZAP \
  zap-baseline.py -t http://127.0.0.1:5173 -c /zap/kurallar.tsv -I -j \
  -r arayuz.html -w arayuz.md -J arayuz.json
B=$?

echo "2) API: oturum açmış aktif tarama"
docker run --rm --network host -v "$PWD/$OUT:/zap/wrk:rw" -v "$PWD/security/zap/kurallar.tsv:/zap/kurallar.tsv:ro" $ZAP \
  zap-api-scan.py -t /zap/wrk/openapi.json -f openapi -c /zap/kurallar.tsv -I \
  -r api.html -w api.md -J api.json \
  -z "-config replacer.full_list(0).description=oturum -config replacer.full_list(0).enabled=true \
      -config replacer.full_list(0).matchtype=REQ_HEADER -config replacer.full_list(0).matchstr=Authorization \
      -config replacer.full_list(0).regex=false -config replacer.full_list(0).replacement=Bearer\ $TOKEN"
A=$?

python3 security/zap/ozet.py $OUT
# -I: uyarılar işi kırmaz; sadece FAIL seviyesindeki bulgular (ozet.py yüksek risk sayar) kırmızı yapar
exit $?
