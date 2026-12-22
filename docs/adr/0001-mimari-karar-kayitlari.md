# ADR-0001: Mimari kararları ADR ile kaydetmek

**Durum:** Kabul · **Tarih:** 2026-12-23

## Bağlam
Üç kişilik ekip; backend, frontend ve yapay zekâ ayrı ellerde. "Neden böyle yaptık?" sorusunun cevabı kodda yazmaz ve zamanla kaybolur. Projeyi devralan biri (ya da müşterinin güvenlik ekibi) kararların gerekçesini görmek ister.

## Karar
Geri dönmesi pahalı, birden fazla seçeneği olan ya da güvenliği etkileyen her karar `docs/adr/` altında numaralı bir belgeyle kaydedilir.

## Sonuçlar
- Kararlar gerekçeleriyle izlenebilir; tartışma tekrar tekrar açılmaz.
- Belge kısa tutulur (bir sayfa): yazma maliyeti düşük kalır.
- Bedel: karar verirken yazmayı unutmamak gerekir; PR şablonunda hatırlatılır.
