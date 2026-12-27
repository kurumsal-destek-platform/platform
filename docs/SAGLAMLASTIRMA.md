# Sağlamlaştırma: doğal dille sorgu, performans, sağlık, saklama, log

## Doğal dille sorgu — `POST /api/ask-data` `{question}`

"Geçen ay muhasebede SLA'yı aşan yazıcı talepleri", "son 10 gün Ali'nin baktığı kritik talepler", "kasım ayında e-posta sorunlarının ortalama çözüm süresi", "bu hafta açık talepler kategoriye göre".

1. Önce RAG'deki dil modeline sorulur (`POST /parse-query`); yoksa ya da emin değilse (`confidence < 0.5`) backend'deki Türkçe kurallar çözer (`mode: model | rules`). Kurallar ekleri tolere eder: muhasebe**de**, Ali**'nin**, yazıcı**lar**.
2. Sonuç her zaman aynı yapıda bir filtredir; veritabanına **sadece beyaz listedeki alanlar** uygulanır (tarih, durum, öncelik, kategori, departman, atanan, talep eden, atanmamış, SLA aşımı). Model SQL yazamaz, listede olmayan kategori/kişi uyduramaz.
3. Cevap: `chips` (arayüzde "şöyle anladım" çipleri, kullanıcı düzeltebilir), `total`, `value` (sayı / ortalama çözüm saati / memnuniyet), `groups` (kategori, departman, kişi, öncelik, durum, gün, hafta, ay), ilk 50 talep.
4. Çalışan sadece kendi taleplerinde sorgular (kişi ve departman gruplaması kapalı).

**RAG için sözleşme (Naciye):** istek `{tenant_id, question, now, categories, departments, people:[{id,name}]}` → cevap `{confidence, filter:{status[], priority[], category[], department[], created_from, created_to, assignee, reporter, sla_breached, unassigned}, group_by, metric, chips[]}`. Tarihleri model değil kural çözerse daha güvenilir (yol haritası: 2. hafta). RAG tarafı hazır; nasıl çalıştığı, ek alanları ve ölçümü: [YAPAY-ZEKA.md](YAPAY-ZEKA.md).

## Performans indeksleri

Taleplerde (firma + tarih), (firma + durum), atanan, talep eden; görevlerde proje; yorum ve eklerde bağlı kayıt; makalelerde firma. PostgreSQL yabancı anahtarlara kendiliğinden indeks açmaz; liste, filtre ve raporlar artık tam tablo taraması yapmaz.

## Sağlık kontrolleri

| Adres | Ne söyler | Kim kullanır |
|---|---|---|
| `/health` | Uygulama ayakta (bağımlılığa bakmaz) | Docker / Kubernetes "liveness" |
| `/health/ready` | Veritabanına gerçekten bağlanabiliyor | Yük dengeleyici / "readiness" (hazır değilse trafik gönderilmez) |

## Saklama politikası (KVKK m.4)

Admin: `GET` / `PUT /api/privacy/retention` `{auditRetentionDays, ticketRetentionDays}`.

- **Denetim kaydı**: varsayılan 730 gün (90 gün – 10 yıl). Süresi dolan kayıtlar silinir.
- **Kapanmış talep içerikleri**: varsayılan kapalı. Açılırsa (90 gün – 10 yıl) çözümünden o kadar gün geçmiş taleplerin başlığı, açıklaması, form cevapları, çözüm notu, yorum puanı yorumu, yazışmaları ve ekleri silinir; talep "[Saklama süresi doldu] <kategori>" olarak raporlarda kalır (kategori, öncelik, süreler, SLA, puan). Eski asistan soruları da silinir.
- 6 saatte bir çalışır (birden fazla API kopyasında tek seferlik), her çalışma denetim kaydına yazılır.

## Log

Her log satırında `TraceId`, `UserId`, `TenantId` var (`LOG_JSON=true` ile JSON). Kullanıcıya gösterilen hata takip numarası (`traceId`) ile log'da aynı satır bulunur.

## Bağımlılık taraması

Bu oturumda NuGet kapalı olduğundan çalıştırılamadı. Kod dondurmadan önce yerelde:

```
cd backend
dotnet list package --vulnerable --include-transitive
```

Çıkan paketler güncellenir, sonuç final raporuna eklenir.
