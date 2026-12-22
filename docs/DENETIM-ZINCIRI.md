# Değiştirilemez denetim kaydı (hash zinciri)

Denetim kaydı "kim, ne zaman, ne yaptı" sorusunun cevabıdır. Değeri, sonradan değiştirilemediğine güvenilebilmesine bağlıdır: veritabanına erişen bir yönetici kendi izini silebiliyorsa kayıt kanıt olmaktan çıkar. ESENN her denetim kaydını bir öncekine kriptografik olarak bağlar; tek bir satır değiştirilir, silinir ya da araya eklenirse doğrulama ilk bozuk kaydı gösterir.

## Nasıl çalışır

Her kayıt üç alan taşır:

| Alan | Anlamı |
|---|---|
| `Seq` | Firmaya özel sıra numarası (1, 2, 3 …). Boşluk = silinmiş kayıt |
| `PrevHash` | Bir önceki kaydın özeti |
| `Hash` | `HMAC-SHA256(anahtar, Seq │ firma │ kullanıcı │ zaman │ yöntem │ adres │ sonuç │ işlem │ PrevHash)` |

```
#1 ──► #2 ──► #3 ──► #4 ──► …
 hash   prev=#1  prev=#2  prev=#3
```

- **Anahtar veritabanında değildir.** Sunucu yapılandırmasındadır (`AUDIT_CHAIN_KEY`, verilmezse `JWT_KEY`'den türetilir). Veritabanını ele geçiren biri satırı değiştirip özeti yeniden hesaplayamaz; düz SHA-256 olsaydı tüm zinciri baştan hesaplayıp izini örtebilirdi.
- **Aynı anda yazan istekler** sırayı bozmasın diye kayıt eklenirken firmaya özel bir PostgreSQL kilidi (`pg_advisory_xact_lock`) alınır; `(TenantId, Seq)` üzerinde benzersiz indeks ikinci bir güvencedir.
- **Zaman** Postgres'in mikro saniye hassasiyetine kırpılarak özetlenir; okunan değer yazılanla birebir aynıdır.
- **Eski kayıtlar** (bu özellikten önce yazılanlar) API ilk açıldığında bir kez zaman sırasıyla zincire bağlanır.

## KVKK ile çatışmaz

Kişisel veri silme hakkı (KVKK md. 11) ile "hiçbir şey değiştirilemez" ilkesi ilk bakışta çelişir. Çözüm: **ad (`UserName`) ve IP özete girmez**, işlemi yapanı kimliği (`UserId`) temsil eder. Bir çalışanın verisi anonimleştirildiğinde adı ve IP'si silinir, zincir sağlam kalır; "bu işlemi bir kullanıcı yaptı" gerçeği değişmez.

## Saklama politikası ile çalışır

Saklama süresi dolan eski kayıtlar silinirken silinen son kaydın sıra numarası ve özeti firma ayarlarına "başlangıç noktası" olarak yazılır (`AuditPrunedThroughSeq`, `AuditPrunedHash`). Doğrulama oradan başlar; meşru silme "eksik kayıt" sayılmaz, başlangıçtan sonraki her boşluk ise yakalanır.

## Kullanım

`GET /api/audit/verify` (yönetici):

```json
{
  "ok": true,
  "message": "Denetim kaydı sağlam: 1284 kayıt (#1–#1284) zincir halinde doğrulandı.",
  "checked": 1284, "firstSeq": 1, "lastSeq": 1284,
  "headHash": "9f2c…",
  "problems": [],
  "ms": 41
}
```

Bozuk zincirde `problems` her sorunu türüyle verir: `değiştirilmiş`, `eksik`, `bağ koptu`, `sıra dışı`.

`GET /api/audit` ve CSV dışa aktarma artık her satırın sıra numarasını ve özetini de içerir.

## Canlı gösterim (sunum için, 1 dakika)

```powershell
# 1) Zincir sağlam
#    Yönetici olarak giriş yapıp tarayıcıda: http://localhost:5173/api/audit/verify   → "ok": true

# 2) Veritabanında bir kaydı "sessizce" değiştir (saldırganı oynuyoruz)
docker compose exec db psql -U platform -d platform -c "UPDATE \"AuditLogs\" SET \"Action\" = 'Hiçbir şey yapmadı' WHERE \"Seq\" = 5;"

# 3) Tekrar doğrula → "ok": false, "ilk sorun #5: kaydın içeriği yazıldıktan sonra değiştirilmiş"

# 4) İz silme denemesi: kaydı tamamen sil
docker compose exec db psql -U platform -d platform -c "DELETE FROM \"AuditLogs\" WHERE \"Seq\" = 8;"
#    → "#8–#8 arası kayıt silinmiş"

# Demoyu sıfırlamak için: docker compose down -v ; docker compose up -d
```

## Sınırlar (bilerek)

- **Sondan silme.** En son kayıtlar silinirse zincirin içinde iz kalmaz (kalan zincir tutarlıdır). Bu yüzden doğrulama son özeti (`headHash`) verir: bu değer düzenli olarak dışarıda (ör. haftalık rapor, ayrı bir sistem) saklanırsa sondan silme de anlaşılır. Sonraki adım: son özetin günlük olarak harici bir zaman damgası hizmetine (RFC 3161) imzalatılması.
- **Anahtarın kendisi.** Hem veritabanına hem sunucu yapılandırmasına erişen biri zinciri yeniden yazabilir. Bu yüzden canlıda `AUDIT_CHAIN_KEY` ayrı tutulmalı ve yedeklenmelidir; anahtar değişirse eski kayıtlar doğrulanamaz.

## Testler

- xUnit `AuditChainTests` (12 test): sağlam zincir, içerik/zaman/kullanıcı değişikliği, araya ekleme, silme, anahtarsız yeniden hesaplama, KVKK anonimleştirme, saklama sonrası başlangıç noktası.
- Smoke: "Değiştirilemez denetim kaydı (hash zinciri)".
