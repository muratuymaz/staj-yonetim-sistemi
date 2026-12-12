using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Google.Apis.Auth.OAuth2;
using StajYonetimSistemi.Data;
using StajYonetimSistemi.Models;
using StajYonetimSistemi.Services;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

// appsettings.json dosyasındaki veritabanı bağlantı bilgisini okuma
string connectionString = builder.Configuration.GetValue<string>("ConnectionStrings:DefaultConnection", "");

// Bağlantı bilgisinin eksik olup olmadığını kontrol etme
if (string.IsNullOrWhiteSpace(connectionString))
{
    throw new InvalidOperationException("appsettings.json dosyasında DefaultConnection bağlantı bilgisi bulunamadı.");
}

SqliteConnectionStringBuilder sqliteConnection = new SqliteConnectionStringBuilder(connectionString);

// Veritabanı yolunu Mac ve Windows'ta kullanılacak tam dosya yoluna çevirme
string relativeDatabasePath = sqliteConnection.DataSource;
string projectPath = builder.Environment.ContentRootPath;
string databasePath = Path.GetFullPath(relativeDatabasePath, projectPath);

sqliteConnection.DataSource = databasePath;
string fullConnectionString = sqliteConnection.ToString();

// MVC desteğini ekleme
builder.Services.AddControllersWithViews();

// Şifre işlemlerini kullanıma hazırlama
builder.Services.AddScoped<PasswordService>();
builder.Services.AddScoped<DocumentFileValidator>();
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<StudentDocumentFileService>();
// Belge okuyucularını ortak okuma servisine istek kapsamında sağlar.
builder.Services.AddScoped<PdfDocumentReader>();
builder.Services.AddScoped<WordDocumentReader>();
builder.Services.AddScoped<ImageDocumentReader>();
// Document AI istemcisini uygulama boyunca yeniden kullanmak için tek örnek olarak oluşturma.
builder.Services.AddSingleton(provider =>
{
    IConfiguration configuration = provider.GetRequiredService<IConfiguration>();
    IWebHostEnvironment environment = provider.GetRequiredService<IWebHostEnvironment>();

    string locationId = configuration["GoogleDocumentAi:LocationId"]
        ?? throw new InvalidOperationException("GoogleDocumentAi:LocationId ayarı bulunamadı.");
    string credentialsPath = configuration["GoogleDocumentAi:CredentialsPath"]
        ?? throw new InvalidOperationException("GoogleDocumentAi:CredentialsPath ayarı bulunamadı.");
    string fullCredentialsPath = Path.GetFullPath(credentialsPath, environment.ContentRootPath);

    if (!File.Exists(fullCredentialsPath))
    {
        throw new FileNotFoundException("Google Document AI kimlik dosyası bulunamadı.", fullCredentialsPath);
    }

    // Bölgeye özel uç nokta, istemciyi işlemcinin bulunduğu Document AI konumuna yönlendirir.
    return new Google.Cloud.DocumentAI.V1.DocumentProcessorServiceClientBuilder
    {
        // Kimlik bilgisini dosya yolunu istemciye vermek yerine açıkça yükleyip kullanır.
        GoogleCredential = CredentialFactory
            .FromFile<ServiceAccountCredential>(fullCredentialsPath)
            .ToGoogleCredential(),
        Endpoint = $"{locationId}-documentai.googleapis.com"
    }.Build();
});
builder.Services.AddScoped<DocumentAiReaderService>();
builder.Services.AddScoped<DocumentReaderService>();
builder.Services.AddScoped<Ek16FieldExtractor>();
builder.Services.AddScoped<DocumentFieldComparisonService>();
builder.Services.AddScoped<StudentDatasetImportService>();
builder.Services.AddScoped<Ek17Service>();
// Süresi dolan geçici belgeleri temizleme servisini kullanıma hazırlama
builder.Services.AddHostedService<PendingDocumentCleanupService>();

// Oturum bilgilerini sunucu belleğinde tutma
builder.Services.AddDistributedMemoryCache();
builder.Services.AddSession(options =>
{
    options.IdleTimeout = TimeSpan.FromMinutes(30);
    options.Cookie.Name = ".Staj.Session";
    options.Cookie.HttpOnly = true;
    options.Cookie.IsEssential = true;
    options.Cookie.SameSite = SameSiteMode.Strict;
    options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
});

// StajDbContext için SQLite bağlantısını ayarlama
builder.Services.AddDbContext<StajDbContext>(options =>
{
    options.UseSqlite(fullConnectionString);
});

WebApplication app = builder.Build();

// Yönlendirme sonrası oturumu kullanıma açma
app.UseStaticFiles();
app.UseRouting();
app.UseSession();

// Ana sayfada giriş ekranını açma
app.MapControllerRoute(
    name: "login",
    pattern: "",
    defaults: new { controller = "Account", action = "Login" });

// İstekleri controller ve action adına göre yönlendirme
app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Account}/{action=Index}/{id?}");

// Geliştirme ortamında ilk admin hesabını oluşturma
if (app.Environment.IsDevelopment())
{
    app.Lifetime.ApplicationStarted.Register(() =>
    {
        using IServiceScope scope = app.Services.CreateScope();
        StajDbContext database = scope.ServiceProvider.GetRequiredService<StajDbContext>();
        PasswordService passwordService = scope.ServiceProvider.GetRequiredService<PasswordService>();

        bool adminExists = database.Users.Any(user => user.Role == "Admin");
        bool testAccountExists = database.Users.Any(user =>
            user.UserName == "admin" || user.Email == "admin@staj.local");

        if (adminExists == false && testAccountExists == false)
        {
            User admin = new User();
            admin.UserName = "admin";
            admin.Email = "admin@staj.local";
            admin.Role = "Admin";
            admin.PasswordHash = passwordService.HashPassword(admin, "AdminTest!2026");

            database.Users.Add(admin);
            database.SaveChanges();
        }
        else if (adminExists == false)
        {
            app.Logger.LogWarning("Test admini oluşturulamadı: kullanıcı adı veya e-posta kullanımda.");
        }
    });
}

app.Run();
