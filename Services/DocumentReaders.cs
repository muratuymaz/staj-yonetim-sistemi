using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;

namespace StajYonetimSistemi.Services;

// Belge okuyucularının ortak işlemini tanımlama
// Her okuyucu kendi dosya türünü farklı yöntemle okur ama hepsi aynı ReadAsync metoduyla çağrılır
public abstract class DocumentReader
{
    // Okuyucunun okuyabildiği dosya uzantıları
    public abstract string[] Extensions { get; }

    // Dosyayı okuyup metni ve görüntü kontrollerinin sonucunu döndürme
    public abstract Task<DocumentTextResult> ReadAsync(string filePath, CancellationToken cancellationToken);

    // Okuyucunun verilen uzantıyı okuyup okuyamadığını kontrol etme
    public bool CanRead(string extension)
    {
        return Extensions.Contains(extension);
    }
}

// DOCX belgesini internete gönderilmeden yerelde Open XML ile okuma
public class WordDocumentReader : DocumentReader
{
    public override string[] Extensions
    {
        get { return new[] { ".docx" }; }
    }

    // DOCX metnini ve işveren imza hücresindeki resmi okuma
    public override Task<DocumentTextResult> ReadAsync(string filePath, CancellationToken cancellationToken)
    {
        // DOCX'te imza ancak eklenmiş bir resim olarak bulunabilir, kaşe imzadan ayırt edilemez
        DocumentTextResult result = new DocumentTextResult
        {
            Text = ReadText(filePath),
            Approval = new ApprovalAreaResult
            {
                EmployerSignaturePresent = HasSignatureImage(filePath)
            }
        };
        return Task.FromResult(result);
    }

    // DOCX belgesindeki paragraf metinlerini okuma
    private static string ReadText(string filePath)
    {
        using WordprocessingDocument document = WordprocessingDocument.Open(filePath, false);
        Body? body = document.MainDocumentPart?.Document?.Body;
        if (body == null)
        {
            return "";
        }

        List<string> lines = new List<string>();
        foreach (Paragraph paragraph in body.Descendants<Paragraph>())
        {
            string line = string.Concat(paragraph.Descendants<Text>().Select(text => text.Text));
            if (!string.IsNullOrWhiteSpace(line))
            {
                lines.Add(line);
            }
        }
        return string.Join(Environment.NewLine, lines);
    }

    // "İmza / Kaşe" yazan hücrede veya aynı satırdaki sonraki hücrelerde resim arama, hücre yoksa null döndürme
    private static bool? HasSignatureImage(string filePath)
    {
        using WordprocessingDocument document = WordprocessingDocument.Open(filePath, false);
        Body? body = document.MainDocumentPart?.Document?.Body;
        if (body == null)
        {
            return null;
        }

        foreach (TableCell cell in body.Descendants<TableCell>())
        {
            string text = string.Concat(cell.Descendants<Text>().Select(item => item.Text));
            if (!text.Contains("İmza") || !text.Contains("Kaşe"))
            {
                continue;
            }

            if (HasImage(cell))
            {
                return true;
            }
            foreach (TableCell next in cell.ElementsAfter().OfType<TableCell>())
            {
                if (HasImage(next))
                {
                    return true;
                }
            }
            return false;
        }
        return null;
    }

    // Hücrede resim olup olmadığını kontrol etme
    private static bool HasImage(TableCell cell)
    {
        return cell.Descendants<Drawing>().Any() || cell.Descendants<Picture>().Any();
    }
}

// PDF belgesini sayfa sayfa görsele çevirip Cloud Vision ile okuma
public class PdfDocumentReader : DocumentReader
{
    private readonly CloudVisionReaderService visionReader;

    public PdfDocumentReader(CloudVisionReaderService visionReader)
    {
        this.visionReader = visionReader;
    }

    public override string[] Extensions
    {
        get { return new[] { ".pdf" }; }
    }

    public override Task<DocumentTextResult> ReadAsync(string filePath, CancellationToken cancellationToken)
    {
        return visionReader.ReadPdfAsync(filePath, cancellationToken);
    }
}

// JPG, JPEG veya PNG görselini Cloud Vision ile okuma
public class ImageDocumentReader : DocumentReader
{
    private readonly CloudVisionReaderService visionReader;

    public ImageDocumentReader(CloudVisionReaderService visionReader)
    {
        this.visionReader = visionReader;
    }

    public override string[] Extensions
    {
        get { return new[] { ".jpg", ".jpeg", ".png" }; }
    }

    public override Task<DocumentTextResult> ReadAsync(string filePath, CancellationToken cancellationToken)
    {
        return visionReader.ReadImageAsync(filePath, cancellationToken);
    }
}
