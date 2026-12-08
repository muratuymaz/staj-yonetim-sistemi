namespace StajYonetimSistemi.Services;

// Dosya uzantısına göre uygun belge okuyucusunu seçer.
public sealed class DocumentReaderService
{
    private readonly PdfDocumentReader pdfReader;
    private readonly WordDocumentReader wordReader;
    private readonly ImageDocumentReader imageReader;
    private readonly DocumentAiReaderService documentAiReader;

    public DocumentReaderService(
        PdfDocumentReader pdfReader,
        WordDocumentReader wordReader,
        ImageDocumentReader imageReader,
        DocumentAiReaderService documentAiReader)
    {
        this.pdfReader = pdfReader;
        this.wordReader = wordReader;
        this.imageReader = imageReader;
        this.documentAiReader = documentAiReader;
    }

    // DOCX ve PDF'yi yerel okuyucularla okur; gerektiğinde OCR'a asenkron olarak geçer.
    public async Task<string> ReadTextAsync(
        string filePath,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);

        string extension = Path.GetExtension(filePath).ToLowerInvariant();

        switch (extension)
        {
            case ".docx":
                // DOCX metni mevcut yerel Word okuyucusuyla alınır.
                return wordReader.ReadText(filePath);

            case ".pdf":
                // PDF'de önce yerel metin katmanını okumayı dener.
                string pdfText = pdfReader.ReadText(filePath);

                if (!string.IsNullOrWhiteSpace(pdfText))
                {
                    return pdfText;
                }

                // PDF metin katmanı boşsa taranmış belgeyi Document AI OCR'a gönderir.
                return await documentAiReader.ReadTextAsync(filePath, cancellationToken);

            case ".jpg":
            case ".jpeg":
            case ".png":
                // Görsel dosyalarını OCR yapan görsel okuyucuya yönlendirir.
                return await imageReader.ReadTextAsync(filePath, cancellationToken);

            default:
                throw new NotSupportedException(
                    "Yalnızca DOCX, PDF, JPG, JPEG ve PNG belgeleri okunabilir.");
        }
    }
    /// Controller'lar asenkron metoda geçirilene kadar eski DOCX/PDF çağrılarını korur.
    /// Bu geçiş metodu OCR çalıştırmaz.
    public string ReadText(string filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);

        string extension = Path.GetExtension(filePath).ToLowerInvariant();

        return extension switch
        {
            ".pdf" => pdfReader.ReadText(filePath),
            ".docx" => wordReader.ReadText(filePath),
            _ => throw new NotSupportedException(
                "Mevcut senkron çağrı yalnızca DOCX ve PDF belgelerini okuyabilir.")
        };
    }
}
