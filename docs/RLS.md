# Veritabanı düzeyinde firma ayrımı (PostgreSQL satır düzeyi güvenlik)

ESENN çok kiracılıdır: Anka Lojistik ile Mavi Holding aynı veritabanını paylaşır. Bir firmanın başka firmanın tek bir satırını bile görmemesi, ürünün en temel güvenlik vaadidir. Bu vaadi artık **iki bağımsız katman** tutuyor.

| Katman | Nerede | Neyi korur | Neyi koruyamaz |
|---|---|---|---|
| 1. Uygulama filtresi | EF Core `HasQueryFilter(TenantId == oturumdaki firma)` | Normal yazılmış tüm sorgular | Filtresi unutulan sorgu, yanlış yerde `IgnoreQueryFilters()`, elle yazılmış SQL |
| 2. **Satır düzeyi güvenlik (RLS)** | PostgreSQL politikası | Veritabanına giden **her** sorgu, nasıl yazılmış olursa olsun | Sistem kapsamındaki işler (aşağıda) |

Bu, güvenlikte **derinlemesine savunma** (defense in depth) ilkesidir: bir katman hata yaparsa diğeri tutar.

## Nasıl çalışır

```
İstek (oturum: Anka) ──► API ──► bağlantı açılır
                                  │  SET ROLE esenn_app;                       ← kısıtlı rol
                                  │  set_config('app.tenant_id', '<Anka>')     ← firma
                                  ▼
                         SELECT * FROM "Tickets"        (WHERE yok!)
                                  │
                         PostgreSQL politikası: "TenantId" = app.tenant_id
                                  ▼
                         yalnızca Anka'nın satırları
```

- **Politika** (`esenn_firma`): `TenantId` sütunu olan her tabloda okuma için `USING`, yazma için `WITH CHECK`. Başka firmaya satır eklemek ya da bir satırı başka firmaya taşımak da engellenir. `Tenants` tablosunda kullanıcı yalnızca kendi firmasını görür.
- **Kısıtlı rol** (`esenn_app`): süper kullanıcı değil, RLS'i atlayamaz. Oturum açmış her istek bağlantıyı bu role geçirir (`TenantRlsInterceptor`). Docker'daki veritabanı kullanıcısı süper kullanıcıdır ve süper kullanıcılar RLS'e takılmaz; rol geçişi olmasaydı politika kâğıt üzerinde kalırdı.
- **Yeni tablolar otomatik korunur:** politikalar her açılışta yeniden uygulanır. `TenantId` sütunu olan her yeni tablo, kimsenin hatırlamasına gerek kalmadan korunur. Smoke testi korumasız tablo kalırsa hata verir.
- **RAG servisinin tabloları da korunur:** `rag_chunks`, `rag_tickets`, `rag_clusters` ve `rag_query_log` aynı politikayı taşır; servis sorgularını `esenn_app` rolü ve doğrulanmış firma kimliğiyle yapar. İndeksleme gibi bakım işleri servisin kendi rolüyle çalışır.
- **Bağlantı havuzu güvenli:** her bağlantı açılışında rol ve firma yeniden yazılır; havuzdan gelen bir bağlantı önceki isteğin firmasını taşıyamaz.

- **Performans notu:** RLS açıkken PostgreSQL, "leakproof" olmayan işleçlerde (dizi `@>` gibi) indeks kullanmaz ve tabloyu tarar. Böyle bir sorgu yazarken kısmi indeks kullanın; örnek: `IX_Tickets_TenantId_Takipcili` (docs/YUK-TESTI.md).

## Sistem kapsamı (bilinçli istisnalar)

Bazı işler firma bilmeden çalışmak zorundadır ve kendi rolüyle (RLS'siz) bağlanır:

- Giriş, kayıt ve Microsoft ile giriş: kullanıcı henüz giriş yapmamıştır, e-postadan firması bulunur.
- Arka plan görevleri (SLA takibi, saklama politikası, e-posta okuma, gece model eğitimi) ve migration.
- `/metrics` (yalnızca toplam sayılar).

Oturum açmış bir istek içinde firmalar arası bakmak gereken iki yer var. Bunlar `Db.AsSystemAsync(...)` ile **açıkça** işaretlidir, kodda tek tek aranabilir ve sonuç olarak firmaya ait veri değil yalnızca evet/hayır döndürür:

| Yer | Neden |
|---|---|
| `UsersController.Invite` | E-posta tüm sistemde benzersiz olmalı |
| `SsoAdminController` | Bir alan adı (ör. anka.com) iki firmada Microsoft girişine bağlanamaz |

## Kanıt: `GET /api/security/isolation` (yönetici)

Bu uç, aynı sayımı üç farklı yoldan yapar ve sonuçları yan yana gösterir:

```json
{
  "ok": true,
  "message": "Filtresiz ham SQL bile yalnızca bu firmanın 265 talebini görüyor; 30 tablo veritabanı düzeyinde korunuyor.",
  "dbRole": "esenn_app",
  "tickets": { "appFilter": 265, "filterDisabled": 265, "rawSql": 265, "tenantsVisible": 1 },
  "protectedTables": 30,
  "unprotectedTables": []
}
```

- `appFilter`: normal yoldan (uygulama filtresiyle) sayım.
- `filterDisabled`: uygulama filtresi kapatılmış (`IgnoreQueryFilters`) sayım. Katman 1 bilerek devre dışı bırakılır.
- `rawSql`: `SELECT count(*) FROM "Tickets"`, hiçbir `WHERE` olmadan.

Üçü de aynı sayıyı verir ve görünen firma sayısı 1'dir. Mavi Holding yöneticisi aynı ucu çağırdığında kendi sayısını görür.

### Sunumda canlı gösterim (1 dakika)

```powershell
# Veritabanında toplam talep (sistem kullanıcısı, RLS dışı): iki firmanın toplamı
docker compose exec db psql -U platform -d platform -c 'SELECT "TenantId", count(*) FROM "Tickets" GROUP BY 1;'

# Aynı sorgu, uygulamanın kullandığı kısıtlı rol ve Anka oturumuyla: sadece Anka
docker compose exec db psql -U platform -d platform -c "SET ROLE esenn_app; SELECT set_config('app.tenant_id', (SELECT \"Id\"::text FROM \"Tenants\" WHERE \"Name\"='Anka Lojistik'), false); SELECT \"TenantId\", count(*) FROM \"Tickets\" GROUP BY 1;"

# Firma ayarı olmadan kısıtlı rol: hiçbir şey (varsayılan: kapalı)
docker compose exec db psql -U platform -d platform -c 'SET ROLE esenn_app; SELECT count(*) FROM "Tickets";'
```

Son sorgunun 0 döndürmesi önemlidir: firma bilgisi eksikse varsayılan davranış "hiçbir şey göstermemek"tir (fail-closed), "her şeyi göstermek" değil.

## Bedeli

Her bağlantı açılışında tek bir ek komut (`SET ROLE` + `set_config`) gider. Yük testi (`docs/YUK-TESTI.md`) bu değişiklikle de eşikleri karşılar.

## Testler

- Smoke: **Veritabanı düzeyinde firma ayrımı (RLS)**. Anka ve Mavi yöneticileri için kısıtlı rolün kullanıldığını, ham SQL'in tek firma gördüğünü, üç sayımın eşit olduğunu ve korumasız tablo kalmadığını doğrular. Çalışan bu ekranı açamaz.
- Mevcut 50'den fazla smoke kontrolünün tamamı RLS açıkken çalışır. Bu, normal akışların (talep, onay, rapor, e-posta, MFA, SSO…) bozulmadığının kanıtıdır.
- Karar kaydı: `docs/adr/0004-veritabani-duzeyinde-firma-ayrimi.md`.
