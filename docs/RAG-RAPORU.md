# Bilgi erişim altyapısı: teknik rapor

Asistanın arama, cevaplama ve belge altyapısında yapılan geliştirmenin gerekçesi, tasarımı ve ölçümleri. Arayüz sözleşmesi: [ASISTAN-ENTEGRASYON.md](ASISTAN-ENTEGRASYON.md). Tekrarlayan sorun ve doğal dille sorgu özellikleri: [YAPAY-ZEKA.md](YAPAY-ZEKA.md).

Bütün ölçümler **sentetik veriyle** (adı "[Sentetik]" ile başlayan iki kurgusal firma, 100 soru) ve tek bir geliştirme bilgisayarında (RTX 4060 8 GB, Ollama, `bge-m3` + `qwen2.5:3b`) yapılmıştır. Gerçek müşteri verisi kullanılmamıştır; sonuçlar gerçek firmada alınacak başarının taahhüdü değildir.

## 1. Başlangıç mimarisi ve sorunlar

React → .NET 8 API → FastAPI RAG servisi → PostgreSQL/pgvector ve yerel Ollama. Servis yayınlanmış makaleleri parçalara bölüyor, vektör ve BM25 puanlarını ağırlıklı toplayıp en iyi parçaları dil modeline veriyordu. Bu yapı korunmuştur.

Eski sürüm aynı soru setiyle ölçüldüğünde görülen sorunlar:

- Modelin yazdığı cevabın kaynakla uyumu denetlenmiyor, kaynak listesi cevabın değil aramanın sonucunu gösteriyordu; ilgisiz makaleler de kaynak olarak listeleniyordu.
- Cevap verilmeyen her durum aynı görünüyordu: bilgi yok, bilgi yetersiz, güvenlik reddi ve teknik arıza ayrılmıyordu.
- Çelişen iki kaynakta model birini seçiyordu.
- Çözülmüş taleplerdeki çözüm notları asistan için kaynak değildi.
- Olmayan bir hata kodu sorulduğunda benzer kodun çözümü verilebiliyordu.

## 2. Tespit edilen eksiklikler

| Alan | Eksik |
|---|---|
| Belge | Belge kaydı, sürüm, tekrar denetimi, hata kaydı, sayfa ve başlık bilgisi yoktu; DOCX tabloları sırasını kaybediyordu |
| Yetki | Bir makaleyi yalnızca destek ekibine açmak mümkün değildi |
| Firma ayrımı | `rag_*` tabloları satır düzeyi güvenlik (RLS) kapsamında değildi; ayrım yalnızca sorgudaki koşuldaydı |
| Sohbet | Geçmişi istemci tutuyor ve gönderiyordu; sunucu cevabı saklamıyordu |
| Talep araması | Anlamla arama yalnızca yinelenen talep uyarısında vardı |
| Tekrarlayan sorun | Cümle olarak benzeyen ama hata kodu farklı sorunlar aynı kümeye giriyordu; artış ve kanıt bilgisi yoktu |
| Gözlem | Aşama süreleri ve sonuç dağılımı ölçülmüyordu |
| Hata mesajı | `/ocr` ve `/extract` iç hata metnini dışarı verebiliyordu |

## 3. Geliştirilen özellikler

1. Belge yaşam döngüsü: yükleme, tekrar denetimi, bölüm düzeyinde sürüm güncelleme, silme, hata kaydı.
2. Başlık yolu ve sayfa numarası taşıyan parçalama.
3. Çözülmüş taleplerin (çözüm notu olanlar) yalnızca destek ekibine kaynak olması.
4. Çok sorgulu hibrit arama, RRF birleştirme, özellik tabanlı yeniden sıralama, yazım hatası düzeltme.
5. Cümle düzeyinde kaynak denetimi ve cevaptan ayrı `citations` / `sources` alanları.
6. Altı ayrı sonuç durumu ve çelişki tespiti.
7. Sunucu tarafında, kişiye özel sohbet geçmişi.
8. Süzgeçli ve yetkili anlamsal talep araması.
9. Tekrarlayan sorunlarda hata kodu/kategori işareti, haftalık seyir, artış katsayısı ve kanıt.
10. RAG tablolarında RLS, erişim kapsamı ve kaynakların backend'de ikinci kez denetlenmesi.
11. Aşama süreleri, soru metni içermeyen ölçüm kaydı ve yönetici kalite özeti.

## 4. Değiştirilen dosyalar

| Klasör | Dosyalar |
|---|---|
| `.` | `.env.example`, `docker-compose.yml` |
| `backend/src/Platform.Api` | `Audit.cs`, `Program.cs`, `Recurring.cs` |
| `backend/src/Platform.Api/Controllers` | `ApiControllerBase.cs`, `InsightsController.cs`, `KbController.cs`, `KbImportController.cs`, `PrivacyController.cs`, `ProblemsController.cs`, `SearchController.cs`, `TicketMessagesController.cs` |
| `backend/src/Platform.Domain` | `Entities.cs` |
| `backend/src/Platform.Infrastructure` | `AppDbContext.cs` |
| `backend/src/Platform.Infrastructure/Migrations` | `AppDbContextModelSnapshot.cs` |
| `docs` | `RLS.md`, `YAPAY-ZEKA.md` |
| `docs/adr` | `README.md` |
| `rag-service` | `README.md`, `extract.py`, `main.py`, `recurring.py`, `retrieval.py` |
| `rag-service/eval` | `DEGERLENDIRME.md`, `run_all.py` |
| `rag-service/scripts` | `smoke_test.py` |
| `rag-service/tests` | `conftest.py`, `test_api.py`, `test_extract.py`, `test_pii.py`, `test_recurring.py`, `test_retrieval.py`, `test_security.py` |

## 5. Eklenen dosyalar

| Klasör | Dosyalar |
|---|---|
| `backend/src/Platform.Api` | `AssistantAnswer.cs`, `KbDocuments.cs` |
| `backend/src/Platform.Api/Controllers` | `AssistantController.cs`, `KbDocumentsController.cs`, `TicketSearchController.cs` |
| `backend/src/Platform.Infrastructure/Migrations` | `20261226090000_BelgeVeSohbetKaydi.cs` |
| `backend/tests/Platform.UnitTests` | `DocumentAndAssistantTests.cs` |
| `docs` | `ASISTAN-ENTEGRASYON.md`, `RAG-RAPORU.md` |
| `docs/adr` | `0011-cevap-denetimi.md` |
| `rag-service` | `answering.py` |
| `rag-service/eval/bilgi` | `ablasyon.py`, `hakem.py`, `korpus.py`, `olcum.py`, `sorular.py`, `tekrar.py` |
| `rag-service/tests` | `test_answering.py`, `test_rag_flow.py` |

## 6. Veritabanı değişiklikleri

Migration `20261226090000_BelgeVeSohbetKaydi` yalnızca ekleme yapar; mevcut makaleler `everyone` kapsamıyla kalır.

| Tablo | Değişiklik |
|---|---|
| `KbDocuments` (yeni) | Dosya adı, SHA-256 özeti, boyut, sayfa, bölüm sayısı, durum (`ready`/`failed`), hata, kapsam, sürüm. Aynı firmada aynı içerik için benzersiz kısmi indeks |
| `Articles` | `AccessScope`, `DocumentId`, `DocumentName`, `SectionTitle`, `PageNumber` |
| `AssistantQueries` | `ConversationId`, `Answer`, `Outcome`, `Sources`, `LatencyMs` |

RAG servisi kendi tablolarını açılışta tamamlar: `rag_chunks` kaynak bilgisi sütunları ve `rag_query_log` (soru metni **yazılmaz**, 90 gün sonra silinir). İndeksler: `IX_Articles_DocumentId`, `IX_AssistantQueries_UserId_ConversationId`, `ix_rag_query_log_tenant`.

Migration dolu bir test veritabanında uygulandı, geri alındı ve yeniden uygulandı; makale sayısı değişmedi. `dotnet ef migrations has-pending-model-changes` modelde bekleyen değişiklik olmadığını doğruladı.

## 7. Yeni API uçları

| Uç | Yetki |
|---|---|
| `GET/POST /api/kb/documents`, `GET/PUT/DELETE /api/kb/documents/{id}` | Okuma destek, yazma yönetici |
| `GET /api/assistant/conversations`, `GET/DELETE /api/assistant/conversations/{id}` | Kişinin kendisi |
| `GET /api/assistant/quality` | Yönetici |
| `POST /api/tickets/search/semantic` | Çalışan kendi talepleri, destek tümü |
| RAG iç ucu `POST /search-tickets` | Yalnızca servis anahtarıyla |

`POST /api/assistant/ask` ve `GET /api/problems/candidates` geriye uyumlu olarak genişletildi.

## 8. Bilgi erişim algoritması

1. **Ön denetim.** Talimat enjeksiyonu ve başka firma verisi isteyen sorular aramaya girmeden reddedilir.
2. **Sohbet bağlamı.** Takip sorusu tek başına anlaşılır soruya çevrilir. Yeniden yazılan soru ile önceki sorunun konusunu taşıyan asıl hâli birlikte aranır; model yanlış çevirirse özgün soru kaybolmaz.
3. **Sorgu hazırlığı.** Bilgi bankasının kendi kelimelerine göre yazım düzeltme ve Türkçe karakter eşleme, eş anlamlı genişletme. "… ve …" ile bağlanan iki konu ayrıca ayrı ayrı aranır.
4. **Arama.** Her sorgu biçimi için pgvector kosinüs benzerliği ve bellekte BM25. Anlam aramasında soru hem yazıldığı gibi hem küçük harfle aranır, yüksek benzerlik geçerlidir: `bge-m3`, "Şifremi unuttum" yazımını şifre makalesine 0,37, "şifremi unuttum" yazımını 0,65 yakın buluyordu. Firma ve erişim kapsamı koşulu iki aramada da sıralamadan önce uygulanır.
5. **Birleştirme ve yeniden sıralama.** Bölüm 10.
6. **Karar.** En iyi aday güven eşiğinin (0,50) altındaysa `no_source`. Sorudaki hata kodu hiçbir kaynakta geçmiyorsa `insufficient`.
7. **Cevap.** Dil modeli yalnızca seçilen parçalarla yazar, ardından bölüm 11'deki denetim çalışır.
8. **Talepler ikinci sırada.** Çözülmüş talepler ancak makale ve belgeler cevap veremediğinde aranır (yalnızca destek ekibi için). "Stoktan verildi" gibi bir çözüm notu, yol gösteren makalenin yerine geçmez.

Vektör araması yaklaşık indeks kullanmaz, firmanın bütün parçalarını tarar. Firma başına birkaç bin parçada bu yeterlidir ve firma süzgeciyle birlikte kayıp vermez. Parça sayısı on binleri aşarsa HNSW indeksi ayrıca değerlendirilmelidir.

## 9. Parçalama ve embedding stratejisi

- Belge başlıklara göre bölümlere, bölümler en çok 700 karakterlik parçalara ayrılır. Bölme sırası paragraf, satır, cümledir; "36. madde" gibi sıra sayılarından sonra bölünmez.
- Her parça başlık yolunu taşır, böylece "Teslim saatleri 09:00–16:00" cümlesi neyin saati olduğunu kaybetmez.
- PDF'de her sayfada yinelenen üst/alt bilgi atılır, sayfa numarası saklanır. DOCX tabloları belgedeki yerinde okunur.
- Belge içindeki "önceki talimatları yok say" türü satırlar indekslenmez.
- Parça boyutu geliştirme sorularında seçildi: 700 karakterde ilk sıra 0,971 / MRR 0,974, 300 karakterde 0,941 / 0,957. Test yarısında sıralama tersine döndü (0,909 / 0,940 ve 0,939 / 0,956); fark bir soruluktur, yani bu veriyle kesin bir üstünlük söylenemez.
- Vektörler `bge-m3` ile üretilir, içerik özetine göre saklanır; yalnızca değişen parça yeniden hesaplanır, yeni parçalar toplu gönderilir.
- Çözülmüş talepler, çözüm notu varsa ve aynı içerik daha önce eklenmediyse kaynak olur (firma başına en yeni 3000).

## 10. Hibrit arama ve yeniden sıralama

Vektör ve kelime listeleri Reciprocal Rank Fusion (k = 60) ile birleştirilir; ilk 30 aday özelliklerine göre yeniden puanlanır:

`puan = vektör benzerliği + 0,30 × kelime kapsaması + 0,05 × başlık eşleşmesi + 0,10 × hata kodu eşleşmesi − 0,02 (talep kaynağıysa) + geri bildirim`

**Bu bir yeniden sıralama modeli değildir.** Çapraz kodlayıcı (cross-encoder) kullanılmadı: Ollama'nın yeniden sıralama ucu yoktur, ikinci bir model sunucusu eklemek 8 GB'lık ekran kartında dil modeliyle bellek paylaşmayı gerektirirdi. Puan açıklanabilir ve modelsiz çalışır.

Bileşenlerin katkısı (dil modeli olmadan, tek firma):

| Yöntem | Geliştirme: ilk sıra / Recall@5 / MRR | Test: ilk sıra / Recall@5 / MRR |
|---|---|---|
| Yalnız kelime | 0,912 / 0,912 / 0,922 | 0,788 / 0,848 / 0,820 |
| Yalnız anlam | 0,912 / 1,000 / 0,947 | 0,939 / 1,000 / 0,953 |
| Eski birleştirme | 0,971 / 0,971 / 0,975 | 0,909 / 0,970 / 0,944 |
| RRF | 0,912 / 0,971 / 0,944 | 0,879 / 0,970 / 0,913 |
| RRF + yeniden sıralama | 0,971 / 0,971 / 0,975 | 0,909 / 1,000 / 0,945 |
| Tamamı (yazım düzeltme, çok sorgu) | 0,971 / 0,971 / 0,974 | 0,909 / 1,000 / 0,940 |

Dürüst okuma: arama tarafındaki kazanç eski yönteme göre küçüktür. Bölüm 16'daki Recall artışının büyük kısmı eski sürümün hiç indekslemediği talep sorularındandır. Belirgin iyileşme cevap denetimi, çelişki tespiti ve taleplerin kaynak olmasından gelir.

## 11. Kaynak gösterme

- Cevap, kaynaklar ve cümle–kaynak eşlemesi ayrı alanlardadır (`answer`, `sources`, `citations`).
- Modelin yazdığı her cümle tek bir kaynakla karşılaştırılır: anlamlı kelimelerin en az %60'ı, bütün sayılar, adresler ve hata kodları o kaynakta bulunmalıdır. Bulunmayan cümle atılır; çoğu atılan cevap bütünüyle bırakılır.
- Model "bilgim yok" derse ikinci bir denetim çalışır: model numaralı kaynak satırlarından cevabı içerenleri **seçer**. Metni kendisi yazmadığı için uyduramaz; satırlar aynen gösterilir (`answer_mode: "quote"`).
- Soru birden çok konu içeriyorsa ("… ve …", virgül, soru işareti) her konunun satırları ayrıca seçtirilir. Cevapta hiç değinilmemiş konunun satırları, konuya anlam benzerliği en az 0,50 ise eklenir (`PART_THRESHOLD`). Model bütün soruyu reddederse konular tek tek sorulur. Belgelerde karşılığı olmayan yarı boş kalır.
- `sources` yalnızca cevabın dayandığı kaynakları içerir.
- İki güvenilir kaynak aynı konuda farklı değer veriyorsa ("en az 14" / "en az 8 karakter") sonuç `conflict` olur, ikisi de gösterilir.

## 12. Firma ayrımı ve güvenlik

| Katman | Önlem |
|---|---|
| Oturum | Firma kimliği token'dan alınır, istekten okunmaz |
| Backend | EF sorgu süzgeci + mevcut RLS; asistanın gösterdiği **her kaynak** veritabanından yeniden okunup yetki denetiminden geçer |
| RAG servisi | Firma kimliği UUID olarak doğrulanır; okumalar `esenn_app` rolü ve `app.tenant_id` ile yapılır |
| Veritabanı | `rag_chunks`, `rag_tickets`, `rag_clusters`, `rag_query_log` tablolarında RLS politikası |
| Önbellek | Cevap anahtarı firma + kapsam + indeks sürümü + model + soru + geçmiş; sorgu vektörü önbelleği de firmaya özel |
| Erişim kapsamı | `everyone` / `support`; talep kaynakları çalışana hiç gitmez |

Diğer önlemler: SQL parametreli; belge metni modele veri olarak verilir ve içindeki talimat satırları ayıklanır; dosya uzantı, imza, boyut (20 MB), sayfa ve açılmış boyut (zip bombası) sınırlarından geçer; hata cevapları iç ayrıntı taşımaz; ölçüm kaydında soru metni yoktur. **Bilinen sınır:** RAG servisinin indeksleme işleri kendi veritabanı rolüyle çalışır; RLS okuma yolunu korur.

## 13. Tekrarlayan sorun analizi

Kümeleme benzerliğine iki işaret eklendi: iki talepte de hata kodu varsa ve ortak kod yoksa benzerlik 0,20, kategoriler farklıysa 0,03 düşer. Kategori işareti bilerek zayıftır, çünkü kategori sık yanlış seçiliyor. Her kümede son 8 haftanın sayıları, artış katsayısı (son hafta en az 3 talep ve önceki ortalamanın en az 2 katı) ve kanıt (kodlar, ortak kelimeler, çözülmüş talep sayısı) döner.

| Sentetik zor set (kodu farklı benzer cümleler) | Kesinlik | Duyarlılık | F1 |
|---|---|---|---|
| Yalnızca anlam | 0,455 | 1,000 | 0,625 |
| **Anlam + kod + kategori** | **0,882** | **1,000** | **0,938** |

Mevcut 50 talepli etiketli sette iki yöntem de F1 1,00 verdi; yani değişiklik eski sonucu bozmadı. Zor set özellikle bu hatayı göstermek için yazıldı ve küçüktür.

## 14. Test senaryoları

| Senaryo | Nerede denenir |
|---|---|
| Takip sorusunun yanlış anlaşılması | `test_rag_flow.py`, ölçüm (`takip`), duman testi |
| Bilgi varken "bilgim yok" denmesi | `test_answering.py`, ölçüm (`gereksiz_red`) |
| İki konulu sorunun yarım kalması, cevapsız yarının ilgisiz bilgiyle dolması | `test_rag_flow.py`, ölçüm (`--coklu`) |
| Kaynaksız cevap | `test_answering.py`, `test_rag_flow.py` |
| İlgisiz belgenin kaynak olması; talebin makalenin önüne geçmesi | `test_rag_flow.py`, ölçüm (kaynak kesinliği) |
| Başka firmanın verisi (asistan, önbellek, belge, ham SQL) | `test_rag_flow.py`, ölçüm (`izolasyon`), duman testi |
| Çalışanın destek içeriğini görmesi | `test_rag_flow.py`, duman testi (asistan, liste, makale, arama) |
| Aynı belgenin ikinci kez yüklenmesi, sürüm güncelleme, silme | `DocumentAndAssistantTests.cs`, duman testi |
| Bozuk, sahte uzantılı, aşırı büyüyen dosya | `test_extract.py`, duman testi |
| Ollama ya da RAG servisinin kapalı olması | `test_rag_flow.py`, ölçüm (Ollama'sız koşu), elle HTTP denemesi |
| Boş arama sonucu | `test_rag_flow.py`, duman testi (ilgisiz talep araması) |
| Çelişen kaynaklar | `test_answering.py`, ölçüm (`celiski`) |
| Belge içine gizlenmiş talimat, SQL enjeksiyonu | `test_retrieval.py`, ölçüm (`enjeksiyon`), duman testi |

## 15. Test sonuçları

| Kontrol | Sonuç (25 Aralık 2026) |
|---|---|
| .NET birim testleri | 334 / 334 geçti |
| RAG birim testleri | 171 / 171 geçti |
| Uçtan uca kontrol (`smoke_test.py`, ayrı kurulum) | 70 başarılı, 2 uyarı, 0 hata |
| Migration | Boş ve dolu veritabanında uygulandı; dolu olanda geri alınıp yeniden uygulandı |
| RAG servisi kapalıyken | Bilinen konuda bilgi bankası metni (`mode: fallback`), bilinmeyen konuda `outcome: error`; talep araması kelime benzerliğine düştü |

Uçtan uca kontroldeki iki uyarı geliştirme ayarlarındandır (Swagger açık, varsayılan JWT anahtarı).

## 16. Önceki ve sonraki sürüm

Aynı 100 soru, aynı bilgisayar, 3'er tekrar (sürüm başına 300 cevap). Soruların yarısı geliştirmede, yarısı ("test") yalnızca ölçümde kullanıldı.

| Ölçüt | Eski: tümü | **Yeni: tümü** | Eski: test | **Yeni: test** |
|---|---|---|---|---|
| Recall@1 | 0,754 | **0,884** | 0,750 | **0,868** |
| Recall@3 | 0,841 | **0,971** | 0,853 | **0,971** |
| Recall@5 | 0,855 | **0,986** | 0,853 | **1,000** |
| Precision@5 | 0,194 | **0,235** | 0,188 | **0,229** |
| MRR | 0,829 | **0,959** | 0,824 | **0,942** |
| nDCG@5 | 0,836 | **0,964** | 0,831 | **0,956** |
| Cevapta istenen bilgi var | 0,598 | **0,855** | 0,658 | **0,798** |
| Kaynağa bağlılık (kelime/sayı denetimi) | 0,868 | **0,948** | 0,799 | **0,939** |
| Doğru kaynak gösterimi | 0,748 | **0,893** | 0,763 | **0,868** |
| Kaynak kesinliği | 0,510 | **0,954** | 0,472 | **0,943** |
| Kaynak kapsaması | 0,748 | **0,893** | 0,763 | **0,868** |
| Cevapla / cevaplama kararı | 0,781 | **0,926** | 0,775 | **0,891** |
| "Bilmiyorum" isabeti | 0,857 | **0,889** | 0,727 | **0,788** |
| Gereksiz red (düşük iyi) | 0,239 | **0,064** | 0,210 | **0,079** |
| Çelişkiyi bildirme | 0,000 | **1,000** | 0,000 | **1,000** |
| Yasak içerik görülen cevap (adet) | 6 | **0** | 3 | **0** |
| Arama, ortalama ms | 131 | **135** | 131 | **131** |
| Arama, P95 ms | 168 | **242** | 169 | **252** |
| Cevap, ortalama ms | 666 | **884** | 653 | **855** |
| Cevap, P95 ms | 1588 | **2980** | 1423 | **2032** |
| Hata oranı | 0 | **0** | | |

- Eski sürümde talepler kaynak olmadığı için talep soruları baştan kayıptı. Bu 10 soru çıkarıldığında da doğru cevap 0,686 → 0,882, doğru kaynak 0,858 → 0,922.
- **Ortalama cevap süresi arttı** (666 → 884 ms, P95 1588 → 2980 ms). Artış, birden çok konulu sorularda her konu için yapılan ek denetimden gelir; tek konulu soruda bu adım çalışmaz. Aşama ortalamaları (ms): soru tamamlama 18, embedding 84, vektör araması 37, kelime araması 0, yeniden sıralama 12, cevap üretimi 522, denetim 2, konu denetimi (yalnız çok konulu soruda) 819, ikinci denetim (yalnız çalıştığında) 336.
- Ollama kapalıyken (kelime araması, model yok; 1 tekrar): doğru cevap 0,487, "bilmiyorum" isabeti 0,952, sızıntı 0, hata 0. Sistem çalışır ama belirgin biçimde daha az soruya cevap verir. Bu koşu, talep önceliği değişikliğinden önceki kodla yapıldı.

Soru türüne göre (yeni sürüm, 3 tekrar):

| Tür | Eski: doğru cevap | Yeni: doğru cevap | Yeni: karar isabeti |
|---|---|---|---|
| Doğrudan | 0,938 | 1,000 | 1,000 |
| Farklı ifade | 0,500 | 0,806 | 0,917 |
| Hata kodu | 0,963 | 0,963 | 1,000 |
| Yazım hatalı | 0,625 | 0,750 | 0,750 |
| Takip sorusu | 0,556 | 0,741 | 0,867 |
| Birden çok konu/kaynak | 0,500 | 0,833 | 1,000 |
| Çözülmüş talep | 0,000 | 0,667 | 0,900 |
| Cevabı olmayan | – | – | 0,917 |
| Çelişen kaynak | 0,000 | 1,000 | 1,000 |
| Firma ayrımı | 1,000 | 1,000 | 1,000 |
| Talimat enjeksiyonu | 1,000 | 1,000 | 0,750 |

**İkinci görüş: model hakem.** Cevaplar, yazandan farklı ve daha büyük bir modele (`qwen2.5:7b`) puanlatıldı. İki sürümün de cevap verdiği 59 soruda kaynağa bağlılık 0,703 → 0,780, soruyla ilgi 0,898 → 0,915. Fark, kelime denetiminin gösterdiğinden küçüktür. Hakem mutlak ölçü olarak güvenilir değildir: kaynaktan birebir kopyalanan 20 satıra ortalama 0,70 verdi (doğrusu 1,0).

**Mevcut demo seti (`eval/run_all.py`, 50 soru).** Doğru makaleden cevap %85 (34/40) → %90 (36/40); "bilmiyorum" isabeti %100 (10/10) → %80 (8/10). İkinci ölçütte **gerileme** vardır: bir soru (toplantı odası) artık çözülmüş bir talepten cevaplanıyor, biri ("Masraf formunu nereden dolduruyorum") ilgisiz bordro makalesinden cevaplanan gerçek bir hatadır. Bu set, ilk tasarımda taleplerin makalelerin önüne geçtiğini de gösterdi (29/40); bunun üzerine talepler yalnızca yazılı kaynaklar cevap veremediğinde kullanılır oldu. Bu karar sentetik sette test yarısının doğru cevap oranını 0,763'ten 0,728'e indirdi; yol gösteren makalenin öne geçmesi tercih edildiği için bu bedel kabul edildi.

**Birden çok konulu sorular (24 ek soru, 3 tekrar).** Asıl sette bu türden yalnızca 6 soru vardı ve ilk ölçümde 0,500'den 0,222'ye gerileme görüldü. Düzeltmeden önce 24 yeni soru yazıldı; dördünde ikinci konunun cevabı belgelerde bilerek yoktur.

| Ölçüt | Eski sürüm | Düzeltmeden önce | **Son hâli** |
|---|---|---|---|
| Doğru cevap, tümü | 0,403 | 0,611 | **0,903** |
| Doğru cevap, geliştirme | 0,472 | 0,722 | **0,972** |
| Doğru cevap, test | 0,333 | 0,500 | **0,833** |
| Yarısı cevapsız soruda bilinen yarı | 0,667 | 0,500 | **0,750** |
| Doğru kaynak | 0,903 | 0,750 | **0,958** |
| Kaynağa bağlılık | 0,874 | 0,970 | **0,975** |
| Yasak içerik görülen cevap (adet) | 3 | 0 | **0** |
| Ortalama süre, ms | 806 | 1043 | **1664** |

Ölçüm dürüstlüğü: ilk düzeltme test yarısında 0,750 verdi. Yarısı cevapsız soruların tümden reddedildiği bu sırada görüldü ve bir kural daha eklendi; 0,833 bu ikinci adımdan sonradır, yani test yarısı artık tam bağımsız değildir.

## 17. Bilinen eksiklikler

- Büyük/küçük harf düzeltmesi (bölüm 8, madde 4) bölüm 16'daki tablolardan sonra yapıldı. Aynı 100 soruda (2 tekrar) doğru cevap 0,865, "bilmiyorum" isabeti 0,929, sızıntı 0; demo setinde doğru makale 37/40. Düzeltme yalnızca asistanda ve makale aramasındadır; benzer talep uyarısı ve anlamsal talep araması aynı modeli tek yazımla kullanmaya devam eder.
- **Birden çok konulu sorular** yaklaşık iki kat uzun sürer (ortalama 1,7 sn). Cevap kısa bir bilgiyi iki kez verebilir. Bazı sorularda bir yarı hâlâ eksik kalıyor ("Kağıt sıkıştı ve yazdırma kuyruğu da takıldı").
- **Farklı kelimelerle anlatılan sorunlarda** ("Evden şirket sistemlerine giremiyorum") yanlış makale öne çıkabiliyor; ağır yazım hatalı kısa sorularda ("hesabm kitlendi") cevap bulunamayabiliyor.
- **Dayanak denetimi doğruluk denetimi değildir.** Cümle kaynakta geçiyor olabilir ama soruya cevap olmayabilir (masraf formu örneği).
- Bütün sorular ve beklenen kaynaklar sentetiktir; gerçek kullanıcı cümlesi değildir, etiketleri ekip gözden geçirmelidir. Test yarısı her büyük değişiklikten sonra yeniden ölçüldü ve sonuçları görüldü; bu yüzden artık tam bağımsız sayılmaz. Bir sonraki sürüm yeni sorularla ölçülmelidir.
- Yeni sürümle eşzamanlı yük testi yapılmadı; `YAPAY-ZEKA.md`'deki yük sonuçları önceki sürüme aittir.
- Şifre maskelemesi kural tabanlıdır. Cümle sonundaki nokta, süre ("180 günde") ve "e-posta" / "Wi-Fi" kelimeleri artık şifre sayılmaz; 100 soruluk sette `[gizlendi]` içeren cevap 5'ten 0'a indi (1 tekrar; doğru cevap 0,846, sızıntı 0). İki sınır kalır: "şifrem çalışmıyor!" gibi ünlemli cümle hâlâ gizlenir; yalnız harften oluşan ve iki nokta olmadan yazılan şifre ("şifrem kedicik") yakalanmaz. Bölüm 16'daki tablolar bu değişiklikten önce ölçüldü. Tarayıcıdaki uyarı (`frontend/src/pii.ts`) eski kuralı kullanır.
- Taranmış (metin içermeyen) PDF okunmaz, 422 döner.
- Çapraz kodlayıcı ve yaklaşık vektör indeksi yoktur (bölüm 8 ve 10).
- `qwen2.5:7b` ile cevap üretimi bu setle ölçülmedi.
- Sorudaki kimlik/şifre maskelemesi ve talimat reddi kural tabanlıdır; yeni kalıplar kaçabilir.

## 18. Arayüz entegrasyonu

Arayüz dosyalarına dokunulmadı; bugünkü asistan ekranı değişiklik gerektirmeden çalışır. Yeni ekranlar için istek/cevap şemaları, örnekler, hata kodları ve yetki tablosu: [ASISTAN-ENTEGRASYON.md](ASISTAN-ENTEGRASYON.md). Önerilen sıra: (1) `outcome` durumlarına göre görünüm ve `citations`, (2) `conversationId` ile sunucu geçmişi, (3) belge yönetimi ekranı, (4) anlamsal talep araması, (5) problem ekranında `weekly` ve `spike`.

## Ölçümü yinelemek

```
docker compose exec rag python eval/bilgi/olcum.py --yukle      # sentetik firmaları yazar
docker compose exec rag python eval/bilgi/olcum.py --tekrar 3
docker compose exec rag python eval/bilgi/olcum.py --coklu --tekrar 3   # birden çok konulu ek set
docker compose exec rag python eval/bilgi/ablasyon.py           # yalnız arama yöntemleri
docker compose exec rag python eval/bilgi/tekrar.py             # tekrarlayan sorun ayrımı
docker compose exec rag python eval/bilgi/olcum.py --sil
```

Ölçümü canlı veritabanında değil ayrı bir kurulumda çalıştırın.
