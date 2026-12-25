# Yük testi ve performans raporu

**Soru:** ESENN, 1.500 çalışanlı ve 2 yıllık geçmişi (100.000 talep) olan bir firmada, aynı anda 200 kişi kullanırken hızlı kalıyor mu?

**Kısa cevap:** İlk ölçümde **hayır**: 50 kullanıcıda bile isteklerin %5'i 14 saniyeden uzun sürdü, 200 kullanıcıda istekler zaman aşımına uğradı. Test iki gerçek darboğazı gösterdi. Bunlar düzeltildikten sonra 200 eşzamanlı kullanıcıda isteklerin %95'i **262 ms** altında, hata oranı **%0** ve kapasite **saniyede 158 istek**. Sonradan eklenen satır düzeyi güvenlik yeni bir yavaşlama getirdi; o da düzeltildi ve 10 dakikalık son koşuda p95 **15 ms** ölçüldü ([ayrıntı](#yol-haritası-ölçümü-200-kullanıcı-10-dakika)).

![p95 yanıt süresi: üç ölçüm](yuk-testi/p95-olcumler.png)

## Yöntem

| | |
|---|---|
| Araç | [k6](https://k6.io) (`loadtest/k6/esenn.js`) |
| Veri | Anka Lojistik ~100.200 talep, 1.526 çalışan, 10 destek personeli, son 2 yıla dağılmış; 10 günden eski talepler kapalı, ~680 açık talep (`loadtest/veri-uret.sql`) |
| Senaryo | Mesai saati karışımı. **Çalışan:** %35 kendi talepleri, %20 bilgi bankası araması, %3 yeni talep. **Destek:** %20 açık talep kuyruğu (sayfalı, %30'u aramalı), %13 talep detayı. **Yönetici:** %8 gösterge paneli, %4 SLA raporu |
| Kullanıcı davranışı | Her sanal kullanıcı istekler arasında 0,5–1,5 sn düşünür; 30 sn ısınma + 90 sn sabit yük |
| Ölçüm noktası | nginx üzerinden, uçtan uca (tarayıcının gördüğü süre) |
| Ortam | GitHub Actions `ubuntu-latest` (4 vCPU, 16 GB). API, PostgreSQL, RAG, nginx ve k6 **aynı makinede**; gerçek kurulumda sonuçlar daha iyi olur |
| Başarı eşikleri | Hata < %1 · tüm isteklerin p95'i < 1 sn · talep kuyruğunun p95'i < 1,5 sn |

Giriş uç noktası kaba kuvvete karşı IP başına dakikada 10 istekle sınırlı olduğundan, oturumlar test başında bir kez açılır. Kullanıcı başına dakikalık istek sınırı yalnızca testte kaldırılır (`loadtest/docker-compose.loadtest.yml`).

## Üç ölçüm

### 1. ölçüm — ilk hâl

| Eşzamanlı kullanıcı | İstek/sn | Medyan | p95 | p99 | Hata |
|---:|---:|---:|---:|---:|---:|
| 50 | 12,0 | 300 ms | 13.884 ms | 18.799 ms | %0 |
| 100 | 10,2 | 1.209 ms | 35.822 ms | 46.897 ms | %0 |
| 200 | 9,2 | 6.548 ms | 60.006 ms | 60.032 ms | **%9,3** (zaman aşımı) |

Kullanıcı arttıkça kapasite **düştü**. Bu, sistemin bir yerde tıkandığını gösteriyor. İşlem bazında bakınca iki suçlu çıktı:

1. **Gösterge paneli tüm talepleri belleğe çekiyordu** (`Db.Tickets.ToListAsync()`): her açılışta 100.000 satır okunup sayım bellekte yapılıyordu (p95 60 sn).
2. **"Kendi taleplerim" sınırsızdı ve indeks kullanamıyordu**: takipçi koşulu (`Watchers` dizisi) `VEYA` içinde olduğu için PostgreSQL tüm tabloyu taradı; sonuç da sayfasız döndü.

İlk veri setinin kendisi de gerçekçi değildi (100.000 talep 18 kişiye dağılmıştı, eski talepler açık kalmıştı); bu da 2. ölçümde düzeltildi.

### 2. ölçüm — sorgular düzeltildi

- Gösterge paneli: sayımlar veritabanında (`GROUP BY`, `AVG`) yapılıyor, tablo belleğe çekilmiyor.
- Kendi talepleri: takip edilenler ayrı sorguyla ve yeni **GIN dizi indeksiyle** bulunuyor; isteğe bağlı sayfalama, sayfasız çağrıda en yeni 500 talep (toplam `X-Total-Count` başlığında).
- Veri gerçekçi hâle getirildi (1.500 çalışan, kapalı geçmiş).

| Eşzamanlı kullanıcı | İstek/sn | Medyan | p95 | p99 | Hata |
|---:|---:|---:|---:|---:|---:|
| 50 | 40,4 | 26 ms | 134 ms | 260 ms | %0 |
| 100 | 72,0 | 122 ms | 488 ms | 918 ms | %0 |
| 200 | 75,8 | 655 ms | 8.512 ms | 10.677 ms | %0 |

100 kullanıcıya kadar hedefin altında. 200'de kapasite tavana (76 istek/sn) dayandı. Kalan darboğaz: neredeyse her talep ekranı firmadaki **1.526 kişinin adını her istekte baştan okuyordu** (ad gösterimi için) ve SLA raporu her açılışta yeniden hesaplanıyordu.

### 3. ölçüm — kısa ömürlü önbellek

- Kişi adları firma başına **10 sn** önbellekte; kişi bilgisi değiştiren her istekte hemen yenilenir.
- Raporlar **60 sn** önbellekte; aynı anda gelen istekler raporu tek bir kez üretir.

| Eşzamanlı kullanıcı | İstek/sn | Medyan | p95 | p99 | Hata |
|---:|---:|---:|---:|---:|---:|
| 50 | 41,8 | 5 ms | **58 ms** | 83 ms | %0 |
| 100 | 82,7 | 8 ms | **70 ms** | 136 ms | %0 |
| 200 | **158,2** | 31 ms | **262 ms** | 730 ms | %0 |

Kapasite artık kullanıcı sayısıyla doğru orantılı artıyor (50 → 200 kullanıcı: 42 → 158 istek/sn).

![Kapasite](yuk-testi/kapasite.png)

İşlem bazında, 200 eşzamanlı kullanıcı:

| İşlem | Medyan | p95 | p99 |
|---|---:|---:|---:|
| Çalışan: kendi talepleri | 31 ms | 77 ms | 110 ms |
| Çalışan: bilgi bankası araması | 19 ms | 51 ms | 74 ms |
| Çalışan: yeni talep açma | 75 ms | 181 ms | 247 ms |
| Destek: açık talep kuyruğu | 51 ms | 119 ms | 158 ms |
| Destek: talep detayı | 15 ms | 41 ms | 62 ms |
| Yönetici: gösterge paneli | 342 ms | 948 ms | 1.217 ms |
| Yönetici: SLA raporu | 34 ms | 98 ms | 159 ms |

## Performans indekslerinin etkisi

Aynı veri, aynı yük (100 kullanıcı). Tek fark: talep tablosundaki 4 indeks (`TenantId+CreatedAt`, `TenantId+Status`, `AssigneeId`, `ReporterId`) var mı, yok mu.

| İşlem | İndekssiz p95 | İndeksli p95 | Hızlanma |
|---|---:|---:|---:|
| Kendi talepleri | 824 ms | 20 ms | 41,5× |
| Açık talep kuyruğu | 1.257 ms | 31 ms | 40,1× |
| Gösterge paneli | 1.691 ms | 162 ms | 10,5× |
| Yeni talep açma | 543 ms | 97 ms | 5,6× |
| Talep detayı | 54 ms | 12 ms | 4,3× |
| Bilgi bankası araması | 61 ms | 15 ms | 4,0× |
| SLA raporu | 135 ms | 67 ms | 2,0× |
| **Tümü** | **1.112 ms** | **70 ms** | **15,9×** |

![İndeks etkisi](yuk-testi/indeks-etkisi.png)

## Çıkarımlar

- Sorunları **ölçmeden bulamazdık**: demo verisinde (birkaç yüz talep) her şey hızlıydı. Darboğazlar ancak gerçekçi veri hacminde ortaya çıktı.
- En büyük kazanç **veriyi belleğe çekmemekten** geldi (hesabı veritabanına yaptırmak, sayfalamak). İndeksler ikinci sırada, ama tek başına yaklaşık 16 kat fark yaratıyor.
- 3. ölçümde en yavaş ekran gösterge paneliydi (p95 ~950 ms); sonradan 10 sn önbelleğe alındı.
- **Güvenlik değişikliğinden sonra da yük testi gerekir:** satır düzeyi güvenlik doğru çalışıyordu ama bir indeksi sessizce devre dışı bırakmıştı.

## Yol haritası ölçümü: 200 kullanıcı, 10 dakika

Yukarıdaki üç ölçüm 90 saniyelikti ve giriş, mesaj, asistan içermiyordu. Senaryoya eklendi:

| İşlem | Oran | Not |
|---|---|---|
| Talebe mesaj | %1,5 | Destek ekibinin iç notu |
| Giriş | Dakikada 4 | Giriş IP başına dakikada 10 ile sınırlı; tek makineden daha fazlası ölçülemez |
| Asistan sorusu | `ASISTAN` ile (varsayılan kapalı) | Ollama gerekir. Süresi ayrı raporlanır, p95 hedefine girmez |

Hedef: asistan hariç p95 < 500 ms, hata < %1.

**Sonuç (25 Aralık 2026): hedef tuttu.** 100.205 talep, 200 eşzamanlı kullanıcı, 10 dakika, 123.396 istek: p95 **15 ms**, hata **%0**. Hedefe üçüncü koşuda ulaşıldı; ilk iki koşu iki gerçek sorunu gösterdi:

| Koşu | İstek | Medyan | p95 | p99 | Hata | Hedef |
|---|---:|---:|---:|---:|---:|---|
| 1. Değişiklik öncesi | 94.989 | 156 ms | 989 ms | 1.723 ms | %0 | Tutmadı; koşudan sonraki veritabanı adımı da hata verdi |
| 2. Bağlantı havuzu sınırı, gösterge paneli önbelleği, 20 çalışan hesabı | 85.112 | 240 ms | 1.378 ms | 1.919 ms | %0 | Tutmadı |
| 3. Takipçi indeksi, kuyruk sayıları önbelleği | 123.396 | 5 ms | **15 ms** | 24 ms | %0 | **Tuttu** |

Bulunan sorunlar:

1. **Satır düzeyi güvenlik bir indeksi devre dışı bırakmıştı.** Firma ayrımı veritabanına taşınınca (docs/RLS.md) PostgreSQL, "takip ettiklerim" sorgusunda dizi indeksini kullanamaz oldu: dizi karşılaştırma işleci (`@>`) "leakproof" sayılmadığı için güvenlik koşulundan önce çalıştırılmıyor. Her "taleplerim" isteği 100.000 satırı tarıyordu. Çözüm, güvenliği gevşetmeden, yalnızca takipçisi olan talepleri tutan kısmi indeks oldu. Aynı veride sorgu 24 ms'den 0,03 ms'ye indi.
2. **API veritabanı bağlantılarının tamamını alabiliyordu.** PostgreSQL 100 bağlantı kabul eder, API'nin havuz sınırı da 100'dü. Bağlantılar dolunca yedekleme ve yapay zekâ servisi bağlanamaz. 1. koşudaki hatanın olası nedeni budur (aynı hata yerelde bağlantılar doldurularak üretildi). Havuz 70 ile sınırlandı.

3. koşuda işlem bazında:

| İşlem | Medyan | p95 | p99 |
|---|---:|---:|---:|
| Çalışan: kendi talepleri | 6 ms | 10 ms | 15 ms |
| Çalışan: bilgi bankası araması | 4 ms | 7 ms | 11 ms |
| Çalışan: yeni talep açma | 19 ms | 31 ms | 39 ms |
| Destek: açık talep kuyruğu | 5 ms | 18 ms | 24 ms |
| Destek: talep detayı | 3 ms | 5 ms | 9 ms |
| Destek: talebe mesaj | 6 ms | 12 ms | 18 ms |
| Yönetici: gösterge paneli | 2 ms | 5 ms | 27 ms |
| Yönetici: SLA raporu | 5 ms | 9 ms | 16 ms |
| Giriş | 74 ms | 86 ms | 97 ms |

Sınırlar: GitHub her koşuya farklı işlemcili bir makine verebilir ve model kaydedilmedi; koşular arasındaki farkın bir kısmı makineden gelebilir. Koşular arasında test senaryosu da değişti (çalışan hesabı 3'ten 20'ye çıktı). Asistan bu koşularda kapalıydı (GitHub makinesinde Ollama yok).

Asistanlı kısa koşu, geliştirme bilgisayarında (22 Aralık 2026, yalnızca demo verisi, yaklaşık 270 talep):

| Koşu | İstek | p95 (asistan hariç) | Hata | Giriş p95 | Mesaj p95 | Asistan p95 |
|---|---:|---:|---:|---:|---:|---:|
| 20 kullanıcı, 60 sn, `ASISTAN=0.02` | 1.541 | 40 ms | %0 | 122 ms | 38 ms | 2,8 sn |

Çalıştırmak için: Actions → **yük testi** → süre `10m`, kullanıcı seviyeleri `200`. Yerelde: `SURE=10m SEVIYELER="200" ASISTAN=0.01 bash loadtest/calistir.sh`.

## Tekrar çalıştırma

- **GitHub:** Actions → **yük testi** → Run workflow (talep sayısı, süre ve kullanıcı seviyeleri seçilebilir). Rapor işin özet sayfasında, grafikler ve sorgu planları `yuk-testi-raporu` çıktısında. Ayda bir kendiliğinden de çalışır.
- **Yerelde:** `bash loadtest/calistir.sh` (Docker gerekir; veritabanına 100.000 deneme talebi ekler, sonra `docker compose down -v`).
- Grafana panosu (`docs/IZLEME.md`) açıkken çalıştırılırsa yük canlı izlenebilir.
