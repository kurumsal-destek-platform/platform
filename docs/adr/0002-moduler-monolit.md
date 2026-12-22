# ADR-0002: Modüler monolit API + ayrı yapay zekâ servisi

**Durum:** Kabul · **Tarih:** 2026-12-23

## Bağlam
Ürün talep yönetimi, proje yönetimi, bilgi bankası, onay, rapor ve yapay zekâ özelliklerini kapsıyor. Hedef müşteri orta ölçekli firmalar; kurulum tek sunucuda, firmanın kendi BT ekibince yapılmalı. Ekip küçük.

## Karar
- İş kuralları tek bir .NET 8 API'de (tek dağıtım birimi), içeride sorumluluklara göre ayrılmış bileşenler (bkz. [MIMARI.md](../MIMARI.md)).
- Yapay zekâ işleri (belge işleme, OCR, gömme, arama, dil modeli) ayrı bir Python servisinde, çünkü bu ekosistem Python'da olgun.
- İki servis HTTP + iç anahtarla konuşur; RAG servisi dışarıya kapalıdır.

## Değerlendirilen alternatifler
| Seçenek | Neden seçilmedi |
|---|---|
| Mikroservisler (talep, proje, bildirim… ayrı) | Tek sunuculu kurulumda dağıtık işlem, ağ hatası ve izleme yükü getirir; ekip küçük |
| Her şey .NET'te (yapay zekâ dahil) | Belge işleme, OCR ve gömme kütüphaneleri Python'da çok daha olgun |
| Her şey Python'da | Kurumsal kimlik, EF Core, SignalR ve tür güvenliği .NET'te daha güçlü; backend ekibinin uzmanlığı |

## Sonuçlar
- Tek `docker compose up` ile kurulum; işlem tutarlılığı tek veritabanı işleminde.
- Yapay zekâ servisi çökerse ürünün geri kalanı çalışmaya devam eder (yapay zekâ özellikleri "kullanılamıyor" der, talep açmak engellenmez).
- Bedel: API büyüdükçe bileşen sınırlarını disiplinle korumak gerekir.
