using Google.Cloud.DocumentAI.V1;
using Google.Protobuf;

namespace StajYonetimSistemi.Services;

// Google Document AI işlemcisine dosya gönderip belgedeki metni alır.
public sealed class DocumentAiReaderService
{
    private readonly DocumentProcessorServiceClient client;
    private readonly string processorName;

    public DocumentAiReaderService(
        DocumentProcessorServiceClient client,
        IConfiguration configuration)
    {
        this.client = client;

        // İşlemci adresi proje, bölge ve işlemci kimliğinin birleşiminden oluşur.
        string projectId = GetRequiredSetting(configuration, "ProjectId");
        string locationId = GetRequiredSetting(configuration, "LocationId");
        string processorId = GetRequiredSetting(configuration, "ProcessorId");
        processorName = $"projects/{projectId}/locations/{locationId}/processors/{processorId}";
    }

    // Desteklenen bir dosyayı Document AI'a gönderir ve tanınan metni döndürür.
    public async Task<string> ReadTextAsync(
        string filePath,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);

        // Dosya türünü Google'a MIME tipi olarak bildirmek gerekir.
        string mimeType = GetMimeType(filePath);
        byte[] fileBytes = await File.ReadAllBytesAsync(filePath, cancellationToken);

        ProcessRequest request = new()
        {
            Name = processorName,
            RawDocument = new RawDocument
            {
                Content = ByteString.CopyFrom(fileBytes),
                MimeType = mimeType
            }
        };

        // Document AI isteği gönderilir; iptal belirteci uygulama kapanışını ve iptali iletir.
        ProcessResponse response = await client.ProcessDocumentAsync(request, cancellationToken);
        return response.Document?.Text ?? string.Empty;
    }

    private static string GetRequiredSetting(IConfiguration configuration, string key)
    {
        return configuration[$"GoogleDocumentAi:{key}"] is { Length: > 0 } value
            ? value
            : throw new InvalidOperationException($"GoogleDocumentAi:{key} ayarı bulunamadı.");
    }

    private static string GetMimeType(string filePath)
    {
        return Path.GetExtension(filePath).ToLowerInvariant() switch
        {
            ".pdf" => "application/pdf",
            ".png" => "image/png",
            ".jpg" or ".jpeg" => "image/jpeg",
            ".tif" or ".tiff" => "image/tiff",
            _ => throw new NotSupportedException(
                "Document AI okuması için PDF, PNG, JPEG veya TIFF dosyası gerekir.")
        };
    }
}
