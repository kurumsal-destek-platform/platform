# ADR-0003: Yapay zekâ modellerini firmanın kendi sunucusunda çalıştırmak

**Durum:** Kabul · **Tarih:** 2026-12-23

## Bağlam
Talepler kişisel veri (ad, TC kimlik no, kart ve hesap bilgisi, şifre…) ve ticari sır içerir. KVKK, kişisel verinin yurt dışına aktarımını sıkı şartlara bağlar. Bulut dil modeli API'leri veriyi yurt dışındaki sunuculara gönderir. Kurumsal müşterinin ilk sorusu "verimiz nereye gidiyor?" olur.

## Karar
- Dil modeli ve gömme modeli Ollama ile **firmanın kendi sunucusunda** çalışır (Türkçe destekli küçük modeller).
- Bunun üstüne kişisel veri maskeleme (KVKK kalkanı): modele gitmeden önce TC kimlik numarası, kart numarası, IBAN ve şifre gibi alanlar maskelenir.

## Değerlendirilen alternatifler
| Seçenek | Neden seçilmedi |
|---|---|
| Bulut LLM API'si | Yurt dışına veri aktarımı; firmanın onayı ve sözleşme gerekir; internet kesilince çalışmaz |
| Yapay zekâ yok | Ürünün ayırt edici özelliği kaybolur |

## Sonuçlar
- Veri firmadan çıkmaz; internet bağlantısı olmadan çalışır; kullanım başına ücret yok.
- Bedel: küçük yerel modeller büyük bulut modellerinden daha az yetenekli; yanıt kalitesi RAG (firmanın kendi belgeleriyle destekleme) ile telafi edilir. Sunucuda yeterli bellek gerekir.
- Model yoksa sistem yapay zekâ özelliklerini zarifçe kapatır (smoke testinde "uyarı", hata değil).
