using Microsoft.AspNetCore.DataProtection;
using System.Text;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using Platform.Api;
using Platform.Application;
using Platform.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

// Gizli anahtar: geliştirmede varsayılan kullanılabilir; canlı ortamda (Production) mutlaka .env'den gelmeli
var jwtKey = builder.Configuration["Jwt:Key"];
if (string.IsNullOrWhiteSpace(jwtKey))
{
    if (!builder.Environment.IsDevelopment())
        throw new InvalidOperationException("Jwt:Key tanımlı değil. .env dosyasında JWT_KEY (en az 32 karakter) belirleyin.");
    jwtKey = "gelistirme-icin-en-az-32-karakterlik-gizli-anahtar-123";
}
if (jwtKey.Length < 32) throw new InvalidOperationException("Jwt:Key en az 32 karakter olmalı.");
if (!builder.Environment.IsDevelopment() && jwtKey.StartsWith("gelistirme"))
    throw new InvalidOperationException("Canlı ortamda geliştirme anahtarı kullanılamaz. .env dosyasında JWT_KEY belirleyin.");

// Canlı ortamda varsayılan şifre/anahtarlarla açılmayı reddet (repo herkese açık; varsayılanlar herkesçe bilinir)
if (!builder.Environment.IsDevelopment())
{
    var problems = SecurityRules.ProductionProblems(builder.Configuration);
    if (problems.Count > 0)
        throw new InvalidOperationException("Güvenli olmayan ayar(lar):\n- " + string.Join("\n- ", problems));
}

// Log: Logging__Json=true ise satır satır JSON (log toplama araçları için), değilse okunabilir metin
if (builder.Configuration.GetValue<bool>("Logging:Json")) { builder.Logging.ClearProviders(); builder.Logging.AddJsonConsole(); }

// Proxy/Docker arkasında gerçek istemci IP'si (hız sınırı ve denetim kaydı için)
builder.Services.Configure<ForwardedHeadersOptions>(o =>
{
    o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    o.KnownNetworks.Clear(); o.KnownProxies.Clear();   // kendi ağımızdaki ters proxy'ye güveniyoruz
});

// İstek gövdesi en fazla 5 MB; dosya yükleme uçları kendi sınırını ayrıca belirtir ([RequestSizeLimit])
builder.WebHost.ConfigureKestrel(k => k.Limits.MaxRequestBodySize = 5 * 1024 * 1024);

builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ITenantProvider, HttpTenantProvider>();
builder.Services.AddDbContext<AppDbContext>(o =>
    o.UseNpgsql(builder.Configuration.GetConnectionString("Default"))
     .AddInterceptors(new TenantRlsInterceptor()));   // veritabanı düzeyinde firma ayrımı (docs/RLS.md)
builder.Services.AddSingleton(new JwtSettings(jwtKey));
// Denetim zinciri anahtarı veritabanında değil, burada: ayrı anahtar verilmezse JWT anahtarından türetilir
AuditChain.Configure(builder.Configuration["Audit:ChainKey"] is { Length: >= 32 } ck ? ck : jwtKey);
builder.Services.AddSingleton<IEmailSender, SmtpEmailSender>();
// Her HttpClient iç servislere (RAG, Mailpit) giderken kimlik bilgisini otomatik ekler
builder.Services.AddTransient<InternalAuthHandler>();
builder.Services.AddTransient<OutboundMetricsHandler>();
builder.Services.ConfigureHttpClientDefaults(b => b.AddHttpMessageHandler<InternalAuthHandler>().AddHttpMessageHandler<OutboundMetricsHandler>());
builder.Services.AddHttpClient();
builder.Services.AddScoped<LocalLlm>();
builder.Services.AddScoped<RagClient>();
builder.Services.AddScoped<DocumentReader>();
builder.Services.AddSignalR();
builder.Services.AddHostedService<SlaMonitor>();
builder.Services.AddScoped<MailProcessor>();
builder.Services.AddHostedService<MailpitInbox>();          // Mail:Inbound:MailpitUrl boşsa çalışmaz
builder.Services.AddHostedService<ImapInbox>();             // Mail:Inbound:Imap:Host boşsa çalışmaz (gerçek posta kutusu)
builder.Services.AddHostedService<WeeklyDigestService>();

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(o =>
    {
        o.MapInboundClaims = false; // claim adları "sub", "tenant_id", "role" olarak kalsın
        o.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = false,
            ValidateAudience = false,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey)),
            NameClaimType = "sub",
            RoleClaimType = "role",
            ClockSkew = TimeSpan.FromMinutes(1),
        };
        // Şifre değişti, hesap kapatıldı ya da "tüm cihazlardan çıkış" yapıldıysa eski token'ları reddet
        o.Events = new JwtBearerEvents
        {
            // Tarayıcı WebSocket'te başlık gönderemez; canlı bağlantı token'ı adre
            // s satırında getirir
            OnMessageReceived = ctx =>
            {
                var token = ctx.Request.Query["access_token"];
                if (!string.IsNullOrEmpty(token) && ctx.HttpContext.Request.Path.StartsWithSegments("/hubs"))
                    ctx.Token = token;
                // Çerezli oturum: başlık yoksa httpOnly erişim çerezi kullanılır (SignalR dahil)
                else if (string.IsNullOrEmpty(ctx.Request.Headers.Authorization) &&
                         ctx.Request.Cookies.TryGetValue(SessionCookies.Access, out var c) && !string.IsNullOrEmpty(c))
                    ctx.Token = c;
                return Task.CompletedTask;
            },
            OnTokenValidated = async ctx =>
            {
                var sub = ctx.Principal?.FindFirst("sub")?.Value;
                var stamp = ctx.Principal?.FindFirst("stamp")?.Value;
                if (!Guid.TryParse(sub, out var userId)) { ctx.Fail("Geçersiz token"); return; }
                var db = ctx.HttpContext.RequestServices.GetRequiredService<AppDbContext>();
                var user = await db.Users.IgnoreQueryFilters().AsNoTracking()
                    .Where(u => u.Id == userId).Select(u => new { u.IsActive, u.SecurityStamp, u.MfaEnabled, u.TenantId }).FirstOrDefaultAsync();
                if (user is null || !user.IsActive || user.SecurityStamp != stamp) { ctx.Fail("Oturum geçersiz"); return; }
                // Oturum kapatıldıysa (çıkış, "bu cihazı kapat", çalıntı tespiti) token süresi dolmadan da geçersiz
                if (Guid.TryParse(ctx.Principal?.FindFirst("sid")?.Value, out var sid) &&
                    !await db.UserSessions.AnyAsync(x => x.Id == sid && x.RevokedAt == null && x.ExpiresAt > DateTime.UtcNow))
                { ctx.Fail("Oturum kapatıldı"); return; }
                // Firma MFA'yı zorunlu tuttuysa ve kullanıcı henüz kurmadıysa: sadece kurulum uçlarına izin (MfaSetupGate)
                if (!user.MfaEnabled && await db.TenantSettings.IgnoreQueryFilters().AnyAsync(x => x.TenantId == user.TenantId && x.RequireMfa))
                    ctx.HttpContext.Items[MfaSetupGate.Key] = true;
            },
        };
    });
builder.Services.AddAuthorization();

// MFA gizli anahtarlarını şifreleyen anahtarlar diskte (Docker'da "keys" birimi) kalıcı tutulur;
// konteyner yeniden kurulunca kaybolursa kayıtlı MFA anahtarları okunamaz (Admin sıfırlar)
builder.Services.AddDataProtection()
    .SetApplicationName("ESENN")
    .PersistKeysToFileSystem(new DirectoryInfo(builder.Configuration["DataProtection:KeysPath"] ?? Path.Combine(AppContext.BaseDirectory, "keys")));
builder.Services.AddSingleton<MfaSecretProtector>();
builder.Services.AddSingleton<SsoService>();   // Microsoft ile giriş (OpenID Connect)
builder.Services.AddSingleton<PersonalMicrosoft>();   // okul/kişisel Microsoft hesabıyla giriş (docs/CALISMA-ALANI.md)

// Giriş, şifre sıfırlama gibi uçlara IP başına dakikada 10 istek (kaba kuvvet denemelerine karşı)
// Kullanıcı başına dakikalık genel sınır. Sadece yük testinde (loadtest/) yükseltilir; canlıda 600 kalır.
var perUserLimit = Math.Max(60, builder.Configuration.GetValue("RateLimit:PerUserPerMinute", 600));
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.AddPolicy("auth", http => RateLimitPartition.GetFixedWindowLimiter(
        http.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
    // Genel sınır: giriş yapan kullanıcı (yoksa IP) başına dakikada 600 istek — otomatik veri çekme ve
    // servis dışı bırakma (DoS) denemelerini yavaşlatır, normal kullanımı etkilemez
    o.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(http =>
    {
        if (http.Request.Path.StartsWithSegments("/hubs") || http.Request.Path.StartsWithSegments("/health"))
            return RateLimitPartition.GetNoLimiter("free");
        var who = http.User.FindFirst("sub")?.Value ?? "ip:" + (http.Connection.RemoteIpAddress?.ToString() ?? "unknown");
        return RateLimitPartition.GetFixedWindowLimiter(who,
            _ => new FixedWindowRateLimiterOptions { PermitLimit = perUserLimit, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 });
    });
    o.OnRejected = async (ctx, ct) =>
        await ctx.HttpContext.Response.WriteAsJsonAsync(new { message = "Çok fazla istek. Lütfen bir dakika sonra tekrar deneyin." }, ct);
});

builder.Services.AddCors(o => o.AddPolicy("fe", p => p
    .WithOrigins(new[] { "http://localhost:5173", "http://localhost:3000" }
        .Concat((builder.Configuration["Cors:Origins"] ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        .Distinct().ToArray())
    .AllowAnyHeader().AllowAnyMethod().AllowCredentials()
    .WithExposedHeaders("Content-Disposition")));   // indirilen dosyanın adını tarayıcı okuyabilsin (KVKK dışa aktarma)

builder.Services.AddControllers(o => { o.Filters.Add<InputLimitsFilter>(); o.Filters.Add<LiveBroadcastFilter>(); o.Filters.Add<AuditFilter>(); });
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new OpenApiInfo { Title = "ESENN API", Version = "v1" });
    c.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Name = "Authorization",
    });
    c.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        {
            new OpenApiSecurityScheme { Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" } },
            Array.Empty<string>()
        }
    });
});
builder.Services.AddHealthChecks().AddCheck<DatabaseReadyCheck>("database", tags: new[] { "ready" });
builder.Services.AddHostedService<RetentionService>();   // saklama politikası (denetim kaydı, eski talep içerikleri)
builder.Services.AddHostedService<SlaModelTrainer>();    // SLA tahmin modeli: her gece

var app = builder.Build();

// Bekleyen migration'ları uygula, eski kullanıcı kayıtlarını yükselt, boşsa demo verisini yükle
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    // Database__AutoMigrate=false ise migration'lar ayrı ve kontrollü bir adımda uygulanır (canlı ortam için önerilir)
    if (app.Configuration.GetValue("Database:AutoMigrate", true)) db.Database.Migrate();
    Seeder.UpgradeLegacyUsers(db);
    // Seed__Demo=false ise demo şirketleri yüklenmez (gerçek kurulum)
    if (app.Configuration.GetValue("Seed:Demo", true)) Seeder.Seed(db);
    RequestTypeDefaults.Ensure(db);   // her firmaya hazır talep türleri (yeni kurulumlar ve eskiler)
    AssignmentDefaults.Ensure(db);    // demo firmalarında örnek uzmanlık alanları (akıllı atama için)
    AuditChain.BackfillAsync(db).GetAwaiter().GetResult();   // zincirden önceki denetim kayıtları zincire bağlanır (bir kez)
    db.Database.ExecuteSqlRaw(TenantRlsInterceptor.PolicySql);  // RLS politikaları: sonradan eklenen tablolar da korunur
}

app.UseForwardedHeaders();
app.UseRequestMetrics();   // Prometheus: istek sayısı ve süreleri (GET /metrics)
app.UseSafeErrors();
app.UseSecurityHeaders();
// API belgeleri (Swagger) sadece geliştirmede; canlıda saldırgana uç listesi verilmez
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}
app.UseCors("fe");
app.UseCsrfProtection();
app.UseAuthentication();
app.UseRateLimiter();   // kimlikten sonra: genel sınır kullanıcı bazında sayılsın
app.UseMfaSetupGate();
// Her log satırına kullanıcı, firma ve istek numarası eklenir (JSON log'da sorun ararken hangi isteğe ait olduğu bulunur)
app.Use(async (ctx, next) =>
{
    var log = ctx.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("Istek");
    using (log.BeginScope(new Dictionary<string, object?>
    {
        ["TraceId"] = System.Diagnostics.Activity.Current?.Id ?? ctx.TraceIdentifier,
        ["UserId"] = ctx.User.FindFirst("sub")?.Value,
        ["TenantId"] = ctx.User.FindFirst("tenant_id")?.Value,
    }))
        await next();
});
app.UseAuthorization();
app.MapControllers();
app.MapHub<LiveHub>("/hubs/live");
app.MapMetrics();
// /health: uygulama ayakta mı (bağımlılık kontrolü yok) · /health/ready: veritabanı dahil hazır mı
app.MapHealthChecks("/health", new Microsoft.AspNetCore.Diagnostics.HealthChecks.HealthCheckOptions { Predicate = _ => false });
app.MapHealthChecks("/health/ready", new Microsoft.AspNetCore.Diagnostics.HealthChecks.HealthCheckOptions { Predicate = c => c.Tags.Contains("ready") });

app.Run();
