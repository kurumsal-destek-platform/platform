# Yapay zekâ değerlendirme raporu

- Tarih: 2026-12-25 13:51 · Modeller: bge-m3 / qwen2.5:3b
- Üretim: `docker compose exec rag python eval/run_all.py`

| Ölçüt | Sonuç | Hedef |
|---|---|---|
| Asistan: doğru makaleden cevap | **%90 (36/40)** | |
| Asistan: "bilmiyorum" isabeti (kapsam dışı, güvenlik, başka firma) | **%80 (8/10)** | |
| Tekrar eden talep uyarısı: tekrarı yakaladı | **%100 (12/12)** | |
| Tekrar eden talep uyarısı: yeni sorunda sustu | **%100 (8/8)** | |
| Kümeleme: kesinlik / duyarlılık / F1 | **1.00 / 1.00 / 1.00** | |
| Kümeleme: ilgisiz talebi dışarıda bıraktı | **%100 (12/12)** | |
| Kümeleme: silhouette | **0.53** | |
| Doğal dil filtresi: tüm alanlar doğru (60 soru) | **%100 (60/60)** | ≥ %85 |
| Doğal dil filtresi: en yavaş cevap | **0.6 sn** | < 4 sn |
| Küme önerisi: en az bir kaynağı olan | **%100 (12/12)** | %100 |
| Özetlerde uydurma sayı | **0** (8 özet) | 0 |

## Doğal dil filtresi

Bir soru ancak bütün alanları doğruysa doğru sayılır.

| Yöntem | Geliştirme (40) | Test (20) | 60 soru | Zor cümleler (12) |
|---|---|---|---|---|
| Sadece kurallar | %100 (40/40) | %100 (20/20) | %100 (60/60) | %17 (2/12) |
| **Servis (kural + gerekirse kategori tahmini)** | %100 (40/40) | %100 (20/20) | %100 (60/60) | %67 (8/12) |

Medyan süre 0.001 sn; 6 soruda kategori tahmin edildi (firmanın geçmiş talepleri + dil modeli).

Alan bazında (servis, ilgili sorularda):

| Alan | Doğru |
|---|---|
| `created_from` | %100 (32/32) |
| `created_to` | %100 (32/32) |
| `status` | %100 (18/18) |
| `priority` | %100 (6/6) |
| `category` | %83 (19/23) |
| `department` | %100 (12/12) |
| `assignee` | %100 (3/3) |
| `reporter` | %100 (3/3) |
| `sla_breached` | %100 (5/5) |
| `unassigned` | %100 (2/2) |
| `group_by` | %100 (13/13) |
| `metric` | %100 (4/4) |

Hatalılar:

- (zor) fatura modülüne giremeyenlerin talepleri bu ay → category: beklenen ['Yazılım/Lisans'], gelen []
- (zor) ekranı kararan cihazların talepleri → anlaşılamadı
- (zor) tarayıcıdan çıktı alamayanların talepleri → anlaşılamadı
- (zor) oturum açamayanların açık talepleri → category: beklenen ['Erişim/Hesap'], gelen []

## Kümeleme ve tekrar uyarısı

50 etiketli talep, 6 gerçek sorun; bulunan küme 6. Yöntem anlam (bge-m3), eşik 0.64.
Tekrar uyarısı eşiği 0.72. Hatalılar: yok

## Asistan

Dil modeli açık, medyan 0.9 sn. Hatalılar: YANLIŞ KAYNAK: Evden şirket ağına bağlanamıyorum; GEREKSİZ RED: Web siteleri çok geç açılıyor; GEREKSİZ RED: Ağ sürücüsü kayboldu; GEREKSİZ RED: Kargo şirketinden şüpheli bir link geldi; UYDURMA RİSKİ: Toplantı odası nasıl rezerve edilir; UYDURMA RİSKİ: Masraf formunu nereden dolduruyorum

## Demo verisinde bulunan kümeler

| Küme | Talep / kişi | Geçici çözüm önerisi | Kaynak |
|---|---|---|---|
| VPN Bağlantısı Kurulmuyor | 11 / 9 | Anka Connect kaldırılıp güncel sürüm yeniden kuruldu. | 1 |
| Outlook giriş penceresi kapanmıyor | 13 / 7 | - 'Kimlik Bilgileri Yöneticisi' programını açın ve 'MicrosoftOffice' ve 'outlook' ile başlayan kayıtları silin. - Outlook'u yeniden açın ve  | 2 |
| VPN sürekli kopuyor | 11 / 8 | - Anka Connect sürümünüz 5.2'den eskiyse Yazılım Merkezi'nden güncelleyin. - Wi-Fi yerine kablolu bağlantıyı kullanın. - 'Bağlantı koptuğund | 2 |
| Telefonumu kaybettim MFA | 10 / 8 | - Telefonunuza 'Microsoft Authenticator' uygulamasını indirin. - Ekrandaki QR kodu uygulamayla okutun. - Şifre sıfırlama kodu almak için por | 2 |
| Yazıcı listesinde Kat2 yok | 10 / 8 | Kat2-Yazıcı yeniden eklendi. | 1 |
| Yazıcı sürekli kağıt sıkıştırıyor | 9 / 7 | Silindir temizlendi, tepsi ayarı düzeltildi. | 1 |
| Giriş kartım çalışmıyor | 9 / 8 | Kartın yetkisi yenilendi. | 1 |
| Adobe Acrobat Pro: PDF düzenleme | 7 / 6 | Yönetici onayıyla Acrobat Pro lisansı atandı ve kuruldu. | 1 |
| Güncelleme bitmiyor | 7 / 6 | Windows Update sorun gidericisi çalıştırıldı, güncelleme tamamlandı. | 1 |
| E-postalar gelmiyor | 7 / 5 | Silinmiş öğeler boşaltıldı ve eski mailler arşivlendi. | 1 |
| Oltalama linkine tıkladım | 7 / 5 | - Oturumları kapatmak için Outlook'u kapatın. - Kimlik bilgilerini yöneticinin 'Kimlik Bilgileri Yöneticisi' penceresini açın ve 'MicrosoftO | 2 |
| Hesabım Kilitlendi | 6 / 4 | - Telefonunuzda eski şifreyle e-posta kuran uygulamaların şifresini güncelleyin. (Kaynak 2) - Outlook uygulamasının şifresini güncelleyin ve | 3 |

## Özet örnekleri

- (model) Kasım 2026'da Muhasebe departmanından 12 talep geldi. En çok talep Donanım (8) ve E-posta (4) kategorilerinde. SLA aşıldı.
- (template) Durum: Açık: 37 talep. Kategoriye göre en çok: Ağ/VPN (15 talep), Yazılım/Lisans (13 talep), Diğer (9 talep).
- (model) Son 30 gün: 84 talep geldi. Ortalama çözüm süresi 6,4 saat. Kategoriye göre en çok: Ağ/VPN (31 talep, 3,2 saat), Donanım (28 talep, 11,7 saat), E-posta (25 talep, 4,5 saat).
- (model) Bu yıl 1240 talep geldi. Ortalama memnuniyet puanı 4,31. En çok talep Satış (410 talep, 4,6) ve Depo (395 talep, 3,9) departmanlarından.
- (template) Atanan: Ali Demir, Durum: Çözülen: 23 talep.
- (model) Kategori: Ağ/VPN, Geçen hafta 9 talep geldi. Departmana göre en çok talep Satış (5) ve Lojistik (4) departmanlarından.
- (model) Öncelik: Kritik/Yüksek atanan 3 talep oldu.
- (model) Depo departmanından 56 talep geldi. En yoğun aylar: 2026-11 (22), 2026-12 (20), 2026-10 (14) talepleri oldu.

## Ölçümün sınırları

- Sorular, etiketli talepler ve tekrar taslakları yapay zekâ yardımıyla yazılmış sentetik örneklerdir; gerçek kullanıcı cümlesi değildir. Etiketleri ekip gözden geçirmelidir.
- Kümeleme eşiği bu 50 talep üzerinde seçildi; başka firmada yeniden bakılmalıdır (`python eval/calibrate.py`).
- "Zor" cümleler kategori tahmininin eşikleri seçilirken kullanıldı; bağımsız test sayılmaz.
- Test bölümünün **ilk** koşusunda sonuç 19/20 idi. Hatalı soru görülüp durum kuralı düzeltildiği için sonraki 20/20 bağımsız ölçüm değildir.
- "Tüm filtreyi model yazarsa" satırı tek ve kısa bir yönergeyle ölçüldü; yönerge geliştirilirse yükselebilir.
- Test bölümündeki 20 soruya bakılarak kural değiştirilmemelidir; değiştirilirse yeni test sorusu yazılmalıdır.
