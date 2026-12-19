using DocumentFormat.OpenXml.Packaging;
using SkiaSharp;
using UglyToad.PdfPig;

namespace StajYonetimSistemi.Services;

// Yüklenen dosyanın boyutunu, türünü ve açılabilirliğini kontrol etme
public class DocumentFileValidator
{
    // Dosya boyutu sınırını ve izin verilen uzantıları belirleme
    private const long MaxFileSize = 10 * 1024 * 1024;
    private const string InvalidFileMessage = "Dosya geçersiz veya bozuk. Lütfen geçerli bir belge seçin.";
    private static readonly string[] AllowedExtensions = { ".doc", ".docx", ".pdf", ".jpg", ".jpeg", ".png" };

    // Her dosya türünün başında bulunması gereken baytları tanımlama
    private static readonly Dictionary<string, byte[]> FileSignatures = new Dictionary<string, byte[]>
    {
        { ".doc", new byte[] { 0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1 } },
        { ".docx", new byte[] { 0x50, 0x4B, 0x03, 0x04 } },
        { ".pdf", new byte[] { 0x25, 0x50, 0x44, 0x46, 0x2D } },
        { ".png", new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A } },
        { ".jpg", new byte[] { 0xFF, 0xD8, 0xFF } },
        { ".jpeg", new byte[] { 0xFF, 0xD8, 0xFF } }
    };

    private readonly ILogger<DocumentFileValidator> logger;

    public DocumentFileValidator(ILogger<DocumentFileValidator> logger)
    {
        this.logger = logger;
    }

    // Dosyanın boyutunu, türünü ve açılabilirliğini kontrol etme
    public async Task<string?> ValidateAsync(
        IFormFile file,
        CancellationToken cancellationToken = default)
    {
        if (file.Length <= 0 || file.Length > MaxFileSize)
        {
            return "Dosya boş olamaz ve en fazla 10 MB olabilir.";
        }

        string extension = Path.GetExtension(file.FileName).ToLowerInvariant();
        if (!AllowedExtensions.Contains(extension))
        {
            return "Yalnızca DOC, DOCX, PDF, JPEG ve PNG dosyaları yüklenebilir.";
        }

        try
        {
            // Uzantısı değiştirilmiş dosyayı başındaki baytlardan yakalama
            if (!await HasValidFileHeaderAsync(file, extension, cancellationToken))
            {
                return InvalidFileMessage;
            }

            // Uzantıya uygun açılabilirlik kontrolünü seçme
            bool isReadable = false;
            if (extension == ".doc")
            {
                // Eski Word dosyasının içi okunmadığı için başındaki baytları yeterli sayma
                isReadable = true;
            }
            else if (extension == ".docx")
            {
                isReadable = IsReadableDocx(file);
            }
            else if (extension == ".pdf")
            {
                isReadable = IsReadablePdf(file);
            }
            else
            {
                isReadable = IsReadableImage(file);
            }

            if (isReadable)
            {
                return null;
            }
            return InvalidFileMessage;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Yüklenen belge doğrulanamadı. Uzantı: {Extension}", extension);
            return InvalidFileMessage;
        }
    }

    // Dosyanın başındaki baytların uzantının beklediği baytlarla aynı olup olmadığına bakma
    private static async Task<bool> HasValidFileHeaderAsync(
        IFormFile file,
        string extension,
        CancellationToken cancellationToken)
    {
        byte[] expected = FileSignatures[extension];
        byte[] header = new byte[expected.Length];
        int totalRead = 0;

        using (Stream stream = file.OpenReadStream())
        {
            while (totalRead < header.Length)
            {
                int read = await stream.ReadAsync(header, totalRead, header.Length - totalRead, cancellationToken);
                if (read == 0)
                {
                    return false;
                }
                totalRead += read;
            }
        }

        for (int index = 0; index < expected.Length; index++)
        {
            if (header[index] != expected[index])
            {
                return false;
            }
        }
        return true;
    }

    // DOCX belgesinin açılıp açılmadığını kontrol etme
    private static bool IsReadableDocx(IFormFile file)
    {
        using Stream stream = file.OpenReadStream();
        using WordprocessingDocument document = WordprocessingDocument.Open(stream, false);
        return document.MainDocumentPart?.Document?.Body != null;
    }

    // PDF dosyasının en az bir sayfası olup olmadığını kontrol etme
    private static bool IsReadablePdf(IFormFile file)
    {
        using Stream stream = file.OpenReadStream();
        using PdfDocument document = PdfDocument.Open(stream);
        return document.NumberOfPages > 0;
    }

    // Görsel dosyasının açılıp açılmadığını kontrol etme
    private static bool IsReadableImage(IFormFile file)
    {
        using Stream stream = file.OpenReadStream();
        using SKBitmap? bitmap = SKBitmap.Decode(stream);
        return bitmap != null && bitmap.Width > 0 && bitmap.Height > 0;
    }
}
