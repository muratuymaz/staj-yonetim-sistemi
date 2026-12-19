using Microsoft.EntityFrameworkCore;
using System.Security.Cryptography;
using System.Text.Json;
using StajYonetimSistemi.Data;
using StajYonetimSistemi.Models;

namespace StajYonetimSistemi.Services;

public class StudentDocumentFileService
{
    private readonly IWebHostEnvironment environment;
    private readonly IHttpContextAccessor context;
    private readonly ILogger<StudentDocumentFileService> logger;
    private readonly StajDbContext database;

    public StudentDocumentFileService(IWebHostEnvironment environment, IHttpContextAccessor context,
        ILogger<StudentDocumentFileService> logger, StajDbContext database)
    {
        this.environment = environment;
        this.context = context;
        this.logger = logger;
        this.database = database;
    }

    // Dosyanın içeriğini onay sırasında karşılaştırmak için özetini hesaplama
    public static async Task<byte[]> GetFileHashAsync(string path, CancellationToken cancellationToken)
    {
        await using FileStream stream = File.OpenRead(path);
        return await SHA256.HashDataAsync(stream, cancellationToken);
    }

    // Okunan alanları ham OCR metni yerine yalnızca öğrencinin oturumunda saklama
    public void SavePendingResult(string path, byte[] hash, DocumentReadResult result)
    {
        ISession session = context.HttpContext!.Session;
        session.SetString("PendingResultFile", Path.GetFileName(path));
        session.Set("PendingDocumentHash", hash);
        session.Set("PendingReadResult", JsonSerializer.SerializeToUtf8Bytes(result));
    }

    public DocumentReadResult? GetPendingResult(string path)
    {
        ISession session = context.HttpContext!.Session;
        if (session.GetString("PendingResultFile") != Path.GetFileName(path))
            return null;

        byte[]? data = session.Get("PendingReadResult");
        if (data == null)
            return null;

        return JsonSerializer.Deserialize<DocumentReadResult>(data);
    }

    // Onaylanan belgeyi ve okuma sonucunu birlikte kaydetme
    public async Task SaveApprovedDocumentAsync(Document document, string pendingPath,
        StudentProfileForm form, DocumentReadResult result, DateTime submittedAtUtc,
        string? originalFileName, CancellationToken cancellationToken)
    {
        string? previousPath = document.FilePath;
        string fileName = $"{Guid.NewGuid():N}{Path.GetExtension(pendingPath)}";
        string directory = Path.Combine(environment.ContentRootPath, "Uploads", "Documents");
        string finalPath = Path.Combine(directory, fileName);

        try
        {
            Directory.CreateDirectory(directory);
            File.Copy(pendingPath, finalPath);

            // Veritabanına bağlanacak kopyanın ilk okunan dosyayla aynı olduğundan emin olma
            byte[]? originalHash = context.HttpContext!.Session.Get("PendingDocumentHash");
            byte[] savedHash = await GetFileHashAsync(finalPath, cancellationToken);
            if (originalHash == null || !savedHash.SequenceEqual(originalHash))
                throw new InvalidDataException("Geçici belge değişmiş. Ek-16 dosyasını yeniden yükleyin.");

            await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
            document.OriginalFileName = Path.GetFileName(originalFileName ?? fileName);
            document.FilePath = $"Uploads/Documents/{fileName}";
            document.UploadedAt = submittedAtUtc;
            document.Status = DocumentStatus.Approved;
            document.InternshipStartDate = form.InternshipStartDate;
            document.InternshipEndDate = form.InternshipEndDate;
            document.WeeklyWorkDays = string.Join(",", form.InternshipDays);
            result.DocumentId = document.Id;

            DocumentReadResult? previous = await database.DocumentReadResults
                .FirstOrDefaultAsync(item => item.DocumentId == document.Id, cancellationToken);
            if (previous != null) database.DocumentReadResults.Remove(previous);
            database.DocumentReadResults.Add(result);
            await database.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch
        {
            TryDeleteUploadFile(finalPath);
            throw;
        }

        DeleteStoredDocument(previousPath, finalPath);
    }

    public string GetPendingDirectory()
    {
        return Path.Combine(environment.ContentRootPath, "Uploads", "PendingDocuments");
    }

    // Yarım bırakılıp 30 dakikadan eski kalan onaylanmamış belgeleri silme
    public void DeleteOldPendingUploads()
    {
        string directory = GetPendingDirectory();
        if (!Directory.Exists(directory))
            return;

        DateTime oldestAllowed = DateTime.UtcNow.AddMinutes(-30);
        foreach (string filePath in Directory.GetFiles(directory))
        {
            if (File.GetLastWriteTimeUtc(filePath) < oldestAllowed)
                TryDeleteUploadFile(filePath);
        }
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

        context.HttpContext!.Session.Remove("PendingResultFile");
        context.HttpContext!.Session.Remove("PendingDocumentHash");
        context.HttpContext!.Session.Remove("PendingReadResult");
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
            // Temizlik hatasını loglama, dosya yolunu kullanıcıya göstermeme
            logger.LogError(exception, "Yükleme artığı silinemedi: {Path}", path);
        }
    }
}
