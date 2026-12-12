namespace StajYonetimSistemi.Services;

public class StudentDocumentFileService
{
    private readonly IWebHostEnvironment environment;
    private readonly IHttpContextAccessor context;
    private readonly ILogger<StudentDocumentFileService> logger;

    public StudentDocumentFileService(IWebHostEnvironment environment, IHttpContextAccessor context, ILogger<StudentDocumentFileService> logger)
    {
        this.environment = environment;
        this.context = context;
        this.logger = logger;
    }

    public string GetPendingDirectory()
    {
        return Path.Combine(environment.ContentRootPath, "Uploads", "PendingDocuments");
    }

    // Oturum anahtarıyla öğrencinin geçici dosya yolunu bulma
    public string? GetPendingUploadPath(int userId)
    {
        string? token = context.HttpContext!.Session.GetString("PendingDocumentToken");
        string? extension = context.HttpContext!.Session.GetString("PendingDocumentExtension");
        if (!Guid.TryParseExact(token, "N", out _) ||
            extension is not (".docx" or ".pdf" or ".jpg" or ".jpeg" or ".png"))
            return null;

        return Path.Combine(GetPendingDirectory(), $"{userId}_{token}{extension}");
    }

    // Öğrencinin geçici dosyasını ve oturum bilgilerini temizleme
    public void DeletePendingUpload(int userId)
    {
        string? path = GetPendingUploadPath(userId);
        if (path != null)
            TryDeleteUploadFile(path);

        context.HttpContext!.Session.Remove("PendingDocumentToken");
        context.HttpContext!.Session.Remove("PendingDocumentExtension");
        context.HttpContext!.Session.Remove("PendingDocumentFileName");
    }

    // Önceki belge dosyasını güvenli konumdan silme
    public void DeleteStoredDocument(string? relativePath, string currentPath)
    {
        if (string.IsNullOrWhiteSpace(relativePath))
            return;

        try
        {
            string directory = Path.GetFullPath(Path.Combine(
                environment.ContentRootPath, "Uploads", "Documents"));
            string previousPath = Path.GetFullPath(Path.Combine(
                environment.ContentRootPath,
                relativePath.Replace('/', Path.DirectorySeparatorChar)));
            if (string.Equals(Path.GetDirectoryName(previousPath), directory,
                    StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(previousPath, currentPath, StringComparison.OrdinalIgnoreCase))
                TryDeleteUploadFile(previousPath);
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            logger.LogWarning(exception, "Önceki Ek-16 dosyasının yolu okunamadı.");
        }
    }

    //Yükleme artığını silmeyi deneme ve silme hatasını kaydetme
    public void TryDeleteUploadFile(string path)
    {
        try
        {
            if (System.IO.File.Exists(path))
                System.IO.File.Delete(path);
        }
        catch (Exception exception)
        {
            // Temizlik hatası da loglanır; dosya yolu/istisna kullanıcıya gösterilmez.
            logger.LogError(exception, "Yükleme artığı silinemedi: {Path}", path);
        }
    }
}
