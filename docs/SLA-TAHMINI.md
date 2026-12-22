# SLA ihlali tahmini

Bir talep açıldığı anda, çözüm süresini (SLA) aşma olasılığını tahmin eder. Destek ekibi kuyruğu sadece önceliğe göre değil, **gerçekten gecikecek olanlara göre** sıralayabilir ve her riskli talep için nedenini görür ("hafta sonu açıldı, kuyruk yoğun, öncelik kritik").

## Model ve seçim gerekçesi

**Lojistik regresyon**, paketsiz C# (`backend/src/Platform.Api/SlaRisk.cs`), Adam ile tam yığın gradyan inişi, L2 düzenlileştirme, sınıf ağırlıklandırma.

| Neden lojistik regresyon? | |
|---|---|
| Açıklanabilir | Her özelliğin etkisi bir sayı (odds oranı). "Neden riskli?" sorusu cevaplanabilir; kara kutu değil |
| Az veriyle kararlı | Birkaç yüz kapanmış talep yeter. Ağaç ve sinir ağı modelleri bu boyutta ezberler |
| Hafif | Eğitim 12.000 talepte ~2 sn, tahmin mikro saniyeler; GPU ve ayrı servis gerekmez |
| Kalibre olasılık | Çıktı gerçekten bir olasılık (%78), sadece sıralama değil |

Ek bir paket kullanılmadı. Kod ~300 satır ve tamamı test edildi.

## Özellikler: yalnızca açılış anında bilinenler

| Özellik | Açıklama |
|---|---|
| Öncelik | Düşük / Orta / Yüksek / Kritik |
| Kategori | En sık 10 kategori (gerisi "diğer") |
| Departman | Talebi açanın departmanı, en sık 8 |
| Mesai dışı | Türkiye saatiyle 09:00–18:00 dışında açıldı |
| Hafta sonu | Cumartesi veya pazar |
| Açıklama uzunluğu | log(1 + karakter): karmaşık sorunlar uzun anlatılır |
| Kuyruk yoğunluğu | log(1 + o an açık talep sayısı) |

Atanan kişi, ilk yanıt süresi, çözüm notu gibi **sonradan** oluşan bilgiler bilerek kullanılmaz. Bunlar modele "geleceği" sızdırır: testte yüksek puan verir ama açılış anında yapılan gerçek tahminde işe yaramaz (veri sızıntısı, *data leakage*). Kuyruk yoğunluğu da eğitimde her talep için **kendi açılış anına göre** hesaplanır (o ana kadar açılan − çözülen).

**Etiket:** çözüm anı (çözülmediyse şu an) > çözüm süresi sonu (`ResolutionDueAt`).

## Değerlendirme yöntemi

- **Zamana göre ayrım:** en eski %80 ile eğitim, en yeni %20 ile test. Rastgele ayrım geleceği bilerek geçmişi tahmin etmek olurdu; gerçekte model hep gelecekteki talepleri tahmin eder.
- **Eşik:** eğitim verisinde F1'i en yüksek yapan olasılık. Amaç ihlalleri kaçırmamak: duyarlılık, kesinliğe tercih edilir.
- **Ölçütler:** AUC (eşikten bağımsız sıralama başarısı), kesinlik, duyarlılık, F1, Brier skoru (olasılık kalibrasyonu), doğruluk ve "hep çoğunluk sınıfı" taban çizgisi.

## Sonuçlar: benzetim verisiyle doğrulama

Gerçek firma verisi birikmeden modelin doğru çalıştığını göstermek için **benzetim** kullanıldı (`SlaRiskSim`). Benzetimde ihlal olasılığını belirleyen etkenler bilinçli olarak tanımlandı; model bunları bilmez ve sadece veriden öğrenir. Soru şu: model, gizli kuralları geri bulabiliyor mu?

Benzetimin varsayımları (logit etkisi):

- **Öncelik:** Düşük −1,5 · Orta −1,0 · Yüksek −0,35 · Kritik +0,35. Hedef süreler kısaldıkça ihlal artar.
- **Kategori:** ERP +0,7 · Donanım +0,55 · Ağ/VPN +0,25 · E-posta −0,45 · Erişim −0,2.
- **Zaman:** mesai dışı +0,6, hafta sonu +0,8.
- **Kuyruk:** +0,9 × log(kuyruk). Kuyruk aylık dalga ve rastgele ani olaylarla değişir.
- **Açıklama uzunluğu** +0,2 · **departman** etkileri küçük.
- **Saat:** taleplerin %82'si mesai saatinde açılır.

**12.000 talep, 9.600 eğitim / 2.400 test** (`SlaRiskTests`, tohum 7):

| Ölçüt | Değer | Yorum |
|---|---:|---|
| **AUC** | **0,717** | Rastgele: 0,5 |
| AUC üst sınırı | 0,717 | Benzetimin *gerçek* olasılıklarıyla hesaplanan en iyi değer |
| Duyarlılık (recall) | 0,789 | İhlal edecek her 10 talepten ~8'i önceden işaretleniyor |
| Kesinlik (precision) | 0,475 | İşaretlenen her 2 talepten ~1'i gerçekten ihlal ediyor |
| F1 | 0,593 | |
| Brier skoru | 0,213 | |
| İhlal oranı (test) | %36,8 | |

**En önemli sonuç:** modelin AUC'si (0,717), verideki gürültü düşünüldüğünde **ulaşılabilecek en yüksek değere** (0,717) eşit. Yani model veriden öğrenilebilecek her şeyi öğrenmiş. Daha karmaşık bir model (ör. gradyan artırmalı ağaç) bu veride daha iyi olamaz. Kalan belirsizlik verinin doğasında: aynı özelliklere sahip iki talepten biri aşar, diğeri aşmaz.

**Doğruluk neden taban çizgisinin altında?** Doğruluk %60,2, "hiç ihlal olmaz" demek ise %63,2 verir. Bu bilinçli bir tercih: model ihlalleri yakalamak için eşiği düşük tutuyor (duyarlılık %79). "Hiç ihlal olmaz" diyen model hiçbir ihlali yakalamaz, yani destek ekibine sıfır fayda sağlar. Dengesiz sınıflarda doğruluk yanıltıcı bir ölçüttür; bu yüzden AUC ve duyarlılık esas alındı.

**Model gizli kuralları buldu.** Standartlaştırılmış ağırlıklar ve odds oranları (1 standart sapma artış başına):

| Etken | Ağırlık | Odds oranı | Benzetimdeki gerçek yön |
|---|---:|---:|---|
| Destek kuyruğu yoğun | +0,39 | 1,47 | ↑ |
| Hafta sonu açıldı | +0,36 | 1,43 | ↑ |
| Öncelik: Kritik | +0,32 | 1,38 | ↑ |
| Öncelik: Düşük | −0,29 | 0,75 | ↓ |
| Kategori: E-posta | −0,20 | 0,82 | ↓ |
| Öncelik: Yüksek | +0,19 | 1,21 | ↑ |
| Mesai dışında açıldı | +0,19 | 1,21 | ↑ |
| Kategori: ERP | +0,18 | 1,19 | ↑ |
| Kategori: Donanım | +0,15 | 1,16 | ↑ |
| Uzun açıklama | +0,13 | 1,13 | ↑ |

Tüm etkenlerin yönü benzetimdeki gerçek kurallarla aynı. Bu da birim testiyle güvence altında (`Learned_directions_match_the_known_causes`).

## Kullanım

| Uç | Kim | Ne |
|---|---|---|
| `GET /api/sla-risk/model` | Destek, yönetici | Model durumu, test ölçütleri, özelliklerin etkisi; model yoksa kaç talep daha gerektiği |
| `POST /api/sla-risk/train` | Yönetici | Elle eğitim. `?kaynak=simulasyon`: benzetim verisiyle (sadece geliştirme ortamında; kayıt "simulasyon" olarak işaretlenir) |
| `GET /api/sla-risk/open` | Destek, yönetici | Açık talepler, riske göre; her biri için en etkili 3 neden |
| `GET /api/tickets/...` | Herkes | Her talepte `slaRisk` (0–1) |

- Yeni talep açılınca risk puanı hesaplanır (model yoksa boş kalır; hata talep açmayı asla engellemez).
- Model her gece her firma için yeniden eğitilir: en az **300** kapanmış talep ve her sınıftan en az **30** örnek gerekir. Eğitimden sonra açık talepler yeniden puanlanır. Son 5 model saklanır.
- Her firmanın modeli **kendi verisinden** öğrenir; bir firmanın verisi başka firmanın modeline girmez.

## Sınırlar ve sonraki adımlar

- Benzetim doğrulaması modelin *çalıştığını* gösterir; gerçek başarı firmanın kendi verisinde ölçülür. Bu ölçüm, model ekranında her eğitimde zamana göre ayrılmış test dönemi üzerinden otomatik raporlanır.
- Talep metni (başlık ve açıklama içeriği) henüz özellik değil. RAG servisindeki gömme vektörleri eklenebilir.
- Kalibrasyon için Platt ölçekleme ya da izotonik regresyon, tahmin olasılıklarını daha da güvenilir kılabilir.
