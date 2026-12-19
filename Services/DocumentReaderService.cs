namespace StajYonetimSistemi.Services;

// Dosya uzantısına göre uygun belge okuyucusunu seçme
public sealed class DocumentReaderService
{
    // Okuyucuları ortak DocumentReader türünde tutma
    private readonly List<DocumentReader> readers;

    public DocumentReaderService(
        WordDocumentReader wordReader,
        PdfDocumentReader pdfReader,
        ImageDocumentReader imageReader)
    {
        readers = new List<DocumentReader> { wordReader, pdfReader, imageReader };
    }

    // Uzantıya uygun okuyucuyu bulup ReadAsync ile okuma
    public async Task<DocumentTextResult> ReadAsync(
        string filePath,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(filePath))
        {
            throw new ArgumentException("Dosya yolu boş olamaz.");
        }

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
    // Belgedeki metnin tamamını tutma
    public string Text { get; set; } = "";

    // Görüntüden okunan belgede tablo düzenine göre sıralanmış metni tutma
    public string? PositionedText { get; set; }

    // Görüntüden okunan sağlık yardımı seçeneğini (1-6) tutma
    public int? HealthAidStatus { get; set; }

    // Sağlık kutusunun görüntüden kontrol edilip edilmediğini tutma
    public bool HealthAidImageChecked { get; set; }

    // Onay kutuları ve işveren imza/kaşe alanının kontrol sonucunu tutma
    public ApprovalAreaResult? Approval { get; set; }
}
