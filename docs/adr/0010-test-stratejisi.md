# ADR-0010: Katmanlı test stratejisi

**Durum:** Kabul · **Tarih:** 2026-12-23

## Bağlam
Kurumsal bir ürünün "çalışıyor" iddiası kanıt ister. Tek tür test her şeyi yakalayamaz: birim testi entegrasyonu, smoke testi performansı, ikisi de güvenlik açığını kaçırabilir. Testin kendisinin kalitesi de ölçülmeli.

## Karar
| Katman | Araç | Ne zaman | Ne kanıtlar |
|---|---|---|---|
| Birim testi | xUnit (200+) | Her PR | İş kuralları ve saf mantık doğru |
| Uçtan uca smoke testi | Python, gerçek Docker sistemi (50+ senaryo) | Her PR | Tüm parçalar birlikte, gerçek veritabanıyla çalışıyor |
| Yük testi | k6, 100.000 talep, 200 kullanıcı | Elle / ayda bir | Hedef ölçekte hızlı |
| Güvenlik taraması | OWASP ZAP, oturum açmış aktif tarama | main'e her birleştirme / haftalık | Bilinen saldırı türlerine dayanıklı |
| **Mutasyon testi** | Stryker.NET | Elle / ayda bir | **Testlerin kendisi** hataları yakalıyor |

Mutasyon testi, kod kapsamının ötesine geçer: koda bilerek küçük hatalar sokar (`>` yerine `>=`, `&&` yerine `||`…). Bir satırın testte çalışmış olması yetmez; yanlış çalıştığında bir testin kırılması gerekir.

## Sonuçlar
- Her PR otomatik olarak derleme, birim ve uçtan uca testten geçmeden main'e giremez.
- Ağır testler (yük, mutasyon) zamanlanmış; sonuçları belgelenmiş. Ayrıntı: [MUTASYON-TESTI.md](../MUTASYON-TESTI.md).
- Bedel: CI süresi; ağır testler bu yüzden her PR'da çalışmaz.
