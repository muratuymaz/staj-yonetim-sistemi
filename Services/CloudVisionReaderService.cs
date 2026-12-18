using Google.Apis.Auth.OAuth2;
using Google.Api.Gax.Grpc;
using Google.Cloud.Vision.V1;
using SkiaSharp;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;

namespace StajYonetimSistemi.Services;

// Görsellerden ve taranmış PDF belgelerinden metin okuma
public class CloudVisionReaderService
{
    // Okunabilecek en fazla PDF sayfası, her sayfa ayrı bir Vision isteğidir
    private const int MaxPdfPages = 5;

    // PDF sayfasının görsele çevrileceği genişlik
    private const int PdfRenderWidth = 1712;

    // Dil ipucu verilmediğinde el yazısı Türkçe isimlerin Kiril harfleriyle okunmasını önleme
    private static readonly ImageContext TurkishContext = new ImageContext { LanguageHints = { "tr" } };

    private readonly IConfiguration configuration;
    private readonly IWebHostEnvironment environment;

    public CloudVisionReaderService(IConfiguration configuration, IWebHostEnvironment environment)
    {
        this.configuration = configuration;
        this.environment = environment;
    }

    // Görseli okuyup metni, tablo değerlerini ve kutu kontrollerini döndürme
    public async Task<DocumentTextResult> ReadImageAsync(string filePath, CancellationToken cancellationToken)
    {
        ImageAnnotatorClient client = await CreateClientAsync(cancellationToken);
        byte[] fileBytes = await File.ReadAllBytesAsync(filePath, cancellationToken);

        TextAnnotation annotation = await DetectTextAsync(client, fileBytes, cancellationToken);
        DocumentTextResult content = CreateResult(new List<TextAnnotation> { annotation });

        // Tablo çizgileriyle okunan değerler varsa satır tabanlı metin yerine onları kullanma
        string? tableText = Ek16TableReader.Read(fileBytes, annotation);
        if (tableText != null)
        {
            content.PositionedText = tableText;
        }

        content.HealthAidImageChecked = true;
        content.HealthAidStatus = DetectHealthAid(fileBytes, annotation);
        content.Approval = new ApprovalAreaChecker().Check(fileBytes, annotation);
        return content;
    }

    // Kimlik dosyasıyla Vision istemcisini oluşturma
    private async Task<ImageAnnotatorClient> CreateClientAsync(CancellationToken cancellationToken)
    {
        string credentialsPath = configuration["GoogleCloudVision:CredentialsPath"]
            ?? throw new InvalidOperationException("Google kimlik dosyasının yolu bulunamadı.");
        string fullPath = Path.GetFullPath(credentialsPath, environment.ContentRootPath);
        if (File.Exists(fullPath) == false)
        {
            throw new FileNotFoundException("Cloud Vision kimlik dosyası bulunamadı.", fullPath);
        }

        ServiceAccountCredential account = CredentialFactory.FromFile<ServiceAccountCredential>(fullPath);
        return await new ImageAnnotatorClientBuilder
        {
            GoogleCredential = account.ToGoogleCredential()
        }.BuildAsync(cancellationToken);
    }

    // Görseldeki metnin tamamını Türkçe dil ipucuyla Vision'a okutma
    private static async Task<TextAnnotation> DetectTextAsync(ImageAnnotatorClient client, byte[] imageBytes,
        CancellationToken cancellationToken)
    {
        return await client.DetectDocumentTextAsync(Image.FromBytes(imageBytes), TurkishContext,
            CallSettings.FromCancellationToken(cancellationToken));
    }

    // Sağlık kutusunu önce OCR'ın okuduğu sembollerden, sonuç yoksa piksellerden bulma
    private static int? DetectHealthAid(byte[] imageBytes, TextAnnotation annotation)
    {
        int? status = HealthAidCheckboxDetector.DetectFromText(annotation.Text);
        if (status == null)
        {
            status = HealthAidCheckboxDetector.Detect(imageBytes, annotation);
        }
        return status;
    }

    // PDF sayfalarını görsele çevirip her sayfaya görsel ile aynı kontrolleri uygulama
    public async Task<DocumentTextResult> ReadPdfAsync(string filePath, CancellationToken cancellationToken)
    {
        ImageAnnotatorClient client = await CreateClientAsync(cancellationToken);
        byte[] fileBytes = await File.ReadAllBytesAsync(filePath, cancellationToken);

        using PdfDocument pdf = PdfDocument.Open(filePath);
        if (pdf.NumberOfPages > MaxPdfPages)
        {
            throw new InvalidOperationException("Taranmış PDF en fazla 5 sayfa olabilir.");
        }

        List<TextAnnotation> annotations = new List<TextAnnotation>();
        List<string> tableTexts = new List<string>();
        List<int> healthStatuses = new List<int>();
        ApprovalAreaChecker approvalChecker = new ApprovalAreaChecker();
        ApprovalAreaResult? approval = null;

        for (int page = 0; page < pdf.NumberOfPages; page++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            byte[] pageBytes = RenderPdfPage(fileBytes, page);
            TextAnnotation annotation = await DetectTextAsync(client, pageBytes, cancellationToken);
            if (annotation == null)
            {
                continue;
            }
            annotations.Add(annotation);

            string? tableText = Ek16TableReader.Read(pageBytes, annotation);
            if (tableText != null)
            {
                tableTexts.Add(tableText);
            }

            int? status = DetectHealthAid(pageBytes, annotation);
            // Yatay kutular OCR'da kaybolursa PDF'nin kendi metnindeki açık işaretleri kontrol etme
            if (status == null)
            {
                string pageText = ContentOrderTextExtractor.GetText(pdf.GetPage(page + 1));
                status = HealthAidCheckboxDetector.DetectPdfSelection(pageText);
            }
            if (status != null)
            {
                healthStatuses.Add(status.Value);
            }

            // Onay ve imza alanları hangi sayfada bulunursa o sayfanın sonucunu kullanma
            ApprovalAreaResult pageApproval = approvalChecker.Check(pageBytes, annotation);
            bool areaFound = pageApproval.StudentApprovalFilled != null || pageApproval.EmployerSignaturePresent != null;
            if (approval == null && areaFound)
            {
                approval = pageApproval;
            }
        }

        DocumentTextResult content = CreateResult(annotations);
        content.HealthAidImageChecked = true;
        content.Approval = approval;

        // Tablo veya sağlık kutusu birden fazla sayfada bulunduysa hangisinin doğru olduğu bilinemez
        if (tableTexts.Count == 1)
        {
            content.PositionedText = tableTexts[0];
        }
        if (healthStatuses.Count == 1)
        {
            content.HealthAidStatus = healthStatuses[0];
        }
        return content;
    }

    // PDF sayfasını PNG görseline çevirme
    private static byte[] RenderPdfPage(byte[] fileBytes, int page)
    {
        // PDF görüntüleme kütüphanesi yalnızca Windows, Linux ve macOS'ta çalışır
        if (OperatingSystem.IsWindows() || OperatingSystem.IsLinux() || OperatingSystem.IsMacOS())
        {
            PDFtoImage.RenderOptions options = new PDFtoImage.RenderOptions(
                Width: PdfRenderWidth, WithAspectRatio: true, WithAnnotations: true);
            using SKBitmap bitmap = PDFtoImage.Conversion.ToImage(fileBytes, page, options: options);
            using SKData png = bitmap.Encode(SKEncodedImageFormat.Png, 100);
            return png.ToArray();
        }

        throw new PlatformNotSupportedException("PDF okuma bu işletim sisteminde desteklenmiyor.");
    }

    // OCR metnini birleştirme ve kelimeleri konumlarına göre satırlara ayırma
    private static DocumentTextResult CreateResult(List<TextAnnotation> annotations)
    {
        List<string> texts = new List<string>();
        List<string> positionedLines = new List<string>();

        foreach (TextAnnotation annotation in annotations)
        {
            if (annotation == null)
            {
                continue;
            }
            texts.Add(annotation.Text ?? "");

            foreach (Page page in annotation.Pages)
            {
                // Çok küçük görsellerde sütunlar karışabildiği için konuma göre satır üretmeme
                if (Math.Max(page.Width, page.Height) < 1024 || Math.Min(page.Width, page.Height) < 768)
                {
                    continue;
                }

                List<OcrWord> words = new List<OcrWord>();
                foreach (OcrWord word in OcrWord.ReadWords(page))
                {
                    if (!string.IsNullOrWhiteSpace(word.Text))
                    {
                        words.Add(word);
                    }
                }

                foreach (List<OcrWord> row in OcrWord.GroupIntoRows(words, 3))
                {
                    positionedLines.Add(JoinRow(row));
                }
            }
        }

        return new DocumentTextResult
        {
            Text = string.Join(Environment.NewLine, texts),
            PositionedText = string.Join(Environment.NewLine, positionedLines)
        };
    }

    // Satırdaki kelimeleri soldan sağa birleştirme ve büyük boşlukları sütun sınırı olarak işaretleme
    private static string JoinRow(List<OcrWord> row)
    {
        List<OcrWord> sorted = row.OrderBy(word => word.Left).ToList();
        double averageHeight = row.Average(word => word.Height);
        List<string> parts = new List<string>();

        for (int index = 0; index < sorted.Count; index++)
        {
            if (index > 0)
            {
                int gap = sorted[index].Left - sorted[index - 1].Right;
                if (gap > Math.Max(20, averageHeight * 2.5))
                {
                    parts.Add("OCR ALAN SINIRI");
                }
            }
            parts.Add(sorted[index].Text);
        }
        return string.Join(" ", parts);
    }
}
