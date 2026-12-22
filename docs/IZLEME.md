# İzleme: Prometheus + Grafana

Sistemin "şu an nasıl" olduğunu tek ekranda gösterir: API trafiği ve yanıt süreleri, yapay zekâ servisinin hızı, açık talepler, SLA'sı aşılanlar, onay bekleyenler, güvenlik olayları (401/403/429), bellek ve veritabanı bağlantıları. Kurallara uyan bir sorun çıktığında uyarı verir.

## Açma

```powershell
docker compose --profile izleme up -d
```

| Adres | Ne |
|---|---|
| http://localhost:3000 | Grafana: **ESENN — canlı durum** panosu (giriş gerekmez, sadece görüntüleme; düzenlemek için `esenn` / `.env`'deki `GRAFANA_PASSWORD`) |
| http://localhost:9090/alerts | Prometheus uyarıları |
| http://localhost:5235/metrics | Ham ölçümler (yalnızca bu bilgisayardan) |

Normal `docker compose up -d` izlemeyi açmaz; profil isteğe bağlıdır.

## Ölçümler

API paket kullanmadan Prometheus metin biçiminde ölçüm üretir (`backend/src/Platform.Api/Metrics.cs`):

| Ölçüm | Tür | Açıklama |
|---|---|---|
| `esenn_http_requests_total{method,route,status}` | sayaç | Uç şablonuna göre istekler (`/api/tickets/{id}` — kimlik etikete girmez, etiket sayısı sınırlı kalır). Sonuç: `2xx`, `4xx`, `5xx`; güvenlik açısından önemli olanlar ayrı: `401`, `403`, `404`, `429` |
| `esenn_http_request_duration_seconds` | histogram | Yanıt süresi (5 ms – 10 sn kovaları) |
| `esenn_http_requests_in_flight` | gösterge | Eşzamanlı işlenen istek |
| `esenn_outbound_request_duration_seconds{target}` | histogram | RAG, Ollama ve e-posta sunucusu çağrı süreleri |
| `esenn_outbound_requests_total{target,outcome}` | sayaç | İç servis çağrıları ve hataları |
| `esenn_tickets{status}` | gösterge | Durumlarına göre talepler |
| `esenn_tickets_sla_breached_open` | gösterge | Çözüm süresi aşılmış açık talepler |
| `esenn_tickets_created_last_hour`, `esenn_approvals_pending`, `esenn_sessions_active`, `esenn_audit_log_rows` | gösterge | İş ölçümleri |
| `process_*`, `dotnet_*` | — | Bellek, işlemci, GC, iş parçacığı havuzu |
| `pg_stat_database_*` | — | PostgreSQL (postgres-exporter) |

İş ölçümleri veritabanından en fazla 15 saniyede bir hesaplanır; Prometheus'un her okuması sorgu atmaz.

## Uyarılar (`monitoring/uyarilar.yml`)

| Uyarı | Koşul |
|---|---|
| APIKapali | API 1 dakika yanıt vermiyor |
| SunucuHatalariArtti | 5 dakika boyunca isteklerin %5'inden fazlası 5xx |
| YanitSuresiYuksek | 10 dakika boyunca p95 > 1 sn |
| SLAAsimiVar | 15 dakikadır çözüm süresi aşılmış açık talep var |
| YapayZekaYavas / YapayZekaHatalari | RAG p95 > 5 sn ya da hata veriyor |
| GirisSaldirisiSuphesi | Giriş hız sınırı dakikada 5'ten fazla aşılıyor |

## Güvenlik

- `/metrics` nginx üzerinden dışarı açılmaz (`http://<sunucu>:5173/metrics` ölçüm döndürmez); API kapısı yalnızca bu bilgisayara bağlıdır.
- Proxy üzerinden gelen istek (`X-Forwarded-For`) reddedilir.
- Ölçümlerde kişisel veri yoktur: kullanıcı, firma adı ya da kayıt kimliği etiketlere girmez.
- İsteğe bağlı: `.env`'de `METRICS_TOKEN` verilirse `/metrics` `Authorization: Bearer <token>` ister (Prometheus'a da eklenmeli).
- Grafana ve Prometheus yalnızca `127.0.0.1`'e bağlıdır.

## Sunum ipucu

Yük testi (`docs/YUK-TESTI.md`) çalışırken Grafana'yı açık tutun: istek/sn ve p95 grafiklerinin yük altında nasıl değiştiği canlı görünür.

## Panoyu değiştirmek

Pano `monitoring/grafana/panel-uret.py` ile üretilir: düzenleyip `python3 monitoring/grafana/panel-uret.py` çalıştırın, `docker compose --profile izleme restart grafana`.
