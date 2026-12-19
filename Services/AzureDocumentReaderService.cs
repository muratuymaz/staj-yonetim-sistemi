using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using SkiaSharp;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;

namespace StajYonetimSistemi.Services;

// Görsel ve PDF belgelerini Azure Document Intelligence ile okuma
public class AzureDocumentReaderService
{
    // Okunabilecek en fazla PDF sayfasını belirleme
    private const int MaxPdfPages = 5;

    // PDF sayfasının görsele çevrileceği genişliği belirleme
    private const int PdfRenderWidth = 1712;

    private const string ApiVersion = "2024-11-30";

    // Ücretsiz katmanda istek sınırına takılınca bekleyip tekrar deneme sayısını belirleme
    private const int MaxRetryCount = 5;

    private readonly IConfiguration configuration;
    private readonly IWebHostEnvironment environment;
    private readonly IHttpClientFactory httpClientFactory;

    public AzureDocumentReaderService(
        IConfiguration configuration,
        IWebHostEnvironment environment,
        IHttpClientFactory httpClientFactory)
    {
        this.configuration = configuration;
        this.environment = environment;
        this.httpClientFactory = httpClientFactory;
    }

    // Görseli okuyup metni, tablo değerlerini ve kutu kontrollerini döndürme
    public async Task<DocumentTextResult> ReadImageAsync(string filePath, CancellationToken cancellationToken)
    {
        byte[] fileBytes = await File.ReadAllBytesAsync(filePath, cancellationToken);
        OcrPage page = await AnalyzeAsync(fileBytes, cancellationToken);

        DocumentTextResult content = new DocumentTextResult
        {
            Text = page.Text,
            PositionedText = Ek16TableReader.Read(fileBytes, page.Cells),
            HealthAidImageChecked = true,
            HealthAidStatus = FindHealthAid(page),
            Approval = new ApprovalAreaChecker().Check(fileBytes, page.Words)
        };
        return content;
    }

    // PDF'yi sayfa sayfa görsele çevirip okuma ve sonuçları birleştirme
    public async Task<DocumentTextResult> ReadPdfAsync(string filePath, CancellationToken cancellationToken)
    {
        byte[] fileBytes = await File.ReadAllBytesAsync(filePath, cancellationToken);
        using PdfDocument pdf = PdfDocument.Open(fileBytes);
        if (pdf.NumberOfPages > MaxPdfPages)
        {
            throw new InvalidOperationException($"PDF en fazla {MaxPdfPages} sayfa olabilir.");
        }

        List<string> texts = new List<string>();
        List<string> tableTexts = new List<string>();
        List<int> healthStatuses = new List<int>();
        ApprovalAreaChecker approvalChecker = new ApprovalAreaChecker();
        ApprovalAreaResult? approval = null;

        for (int pageIndex = 0; pageIndex < pdf.NumberOfPages; pageIndex++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            byte[] pageBytes = RenderPdfPage(fileBytes, pageIndex);
            OcrPage page = await AnalyzeAsync(pageBytes, cancellationToken);
            texts.Add(page.Text);

            string? tableText = Ek16TableReader.Read(pageBytes, page.Cells);
            if (tableText != null)
            {
                tableTexts.Add(tableText);
            }

            int? status = FindHealthAid(page);
            // Kutular okunamazsa PDF'nin kendi metnindeki açık işaretleri kontrol etme
            if (status == null)
            {
                string pageText = ContentOrderTextExtractor.GetText(pdf.GetPage(pageIndex + 1));
                status = HealthAidCheckboxDetector.DetectPdfSelection(pageText);
            }
            if (status != null)
            {
                healthStatuses.Add(status.Value);
            }

            // Onay ve imza alanları hangi sayfada bulunursa o sayfanın sonucunu kullanma
            ApprovalAreaResult pageApproval = approvalChecker.Check(pageBytes, page.Words);
            bool areaFound = pageApproval.StudentApprovalFilled != null || pageApproval.EmployerSignaturePresent != null;
            if (approval == null && areaFound)
            {
                approval = pageApproval;
            }
        }

        DocumentTextResult content = new DocumentTextResult
        {
            Text = string.Join(Environment.NewLine, texts),
            HealthAidImageChecked = true,
            Approval = approval
        };

        // Tablo veya sağlık kutusu birden fazla sayfada bulunduysa sonucu kullanmama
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

    // Sağlık yardımı sütunundaki altı işaret kutusundan seçili olanın numarasını bulma
    private static int? FindHealthAid(OcrPage page)
    {
        // Azure kutuları bazen birkaç hücreye böldüğü için kutu içeren hücreleri tek bölge sayma
        List<OcrTableCell> boxCells = page.Cells
            .Where(cell => cell.Text.Contains(":selected:") || cell.Text.Contains(":unselected:"))
            .ToList();
        if (boxCells.Count == 0)
        {
            return null;
        }
        int left = boxCells.Min(cell => cell.Left);
        int top = boxCells.Min(cell => cell.Top);
        int right = boxCells.Max(cell => cell.Right);
        int bottom = boxCells.Max(cell => cell.Bottom);

        // Kutuları yazının aşağı yönünde, yan fotoğrafta sayfanın açısına göre 1-6 sıralama
        double radians = page.Angle * Math.PI / 180;
        List<OcrSelectionMark> marks = page.Marks
            .Where(mark => mark.CenterX >= left && mark.CenterX <= right &&
                           mark.CenterY >= top && mark.CenterY <= bottom)
            .OrderBy(mark => -mark.CenterX * Math.Sin(radians) + mark.CenterY * Math.Cos(radians))
            .ToList();
        if (marks.Count != 6)
        {
            return null;
        }

        int? selected = null;
        for (int index = 0; index < marks.Count; index++)
        {
            if (marks[index].Selected)
            {
                // Birden fazla işaretli kutu varsa seçimi belirsiz sayma
                if (selected != null)
                {
                    return null;
                }
                selected = index + 1;
            }
        }
        return selected;
    }

    // Görseli Azure'a gönderip sonucun hazır olmasını bekleme
    private async Task<OcrPage> AnalyzeAsync(byte[] imageBytes, CancellationToken cancellationToken)
    {
        (string endpoint, string key) = ReadKey();
        HttpClient client = httpClientFactory.CreateClient();
        // Türkçe harflerin (İ, ı, ş, ğ) daha doğru okunması için belgenin dilini Türkçe bildirme
        string url = $"{endpoint.TrimEnd('/')}/documentintelligence/documentModels/prebuilt-layout:analyze?api-version={ApiVersion}&locale=tr";

        HttpResponseMessage response = await SendAsync(client, () =>
        {
            HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Post, url);
            request.Headers.Add("Ocp-Apim-Subscription-Key", key);
            request.Content = new ByteArrayContent(imageBytes);
            request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
            return request;
        }, cancellationToken);

        if (!response.Headers.TryGetValues("Operation-Location", out IEnumerable<string>? locations))
        {
            throw new InvalidOperationException("Azure okuma isteği başlatılamadı.");
        }
        string operationUrl = locations.First();

        // Okuma bitene kadar sonucu en fazla bir dakika boyunca sorma
        for (int attempt = 0; attempt < 30; attempt++)
        {
            await Task.Delay(2000, cancellationToken);
            HttpResponseMessage result = await SendAsync(client, () =>
            {
                HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Get, operationUrl);
                request.Headers.Add("Ocp-Apim-Subscription-Key", key);
                return request;
            }, cancellationToken);

            using JsonDocument json = JsonDocument.Parse(await result.Content.ReadAsStringAsync(cancellationToken));
            string status = json.RootElement.GetProperty("status").GetString() ?? "";
            if (status == "succeeded")
            {
                return OcrPage.FromAzure(json.RootElement.GetProperty("analyzeResult"));
            }
            if (status == "failed")
            {
                throw new InvalidOperationException("Azure belgeyi okuyamadı.");
            }
        }
        throw new TimeoutException("Azure okuma sonucu zamanında gelmedi.");
    }

    // İstek sınırına takılınca Azure'un söylediği süre kadar bekleyip tekrar gönderme
    private static async Task<HttpResponseMessage> SendAsync(
        HttpClient client,
        Func<HttpRequestMessage> createRequest,
        CancellationToken cancellationToken)
    {
        for (int attempt = 0; attempt < MaxRetryCount; attempt++)
        {
            HttpResponseMessage response = await client.SendAsync(createRequest(), cancellationToken);
            if (response.StatusCode != HttpStatusCode.TooManyRequests)
            {
                response.EnsureSuccessStatusCode();
                return response;
            }

            TimeSpan wait = response.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(5);
            await Task.Delay(wait, cancellationToken);
        }
        throw new InvalidOperationException("Azure istek sınırı aşıldı, biraz sonra tekrar deneyin.");
    }

    // keys klasöründeki dosyadan Azure adresini ve anahtarını okuma
    private (string Endpoint, string Key) ReadKey()
    {
        string keyPath = configuration["AzureDocumentIntelligence:KeyPath"] ?? "keys/azure-docintel.txt";
        string fullPath = Path.GetFullPath(keyPath, environment.ContentRootPath);
        if (!File.Exists(fullPath))
        {
            throw new InvalidOperationException("Azure anahtar dosyası bulunamadı.");
        }

        string[] lines = File.ReadAllLines(fullPath)
            .Select(line => line.Trim())
            .Where(line => line.Length > 0)
            .ToArray();
        if (lines.Length < 2)
        {
            throw new InvalidOperationException("Azure anahtar dosyasında adres ve anahtar bulunmalı.");
        }
        return (lines[0], lines[1]);
    }

    // PDF sayfasını PNG görseline çevirme
    private static byte[] RenderPdfPage(byte[] fileBytes, int page)
    {
        // PDF görüntüleme kütüphanesini yalnızca Windows, Linux ve macOS'ta çalıştırma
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
}
