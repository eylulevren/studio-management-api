// API başlarken depolamayı, servisleri, tarayıcı erişimini ve HTTP yollarını ayarlar.
using Microsoft.OpenApi;
using Microsoft.AspNetCore.Mvc;
using StudioManagement.Controllers;
using StudioManagement.Repositories;
using StudioManagement.Services;
using Npgsql;

var builder = WebApplication.CreateBuilder(args);

// Production, Render ve container her zaman sınırlı sınıf demosudur.
var publicDemo = !builder.Environment.IsDevelopment()
    || builder.Configuration.GetValue<bool>("Demo:Public")
    || Environment.GetEnvironmentVariable("RENDER") == "true"
    || Environment.GetEnvironmentVariable("DOTNET_RUNNING_IN_CONTAINER") == "true";
var provider = builder.Configuration["Storage:Provider"] ?? "Memory";
if (provider is not ("Memory" or "Postgres"))
    throw new InvalidOperationException("Storage:Provider yalnızca Memory veya Postgres olabilir.");
if (publicDemo && provider != "Memory")
    throw new InvalidOperationException("Public demo yalnızca sentetik Memory verisiyle çalışır. Storage__Provider=Memory kullanın.");

var port = Environment.GetEnvironmentVariable("PORT");
if (port is not null)
{
    if (!int.TryParse(port, out var portNumber) || portNumber < 1024 || portNumber > 65535)
        throw new InvalidOperationException("PORT 1024-65535 arasında bir sayı olmalıdır.");
    builder.WebHost.UseUrls($"http://0.0.0.0:{portNumber}");
}

builder.Services.AddControllers(options =>
    {
        options.Filters.Add<ApiExceptionFilter>();
        // Veritabanına ulaşılamazsa her uç nokta 503 dönebilir; Swagger'da da görünür.
        options.Filters.Add(new ProducesResponseTypeAttribute(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable));
        options.Filters.Add<SingleWriteFilter>(); // [Armanio] yazma istekleri sırayla işlenir
    })
    .ConfigureApiBehaviorOptions(options =>
    {
        options.InvalidModelStateResponseFactory = context =>
            new BadRequestObjectResult(new ValidationProblemDetails(context.ModelState)
            {
                Status = 400,
                Title = "Giriş geçersiz. Alanları ve JSON biçimini kontrol edin."
            });
    });
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    // [Armanio] Giriş şifresi açıksa Swagger'da "Authorize" düğmesi çıkar; anahtar her isteğe eklenir.
    if (string.IsNullOrEmpty(builder.Configuration["Auth:Password"])) return;
    options.AddSecurityDefinition("bearer", new OpenApiSecurityScheme
    {
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        Description = "POST /api/auth/login yanıtındaki token değerini yapıştırın."
    });
    options.AddSecurityRequirement(document => new OpenApiSecurityRequirement
    {
        [new OpenApiSecuritySchemeReference("bearer", document)] = []
    });
});

builder.Services.AddSingleton<StudioClock>();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<AuthService>(); // [Armanio]
// Memory geçicidir ve uygulama yeniden başlayınca sıfırlanır; Postgres veriyi kalıcı saklar.
if (provider == "Memory")
{
    builder.Services.AddSingleton<IStudioRepository>(services =>
        new MockStudioRepository(services.GetRequiredService<StudioClock>(), publicDemo));
}
else
{
    // Bağlantı JSON dosyasından veya komut satırından alınmaz.
    var secretConfiguration = new ConfigurationBuilder();
    if (builder.Environment.IsDevelopment()) secretConfiguration.AddUserSecrets<Program>(optional: true);
    secretConfiguration.AddEnvironmentVariables();
    var connectionString = secretConfiguration.Build().GetConnectionString("StudioDatabase");
    if (string.IsNullOrWhiteSpace(connectionString))
        throw new InvalidOperationException("Postgres seçildi: ConnectionStrings__StudioDatabase ortam değişkenini veya ConnectionStrings:StudioDatabase user-secret değerini ayarlayın.");
    try
    {
        var settings = new NpgsqlConnectionStringBuilder(connectionString)
        {
            IncludeErrorDetail = false,
            LogParameters = false
        };
        // [Armanio] Uzak sunucuya yeni bağlantı açmak saniyeler sürebilir; açık bağlantılar canlı tutulur.
        if (!settings.ContainsKey("Keepalive")) settings.KeepAlive = 60;
        if (!settings.ContainsKey("Minimum Pool Size")) settings.MinPoolSize = 4;
        builder.Services.AddSingleton(_ => NpgsqlDataSource.Create(settings.ConnectionString));
        builder.Services.AddSingleton<IStudioRepository, PostgresStudioRepository>();
    }
    catch (ArgumentException)
    {
        throw new InvalidOperationException("PostgreSQL bağlantı biçimi geçersiz. Backend bağlantı ayarını kontrol edin.");
    }
}
builder.Services.AddScoped<DashboardService>();
builder.Services.AddScoped<SessionService>();
builder.Services.AddScoped<RoomService>();
builder.Services.AddScoped<LessonTypeService>();
builder.Services.AddScoped<TrainerService>();
builder.Services.AddScoped<MemberService>();
builder.Services.AddScoped<MemberLessonService>();
builder.Services.AddScoped<MembershipFeeService>();
builder.Services.AddScoped<ReportService>(); // [Armanio]
builder.Services.AddScoped<InsightService>(); // [Armanio]
builder.Services.AddScoped<WaitlistService>(); // [Armanio]

var origins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
builder.Services.AddCors(options => options.AddPolicy("React", policy =>
    policy.WithOrigins(origins).WithMethods("GET", "POST", "PUT", "DELETE").WithHeaders("Content-Type", "Authorization")));

var app = builder.Build();
if (provider == "Postgres")
{
    try
    {
        // Eksik şema veya ulaşılamayan DB, ilk öğrenci isteğini beklemeden anlaşılır hata verir.
        var repository = (PostgresStudioRepository)app.Services.GetRequiredService<IStudioRepository>();
        await repository.CheckConnectionAsync();
    }
    catch (Exception error) when (error is NpgsqlException or ArgumentException or TimeoutException)
    {
        // [Armanio] Neden, hata koduna göre açıklanır; bağlantı dizesi veya parola yazdırılmaz.
        var reason = error switch
        {
            PostgresException { SqlState: "28P01" or "28000" } => "Kullanıcı adı veya parola reddedildi. studio_backend parolasını ve user-secrets değerini kontrol edin.",
            PostgresException { SqlState: "3F000" } => "studio şeması yok. database/01_schema.sql ve sonrasını sırayla çalıştırın.",
            PostgresException { SqlState: "42P01" or "42703" } missing => $"Tablo veya sütun eksik ({missing.MessageText}). database/ klasöründeki SQL dosyalarını 01'den 06'ya sırayla çalıştırın.",
            PostgresException { SqlState: "42501" } => "studio_backend rolünün yetkisi eksik. database/03_armanio.sql, 04_attendance.sql, 05_history.sql ve 06_contacts_capacity.sql dosyalarını çalıştırın.",
            PostgresException postgres => $"Sunucu isteği reddetti (kod {postgres.SqlState}). Host, kullanıcı adı ve proje durumunu kontrol edin.",
            { InnerException: System.Net.Sockets.SocketException } => "Sunucuya ulaşılamadı. Host/port bilgisini, interneti ve Supabase projesinin duraklatılmadığını kontrol edin.",
            { InnerException: System.Security.Authentication.AuthenticationException } => "SSL sertifikası doğrulanamadı. Supabase CA sertifikasını indirip bağlantıya Root Certificate=<yol> ekleyin.",
            _ => $"Bağlantı kurulamadı ({(error.InnerException ?? error).GetType().Name}). Bağlantı ayarını kontrol edin."
        };
        throw new InvalidOperationException($"PostgreSQL bağlantısı/şeması doğrulanamadı. {reason} Bellek moduna geçilmedi.");
    }
}
if (publicDemo)
{
    app.Use(async (context, next) =>
    {
        var path = context.Request.Path.Value?.TrimEnd('/');
        var allowedPath = string.Equals(path, "/api/dashboard/getDashboardSummary", StringComparison.OrdinalIgnoreCase)
            || string.Equals(path, "/api/sessions/getTodaySessions", StringComparison.OrdinalIgnoreCase);
        var allowedMethod = HttpMethods.IsGet(context.Request.Method)
            || (HttpMethods.IsOptions(context.Request.Method)
                && context.Request.Headers.AccessControlRequestMethod == "GET");
        if (!allowedPath || !allowedMethod)
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }
        await next(context);
    });
}
if (app.Environment.IsDevelopment() && !publicDemo)
{
    app.UseSwagger();
    app.UseSwaggerUI();
}
app.UseCors("React");
// [Armanio] Şifre tanımlıysa giriş dışındaki tüm API istekleri geçerli oturum anahtarı ister.
var auth = app.Services.GetRequiredService<AuthService>();
if (auth.Enabled && !publicDemo)
{
    app.Use(async (context, next) =>
    {
        var path = context.Request.Path;
        if (path.StartsWithSegments("/api") && !path.StartsWithSegments("/api/auth"))
        {
            var header = context.Request.Headers.Authorization.ToString();
            if (!header.StartsWith("Bearer ", StringComparison.Ordinal) || !auth.IsValid(header["Bearer ".Length..]))
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                await context.Response.WriteAsJsonAsync(new ProblemDetails { Status = 401, Title = "Giriş yapmanız gerekiyor." });
                return;
            }
        }
        await next(context);
    });
}
app.MapControllers();
app.Run();
