# Mimari karar kayıtları (ADR)

Her önemli tasarım kararı kısa bir belgeyle kayda geçer: **bağlam** (neden karar vermek gerekti), **karar**, değerlendirilen **alternatifler** ve **sonuçlar** (kazandıklarımız ve bilerek kabul ettiğimiz bedeller). Biçim Michael Nygard'ın ADR şablonudur. Kararlar değiştirilmez; yeni bir karar eskisinin yerine geçerse eskisi "yerini aldı" olarak işaretlenir.

| No | Karar | Durum |
|---|---|---|
| [0001](0001-mimari-karar-kayitlari.md) | Mimari kararları ADR ile kaydetmek | Kabul |
| [0002](0002-moduler-monolit.md) | Modüler monolit API + ayrı yapay zekâ servisi | Kabul |
| [0003](0003-yerel-yapay-zeka.md) | Yapay zekâ modellerini firmanın kendi sunucusunda çalıştırmak | Kabul |
| [0004](0004-veritabani-duzeyinde-firma-ayrimi.md) | Firma ayrımını veritabanı düzeyinde de uygulamak (RLS) | Kabul |
| [0005](0005-cerez-oturumu.md) | Oturum için httpOnly çerez + CSRF koruması | Kabul |
| [0006](0006-denetim-kaydi-hash-zinciri.md) | Değiştirilemez denetim kaydı: HMAC hash zinciri | Kabul |
| [0007](0007-bagimlilik-azaltma.md) | Küçük protokolleri paket kullanmadan yazmak | Kabul |
| [0008](0008-tek-veritabani-pgvector.md) | İş verisi ve vektörler için tek veritabanı (PostgreSQL + pgvector) | Kabul |
| [0009](0009-sla-tahmini-lojistik-regresyon.md) | SLA tahmini için açıklanabilir model: lojistik regresyon | Kabul |
| [0010](0010-test-stratejisi.md) | Katmanlı test stratejisi | Kabul |
| [0011](0011-cevap-denetimi.md) | Asistan cevabını cümle düzeyinde kaynakla denetlemek | Kabul |
