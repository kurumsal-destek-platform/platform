# ESENN mimarisi (C4 modeli)

Mimari, [C4 modelinin](https://c4model.com) üç seviyesiyle anlatılır: **bağlam** (sistem ve çevresi), **kapsayıcılar** (çalışan parçalar) ve **bileşenler** (API'nin içi). Önemli tasarım kararlarının gerekçeleri [mimari karar kayıtlarında](adr/README.md).

## 1. Sistem bağlamı

Kim kullanıyor, sistem hangi dış sistemlerle konuşuyor?

```mermaid
flowchart TB
    calisan["👤 <b>Çalışan</b><br/>Talep açar, bilgi bankasında arar,<br/>yapay zekâ asistanına sorar"]
    destek["👤 <b>Destek ekibi</b><br/>Talepleri çözer, projeleri yürütür"]
    yonetici["👤 <b>Yönetici</b><br/>Onaylar, raporlar, SLA ve<br/>firma ayarları"]

    esenn["<b>ESENN</b><br/>Yapay zekâ destekli kurumsal iş yönetimi:<br/>talep yönetimi + proje yönetimi + yerel yapay zekâ"]

    entra["<b>Microsoft Entra ID</b><br/>Kurumsal kimlik (SSO)"]
    posta["<b>Şirket e-posta sunucusu</b><br/>IMAP (gelen) · SMTP (giden)"]

    calisan --> esenn
    destek --> esenn
    yonetici --> esenn
    esenn -- "OpenID Connect" --> entra
    esenn -- "talep e-postaları, bildirimler" --> posta

    classDef sys fill:#2a6fdb,color:#fff,stroke:#1d4fa0
    classDef ext fill:#8a8a8a,color:#fff,stroke:#666
    classDef person fill:#0b3d91,color:#fff,stroke:#082c69
    class esenn sys
    class entra,posta ext
    class calisan,destek,yonetici person
```

Yapay zekâ **dışarıda değil**: dil modeli ve gömme modeli firmanın kendi sunucusunda çalışır. Talep içerikleri hiçbir bulut servisine gönderilmez ([ADR-0003](adr/0003-yerel-yapay-zeka.md)).

## 2. Kapsayıcılar

Sistemi oluşturan çalışan parçalar (Docker Compose servisleri):

```mermaid
flowchart TB
    tarayici["👤 Tarayıcı"]

    subgraph esenn["ESENN (tek sunucu, Docker Compose)"]
        web["<b>Web</b> · nginx + React 19<br/>Arayüz, /api ve /hubs vekil,<br/>güvenlik başlıkları, CSP"]
        api["<b>API</b> · .NET 8<br/>İş kuralları, kimlik doğrulama,<br/>SLA, onay, rapor, denetim kaydı"]
        rag["<b>RAG servisi</b> · Python FastAPI<br/>Belge işleme, anlamsal arama,<br/>KVKK maskeleme, OCR"]
        db[("<b>PostgreSQL 16 + pgvector</b><br/>İş verisi + vektörler<br/>satır düzeyi güvenlik")]
        llm["<b>Ollama</b><br/>Yerel dil modeli + gömme modeli"]
        mailpit["Mailpit (demo e-posta)"]
        yedek["Yedekleme (günlük pg_dump)"]
        izleme["Prometheus + Grafana<br/>(isteğe bağlı)"]
    end

    tarayici -- "HTTP(S), tek açık kapı :5173" --> web
    web -- "/api, /hubs (SignalR)" --> api
    api -- "EF Core · RLS rolü" --> db
    api -- "HTTP + iç anahtar" --> rag
    rag -- "vektör arama" --> db
    rag -- "üretim, gömme" --> llm
    api -- "SMTP / IMAP" --> mailpit
    yedek --> db
    izleme -- "/metrics" --> api

    classDef c fill:#2a6fdb,color:#fff,stroke:#1d4fa0
    classDef d fill:#1b9e77,color:#fff,stroke:#137a5c
    classDef o fill:#e9eef8,color:#222,stroke:#9fb3d8
    class web,api,rag c
    class db d
    class llm,mailpit,yedek,izleme o
```

| Kapsayıcı | Teknoloji | Sorumluluk | Dışarıya açık mı? |
|---|---|---|---|
| Web | nginx, React 19, TypeScript, MUI | Arayüz; API'ye tek kapı | Evet (tek kapı) |
| API | .NET 8, EF Core, SignalR | Tüm iş kuralları ve yetki | Hayır (sadece nginx üzerinden) |
| RAG | Python, FastAPI | Yapay zekâ işlemleri | Hayır (iç anahtar ister) |
| Veritabanı | PostgreSQL 16 + pgvector | Kalıcı veri, vektör arama | Hayır |
| Ollama | Yerel modeller | Metin üretimi, gömme | Hayır |

Tüm kapılar yalnızca `127.0.0.1`'e bağlıdır; dışarıya açılan tek kapı web'dir ([GUVENLIK.md](GUVENLIK.md)).

## 3. API bileşenleri

API tek bir dağıtım birimi (modüler monolit, [ADR-0002](adr/0002-moduler-monolit.md)); içi sorumluluklara göre ayrılır:

```mermaid
flowchart LR
    subgraph giris["Giriş katmanı"]
        mw["Ara katmanlar<br/>güvenlik başlıkları · hız sınırı ·<br/>güvenli hata · ölçüm · CSRF"]
        auth["Kimlik<br/>çerez oturumu · MFA · Microsoft SSO"]
        ctl["Controller'lar<br/>talep · proje · bilgi bankası · onay ·<br/>rapor · problem · gizlilik · güvenlik"]
        filtre["Filtreler<br/>girdi sınırları · denetim kaydı"]
    end

    subgraph is["İş kuralları"]
        intake["Talep alımı<br/>otomatik kurallar · büyük olay tespiti"]
        sla["SLA motoru<br/>mesai takvimi · bekleme · ihlal"]
        onay["Onay akışı<br/>çok adımlı · e-posta bağlantısı"]
        risk["SLA ihlali tahmini<br/>lojistik regresyon"]
        nl["Doğal dille sorgu<br/>beyaz liste filtre"]
        rapor["Raporlar · Excel"]
        tekrar["Tekrarlayan sorun → problem"]
    end

    subgraph alt["Altyapı"]
        ef["AppDbContext<br/>firma filtresi + RLS kesicisi"]
        zincir["Denetim zinciri<br/>HMAC-SHA256"]
        posta["E-posta<br/>IMAP · MIME · SPF/DKIM/DMARC"]
        ragc["RAG istemcisi"]
        arka["Arka plan görevleri<br/>SLA takibi · saklama · özet · model eğitimi"]
    end

    mw --> auth --> ctl
    ctl --> filtre
    ctl --> intake & sla & onay & risk & nl & rapor & tekrar
    intake --> ef
    sla --> ef
    onay --> ef
    risk --> ef
    rapor --> ef
    filtre --> zincir --> ef
    nl --> ragc
    tekrar --> ragc
    posta --> intake
    arka --> sla & risk & ef
```

## 4. Bir isteğin yolculuğu: "çalışan talep açar"

```mermaid
sequenceDiagram
    autonumber
    actor C as Çalışan
    participant W as Web (nginx)
    participant A as API
    participant D as PostgreSQL

    C->>W: POST /api/tickets (çerez + CSRF başlığı)
    W->>A: vekil (güvenlik başlıkları)
    A->>A: oturum + CSRF + hız sınırı + girdi sınırları
    A->>D: bağlantı: SET ROLE esenn_app, app.tenant_id = firma
    A->>A: KVKK maskeleme, talep türü formu, SLA süreleri
    A->>D: otomatik kurallar, benzer talepler (büyük olay?)
    A->>A: SLA ihlali olasılığı (model)
    A->>D: INSERT talep (RLS WITH CHECK: firma doğru mu?)
    A->>D: denetim kaydı (önceki özetle zincirlenir)
    A-->>W: 200 + talep (slaRisk dahil)
    A-)C: SignalR: destek ekibine canlı bildirim
```

## 5. Kalite özellikleri ve kanıtları

| Özellik | Nasıl sağlanıyor | Kanıt |
|---|---|---|
| Güvenlik | Çerez oturumu, MFA, SSO, RLS, CSP, hız sınırı, girdi sınırları | [OWASP ZAP taraması](GUVENLIK-TARAMASI.md): yüksek/orta risk 0 |
| Gizlilik (KVKK) | Yerel yapay zekâ, kişisel veri maskeleme, saklama süresi, anonimleştirme | [SAGLAMLASTIRMA.md](SAGLAMLASTIRMA.md) |
| Denetlenebilirlik | Değiştirilemez denetim kaydı | [DENETIM-ZINCIRI.md](DENETIM-ZINCIRI.md) |
| Firma ayrımı | Uygulama filtresi + veritabanı RLS | [RLS.md](RLS.md) |
| Performans | İndeksler, veritabanında özet, sayfalama, kısa önbellek | [Yük testi](YUK-TESTI.md): 200 kullanıcı, p95 262 ms |
| Gözlemlenebilirlik | Prometheus ölçümleri, Grafana, uyarılar, iz kimliği | [IZLEME.md](IZLEME.md) |
| Test kalitesi | Birim, smoke, yük, güvenlik, mutasyon testleri | [MUTASYON-TESTI.md](MUTASYON-TESTI.md) |
