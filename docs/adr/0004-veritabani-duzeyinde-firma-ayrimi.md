# ADR-0004: Firma ayrımını veritabanı düzeyinde de uygulamak (RLS)

**Durum:** Kabul · **Tarih:** 2026-12-23

## Bağlam
Birden fazla firma aynı veritabanını paylaşır (çok kiracılı). Firma ayrımı yalnızca uygulama kodundaki filtreye (EF Core `HasQueryFilter`) dayanıyordu. Tek bir hata (unutulan filtre, yanlış yerde `IgnoreQueryFilters`, elle yazılmış SQL) bir firmanın verisini diğerine açabilir. Bu, kurumsal bir ürün için en ağır güvenlik olayıdır.

## Karar
PostgreSQL satır düzeyi güvenlik (RLS) ikinci katman olarak eklendi:
- `TenantId` sütunu olan her tabloda politika: yalnızca `app.tenant_id` firmasının satırları okunur ve yazılır.
- Oturum açmış her istek bağlantıyı süper kullanıcı olmayan `esenn_app` rolüne geçirir ve firma kimliğini yazar.
- Firma bilmeden çalışması gereken işler (giriş, arka plan görevleri, migration) sistem kapsamında çalışır. Oturumlu istekte firmalar arası bakış yalnızca açık `AsSystemAsync` ile yapılır (iki yer, belgelenmiş).
- Politikalar her açılışta yeniden uygulanır; yeni tablolar kendiliğinden korunur.

## Değerlendirilen alternatifler
| Seçenek | Neden seçilmedi |
|---|---|
| Sadece uygulama filtresi | Tek katman; bir kod hatası doğrudan veri sızıntısı |
| Firma başına ayrı veritabanı / şema | En güçlü ayrım, ama yüzlerce firmada migration, yedek ve bağlantı havuzu yönetimi ağırlaşır; tek sunuculu kurulum hedefiyle uyumsuz |
| Firma başına ayrı veritabanı kullanıcısı | Bağlantı havuzu firma sayısı kadar bölünür |

## Sonuçlar
- Derinlemesine savunma: uygulama filtresi aşılsa bile veritabanı başka firmanın satırını döndürmez, yazdırmaz.
- Varsayılan kapalı (fail-closed): firma bilgisi eksik kısıtlı bağlantı hiçbir satır görmez.
- Kanıtlanabilir: `GET /api/security/isolation` ve smoke testi.
- Bedel: her bağlantı açılışında bir ek komut; sistem kapsamı istisnaları dikkatle yönetilmeli. Ayrıntı: [RLS.md](../RLS.md).
