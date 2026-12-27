# Raporlar, Excel ve problem kayıtları

## Raporlar (Yönetici / Admin)

Aynı veri ekranda tablo, `?format=xlsx` ile Excel. Excel paket kullanmadan üretilir (Office Open XML): kalın ve sabit başlık satırı, otomatik filtre, tarih/yüzde biçimleri. Metin hücreleri formül olarak çalışmaz (talep başlığına `=...` yazan biri Excel'i istismar edemez). Rapor görüntüleme ve indirme denetim kaydına yazılır.

| Rapor | İçerik |
|---|---|
| `tickets` | Talep listesi: no, başlık, kategori, öncelik, durum, talep eden, departman, atanan, açılış/çözüm, süre, yanıt ve çözüm SLA'sı (uydu/aşıldı), memnuniyet |
| `sla` | Önceliğe göre: talep, açık, çözülen, ortalama çözüm (saat), yanıt ve çözüm SLA uyumu, memnuniyet + toplam satırı |
| `categories` | Aynı sütunlar, kategoriye göre |
| `departments` | Aynı sütunlar, talebi açanın departmanına göre |
| `agents` | Aynı sütunlar, destek uzmanına göre (+ atanmamış) |
| `volume` | Günlük (90 günden uzun aralıkta haftalık) açılan ve çözülen |

`GET /api/reports` → liste. `GET /api/reports/{rapor}?from=2026-12-01&to=2026-12-31&department=&category=&priority=&assigneeId=&format=xlsx`. Tarihler Türkiye günü, ikisi de dahil, en fazla 2 yıl. Varsayılan son 30 gün.

## Tekrarlayan sorunlar ve problem kayıtları (destek ekibi)

**Ne çözer:** Aynı VPN hatası üç haftada 14 kişiden gelir, her biri ayrı ayrı çözülür, kimse kök nedene bakmaz. ESENN bunu kendisi fark eder ve problem kaydı önerir.

1. `GET /api/problems/candidates?days=30` — son N günde birbirine benzeyen, henüz bir probleme ya da olaya bağlanmamış, **en az 4 talep ve en az 3 farklı kişi** içeren gruplar. Her grup: başlık, kategori, talep ve kişi sayısı, departmanlar, ilk/son tarih, bu hafta / geçen hafta (eğilim), ortalama çözüm süresi, daha önce yazılmış çözüm notları. RAG servisinde `/recurring` varsa anlamsal kümeleme (`mode: semantic`), yoksa kelime benzerliği (`mode: keyword`).
2. `POST /api/problems` `{title, ticketIds, fromRecurring}` → **PRB-1** açılır, talepler bağlanır (her talebe iç not düşer).
3. Geçici çözüm yazılınca (`PUT` `{workaround}`) durum **bilinen hata** olur ve açık bağlı taleplerin sahiplerine duyurulur. `POST /{id}/publish-workaround` bunu bilgi bankasına "Bilinen sorun: …" makalesi olarak koyar; asistan da bu cevabı vermeye başlar.
4. Kalıcı çözüm için `POST /{id}/work-item` `{projectKey, type, assigneeId}` → projeye görev (etkilenen talep ve kişi sayısıyla).
5. `POST /{id}/resolve` `{resolution, resolveLinkedTickets}` → talep sahiplerine haber verilir, istenirse açık talepler "çözüldü" yapılır.

Durumlar: `analysis` (analiz) → `known_error` (bilinen hata) → `resolved` → `closed`. Diğer uçlar: `GET /api/problems?status=`, `GET /{id}` (bağlı talepler), `POST /{id}/tickets` ekle, `DELETE /{id}/tickets/{ticketId}` çıkar.

**RAG için sözleşme (Naciye):** `POST /recurring` `{tenant_id, days, min_size, min_people}` → `{clusters: [{title, ticket_ids: [...]}]}`. Backend istatistikleri kendisi hesaplar; uç yoksa ya da hata verirse kelime benzerliğine düşer. RAG tarafı hazır; ek alanlar ve kök neden önerisi (`/recurring/suggestion`): [YAPAY-ZEKA.md](YAPAY-ZEKA.md).
