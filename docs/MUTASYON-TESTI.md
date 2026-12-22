# Mutasyon testi: testlerimiz gerçekten hata yakalıyor mu?

Kod kapsamı (coverage) yalnızca "bu satır test sırasında çalıştı mı?" sorusuna cevap verir. Bir satırın çalışması, yanlış çalıştığında bir testin kırılacağı anlamına gelmez. **Mutasyon testi** bunu doğrudan ölçer:

1. Araç koda bilerek küçük bir hata sokar (bir **mutant**). Örnekler: `>` yerine `>=`, `&&` yerine `||`, `+` yerine `-`, bir koşulu hep `true` yapmak, bir satırı silmek.
2. Testler çalıştırılır. En az bir test kırılırsa mutant **yakalandı** (killed), hiçbiri kırılmazsa **kaçtı** (survived).
3. **Mutasyon puanı** = yakalanan / (yakalanan + kaçan).

Kaçan her mutant somut bir soru sorar: "Bu kod yanlış olsaydı fark eder miydik?"

## Kapsam

Araç: **Stryker.NET 4.4** (`.github/workflows/mutasyon-testi.yml`). Güvenlik ve iş kuralı açısından kritik, veritabanı gerektirmeyen 10 dosyada **1.287 mutant** üretildi:

| Dosya | Ne yapar |
|---|---|
| `AuditChain.cs` | Değiştirilemez denetim kaydı (HMAC zinciri) |
| `Hardening.cs` | Güvenlik başlıkları, girdi sınırları, dosya türü, canlı ortam gizli bilgi kontrolü |
| `Mfa.cs` | İki adımlı doğrulama (TOTP) |
| `Sso.cs` | Microsoft ile giriş kuralları |
| `PiiShield.cs` | KVKK kişisel veri maskeleme |
| `RequestForms.cs` | Talep türü formu ve onay adımı doğrulama |
| `NlQuery.cs` | Doğal dille sorgu çözümleyici |
| `SlaRisk.cs` | SLA ihlali tahmin modeli |
| `Metrics.cs`, `ShortCache.cs` | Ölçümler, önbellek |

Metin sabiti mutasyonları (bir hata mesajının kelimelerini boşaltmak) dışarıda bırakıldı: testler davranışı sınar, mesajın yazımını değil.

## Sonuçlar

| Ölçüm | Mutasyon puanı | Testlerin çalıştırdığı kodda |
|---|---:|---:|
| İlk ölçüm (208 test) | %49,1 | %64,1 |
| **Mutasyona göre test eklendikten sonra (278 test)** | **%66,7** | **%85,6** |
| Aynı kodda tekrar ölçüm | %66,4 | %85,3 |

"Testlerin çalıştırdığı kodda" sütunu, hiçbir birim testinin çalıştırmadığı 285 mutantı (çoğu veritabanı gerektiren yollar: model eğitiminin veritabanı kısmı, zincirin veritabanına yazılması, ölçümlerin veritabanı sayımı) dışarıda bırakır. Bu yollar uçtan uca smoke testiyle gerçek veritabanında sınanıyor.

Dosya bazında, ilk ölçüm → son ölçüm:

| Dosya | İlk | Son |
|---|---:|---:|
| SlaRisk.cs | %37 | **%81** |
| Mfa.cs | %76 | %76 |
| PiiShield.cs | %67 | %70 |
| Hardening.cs | %56 | **%69** |
| Sso.cs | %68 | %68 |
| NlQuery.cs | %62 | %62 |
| RequestForms.cs | %57 | %57 |
| ShortCache.cs | %53 | %53 |
| AuditChain.cs | %32 | **%41** |
| Metrics.cs | %32 | **%40** |

## Mutasyon testinin bulduğu gerçek boşluklar

Kaçan mutantlar tek tek incelendi ve 70 yeni test yazıldı (`MutationGuidedTests.cs`). Bazı örnekler:

| Kaçan mutant | Anlamı | Eklenen test |
|---|---|---|
| `rag.Length < 24` → `<= 24` | Canlı ortam anahtar uzunluğu sınırı test edilmiyordu: 24 karakterlik anahtar reddedilse fark etmezdik | 23 / 24 / 40 karakter sınır testleri |
| Güvenlik başlıkları satırları silindi | `X-Frame-Options`, `Referrer-Policy`, COOP/CORP başlıkları hiç test edilmiyordu: biri silinse fark etmezdik | Ara katmanı gerçek istek hattında çalıştıran testler |
| `IsHttps` koşulu tersine | HSTS başlığının yalnızca HTTPS'te gönderilmesi test edilmiyordu | HTTP / HTTPS testleri |
| `s.Length > lim.Max` → `>=` | Girdi sınırının tam sınırda kabul edildiği test edilmiyordu | 200 / 201 karakter, 20.000 / 20.001 karakter |
| `status >= 300` → `> 300` | Ölçümlerde 300 sınırı | 299 / 300 / 399 / 499 sınırları |
| SLA değerlendirme formülleri | Kesinlik, duyarlılık, Brier skoru, eşik formülleri yanlış olsa testler geçiyordu (sadece "AUC > 0,68" bakılıyordu) | El ile hesaplanmış küçük örnekte tüm ölçütlerin tam değeri |
| Mesai saati sınırı `< 9` → `<= 9` | 09:00'da açılan talebin mesai içi sayılması test edilmiyordu | 08:59 / 09:00 / 17:59 / 18:00 |
| Denetim zinciri rapor ayrıntıları | "Eksik" ile "sıra dışı" ayrımı, silinen aralığın raporu, 50 sorun sınırı test edilmiyordu | Her biri için ayrı test |

### Bonus bulgu: sıraya bağımlı testler

İlk ölçümlerde aynı kodun puanı çalıştırmadan çalıştırmaya değişti (SLA dosyası %80 ile %49 arasında). Sebep testlerin kendisindeydi:

- SLA testleri eğitilmiş modeli statik bir önbellekte paylaşıyordu. Mutasyon aracı tüm mutantları aynı süreçte sırayla açıp kapattığı için model, o an açık olan ilk mutantla eğitilip sonrakilere de veriliyordu.
- Ölçüm testleri sayaçları sabit adlarla kullanıyordu; aynı süreçte ikinci kez çalışınca sayılar tutmuyordu.

İki sorun da düzeltildi (her test kendi modelini eğitir, her test kendi sayaç adını kullanır). Sonuç: iki bağımsız ölçüm arasındaki fark 0,3 puan. Bu tür sıra bağımlılığı normal test çalıştırmasında görünmez ama ileride rastgele kırılan ("flaky") testlere dönüşür.

## Kalan kaçan mutantlar

Kalanların çoğu iki gruba giriyor:

- **Eşdeğer mutantlar:** davranışı değiştirmeyen mutasyonlar. Örneğin `a is not null && b is not null` → `||`; ikinci kontrol zaten `Uri.Compare` içinde yapılıyor.
- **Veritabanı gerektiren yollar** (`NlQuery`, `RequestForms` içindeki sorgu kurma kısımları): smoke testinde sınanıyor.

Sonraki adım: `RequestForms` ve `NlQuery` için tablo tabanlı ek testler.

## Çalıştırma

GitHub → Actions → **mutasyon testi** → Run workflow (~30 dk; her ayın 15'inde kendiliğinden de çalışır). Sonuç işin özet sayfasında, ayrıntılı HTML rapor (her mutantın kodda nerede olduğu ve hangi testin yakaladığı) `mutasyon-raporu` çıktısında.
