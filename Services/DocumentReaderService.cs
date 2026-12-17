namespace StajYonetimSistemi.Services;

// Dosya uzantısına göre uygun belge okuyucusunu seçme
public sealed class DocumentReaderService
{
    // Okuyucular ortak DocumentReader türünde tutulur, hangisinin çalışacağı uzantıya göre belirlenir
    private readonly List<DocumentReader> readers;

    public DocumentReaderService(
        WordDocumentReader wordReader,
        PdfDocumentReader pdfReader,
        ImageDocumentReader imageReader)
    {
        readers = new List<DocumentReader> { wordReader, pdfReader, imageReader };
    }

    // Dosyayı okuyabilen okuyucuyu bulup okuma (çok biçimlilik: her okuyucu ReadAsync'i kendi yöntemiyle uygular)
    public async Task<DocumentTextResult> ReadAsync(
        string filePath,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);

        string extension = Path.GetExtension(filePath).ToLowerInvariant();
        foreach (DocumentReader reader in readers)
        {
            if (reader.CanRead(extension))
            {
                return await reader.ReadAsync(filePath, cancellationToken);
            }
        }

        throw new NotSupportedException("Yalnızca DOCX, PDF, JPG, JPEG ve PNG belgeleri okunabilir.");
    }
}

// Okuyucunun döndürdüğü metin ve görüntü kontrollerinin sonuçlarını tutma
public class DocumentTextResult
{
    // Belgedeki metnin tamamı
    public string Text { get; set; } = "";

    // Görüntüden okunan belgede tablo düzenine göre sıralanmış metin, DOCX'te null
    public string? PositionedText { get; set; }

    // Görüntüden okunan sağlık yardımı seçeneği (1-6)
    public int? HealthAidStatus { get; set; }

    // Sağlık kutusunun görüntüden kontrol edilip edilmediği
    public bool HealthAidImageChecked { get; set; }

    // Onay kutuları ve işveren imza/kaşe alanının kontrol sonucu
    public ApprovalAreaResult? Approval { get; set; }
}
