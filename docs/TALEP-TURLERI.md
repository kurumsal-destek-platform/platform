# Talep türleri ve onay akışı

**Ne çözer:** "Yeni bilgisayar", "yazılım lisansı", "erişim yetkisi" gibi talepler destek ekibine düşmeden önce bir yöneticinin onayını ister. Bugün bu çoğu şirkette e-posta zinciriyle yürür ve kaybolur. ESENN'de yönetici kod yazmadan talep türü tanımlar: hangi bilgiler sorulacak (form) ve kimler onaylayacak (adımlar).

## Akış

1. Çalışan türü seçer, formu doldurur. Sunucu her alanı türüne göre doğrular; tanımsız alan kaydedilmez. Cevaplar açıklamanın sonuna **"— Form —"** özeti olarak da eklenir (destek ekibi, arama ve yapay zekâ görür; KVKK kalkanından geçer).
2. Türde onay adımı varsa talep **"Onay bekliyor"** (`pending_approval`) olarak açılır: destek ekibine bildirim gitmez, SLA süresi durur.
3. İlk adımın onaylayıcısına bildirim ve e-posta gider. E-postadaki bağlantı kişiyi giriş yaptıktan sonra karar sayfasına götürür; karar oturumdaki kişinin yetkisiyle verilir (e-posta iletilse bile başkası onaylayamaz). Bağlantı 7 gün geçerli, karar verilince geçersiz.
4. Onay → sıradaki adım; son adım da onaylanınca talep kuyruğa girer, destek ekibine "Onaylı yeni talep" bildirimi gider, SLA kaldığı yerden devam eder (onayda geçen süre sayılmaz).
5. Red → gerekçe zorunlu; talep kapanır, çalışan nedenini görür. Her karar talep geçmişine sistem notu olarak düşer.

**Onaylayıcı kim?**

| Adım | Kim onaylar |
|---|---|
| `department_manager` | Talep sahibinin departmanındaki Yönetici (yoksa Admin). Departmanda yönetici yoksa firmadaki bir Yönetici, o da yoksa Admin — talep askıda kalmaz. |
| `user` | Seçilen kişi |
| `role` | O roldeki herkes (ilk karar veren adımı kapatır) |

Talep sahibi kendi talebini onaylayamaz. Admin her bekleyen adımda karar verebilir (izinli kişi yokken iş durmasın).

## Hazır türler (her firmaya gelir, yönetici değiştirebilir)

| Tür | Form | Onay |
|---|---|---|
| Arıza / sorun bildir | — | Yok |
| Yeni donanım | Cihaz, neden, tarih | Departman yöneticisi |
| Yazılım lisansı | Yazılım, kişi sayısı, süre, gerekçe | Departman yöneticisi → Admin |
| Erişim yetkisi | Sistem, seviye, kimin için, bitiş | Departman yöneticisi |

## Uçlar (frontend için)

| Uç | Ne yapar |
|---|---|
| `GET /api/request-types` | Aktif türler (`?all=true` yöneticiye pasifleri de verir). Her tür: `fields`, `approvalSteps`, `needsApproval` |
| `POST /api/request-types` · `PUT /{id}` · `DELETE /{id}` | Yönetici/Admin: tanımla, düzenle, pasifleştir |
| `POST /api/tickets` | Ek alanlar: `requestTypeId`, `fields: { anahtar: "değer" }` (hepsi metin; checkbox `"true"`, user `"<id>"`, date `"yyyy-MM-dd"`). Hatalarda `400 {message, errors[]}` |
| `GET /api/approvals/mine` | Bekleyen onaylarım (`?status=decided`: karar verdiklerim) — yan menüde rozet sayısı |
| `GET /api/tickets/{id}/approvals` | Talebin onay zaman çizelgesi; her adımda `canDecide` |
| `POST /api/tickets/{id}/approvals/{aid}/decide` | `{approve, note}` — redde not zorunlu |
| `GET` / `POST /api/approvals/by-token` | E-posta bağlantısının açtığı sayfa: `?token=` ile özet, `{token, approve, note}` ile karar |

Alan türleri: `text`, `textarea`, `number`, `date`, `select` (`options`), `checkbox`, `user`. Bir formda en fazla 20 alan, en fazla 5 onay adımı.

**Frontend için not:** Yeni durum `pending_approval` için etiket "Onay bekliyor". Bu durumdaki talepte destek ekibine durum değiştirme düğmeleri yerine onay zaman çizelgesi gösterilmeli (API sadece "Kapat"a izin verir). Karar sayfası adresi: `/approvals/decide?token=...`.
