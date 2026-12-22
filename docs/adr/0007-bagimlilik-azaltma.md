# ADR-0007: Küçük protokolleri paket kullanmadan yazmak

**Durum:** Kabul · **Tarih:** 2026-12-23

## Bağlam
Excel dışa aktarma, IMAP, MIME çözümleme, OpenID Connect ayrıntıları ve Prometheus ölçüm biçimi için hazır NuGet paketleri var. Her yeni paket bir tedarik zinciri riski (ele geçirilmiş paket, lisans, bakım bırakılması) ve güvenlik güncellemesi yükü getirir. Kurumsal müşteriler bağımlılık listesini inceler.

## Karar
İhtiyacımızın küçük ve iyi tanımlı bir alt kümesi olan protokolleri kendimiz yazdık ve testlerle güvenceye aldık:
- **xlsx yazıcı:** metin hücreleri satır içi metin; formül enjeksiyonu (`=HYPERLINK…`) mümkün değil.
- **IMAP istemcisi + MIME çözücü:** Türkçe karakter kümeleri (iso-8859-9, windows-1254), ekler, SPF/DKIM/DMARC sonucu.
- **Prometheus metin biçimi** ve **kısa önbellek.**

Kriptografi, JWT doğrulama, OIDC belge keşfi gibi güvenliğin kalbindeki işlerde ise çerçevenin kendi (Microsoft) kütüphaneleri kullanıldı: kendi kriptografimizi yazmayız.

## Sonuçlar
- Bağımlılık ağacı küçük; yalnızca ihtiyaç duyduğumuz davranış var ve tamamı test ediliyor (sahte IMAP sunucusuyla dahil).
- Bedel: protokolün nadir köşe durumlarını biz ele almalıyız. Yazılan kod mutasyon testi kapsamında.
