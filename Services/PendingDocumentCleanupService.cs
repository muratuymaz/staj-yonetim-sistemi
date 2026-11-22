namespace StajYonetimSistemi.Services;

// Süresi dolan geçici Ek-16 belgelerini düzenli aralıklarla temizleme
public sealed class PendingDocumentCleanupService(
    IWebHostEnvironment environment,
    ILogger<PendingDocumentCleanupService> logger) : BackgroundService
{
    private static readonly TimeSpan MaximumAge = TimeSpan.FromMinutes(30);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using PeriodicTimer timer = new(TimeSpan.FromMinutes(15));
        do
        {
            CleanExpiredFiles();
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private void CleanExpiredFiles()
    {
        string directory = Path.Combine(environment.ContentRootPath, "Uploads", "PendingDocuments");
        if (Directory.Exists(directory) == false)
            return;

        DateTime expiryTime = DateTime.UtcNow - MaximumAge;
        foreach (string filePath in Directory.EnumerateFiles(directory))
        {
            try
            {
                if (System.IO.File.GetLastWriteTimeUtc(filePath) < expiryTime)
                    System.IO.File.Delete(filePath);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                logger.LogWarning(exception, "Süresi dolan geçici belge silinemedi.");
            }
        }
    }
}
