using System.Globalization;
using Google.Cloud.Vision.V1;
using SkiaSharp;

namespace StajYonetimSistemi.Services;

// Ek-16'da onay alanlarının boşluğunu ve işveren imza/kaşesini kontrol etme
public class ApprovalAreaChecker
{
    // Onay kutularında ve imza alanında önceden basılı olan kelimeler
    private const string PrintedText =
        "Belge üzerindeki bilgilerin doğru olduğunu bildirir staj yapacağım firmanın iş yeri " +
        "kurallarına uyacağımı öğrencilik sıfatına yakışmayan hiçbir eylem ve fiilde " +
        "bulunmayacağıma üniversitem ve fakültem adına iyi bir çalışma sergileyeceğimi arz ederim " +
        "Tarih İmza Adı Soyadı Kaşe";

    // Bir alanın dolu sayılması için gereken en az mürekkep oranı (alan pikselinin binde 2'si)
    private const double FilledInkRatio = 0.002;

    // İmza alanında kaşe sayılması için gereken en az renkli mürekkep oranı (%4,5)
    private const double ColoredStampRatio = 0.045;

    private static readonly CultureInfo TurkishCulture = CultureInfo.GetCultureInfo("tr-TR");

    private readonly HashSet<string> printedWords;

    public ApprovalAreaChecker()
    {
        printedWords = new HashSet<string>();
        foreach (string word in PrintedText.Split(' '))
        {
            printedWords.Add(Normalize(word));
        }
    }

    // Görüntüdeki dört kontrolü yapma, alan bulunamazsa sonucu null bırakma
    public ApprovalAreaResult Check(byte[] imageBytes, TextAnnotation annotation)
    {
        ApprovalAreaResult result = new ApprovalAreaResult();
        using SKBitmap? image = SKBitmap.Decode(imageBytes);
        if (image == null || annotation == null || annotation.Pages.Count != 1)
            return result;

        List<OcrWord> words = OcrWord.ReadWords(annotation.Pages[0]);
        OcrWord? studentHeading = FindHeading(words, "ÖĞRENCİNİN", "ONAYI");
        OcrWord? advisorHeading = FindHeading(words, "DANIŞMANI", "ONAYI");
        if (words.Count == 0)
            return result;

        // Tablonun sol kenarını sayfadaki en soldaki kelimeden tahmin etme
        int pageLeft = Math.Max(0, words.Min(word => word.Left) - 10);
        int pageRight = Math.Min(image.Width - 1, image.Width - pageLeft);

        if (studentHeading != null && advisorHeading != null)
        {
            CheckApprovalBoxes(image, words, studentHeading, advisorHeading, pageLeft, pageRight, result);
        }

        CheckEmployerSignature(image, words, studentHeading, pageRight, result);
        return result;
    }

    // Öğrenci ve staj danışmanı onay kutularında yazı veya imza olup olmadığını bulma
    private void CheckApprovalBoxes(SKBitmap image, List<OcrWord> words, OcrWord studentHeading,
        OcrWord advisorHeading, int pageLeft, int pageRight, ApprovalAreaResult result)
    {
        int top = Math.Max(studentHeading.Bottom, advisorHeading.Bottom) + studentHeading.Height / 2;

        // Kutuların altı "ÖNEMLİ NOT" yazısıdır, bulunamazsa sayfanın bir bölümünü alma
        OcrWord? note = words
            .Where(word => Normalize(word.Text) == "ÖNEMLİ" && word.Top > top)
            .OrderBy(word => word.Top)
            .FirstOrDefault();
        int bottom = note != null
            ? note.Top - note.Height / 2
            : Math.Min(image.Height - 1, top + image.Height / 8);

        // Danışman kutusu, sağ taraftaki "Adı:" yazısının biraz solundan başlar
        OcrWord? advisorName = words
            .Where(word => Normalize(word.Text) == "ADI" && word.Top > top && word.Top < bottom &&
                           word.Left > image.Width * 0.35)
            .OrderBy(word => word.Top)
            .FirstOrDefault();
        if (advisorName == null || bottom <= top)
            return;

        int split = advisorName.Left - advisorName.Height;
        SKRectI studentArea = new SKRectI(pageLeft, top, split, bottom);
        SKRectI advisorArea = new SKRectI(split, top, pageRight, bottom);

        result.StudentApprovalFilled = HasHandwrittenWord(words, studentArea) ||
                                       IsFilled(image, studentArea, words);
        result.AdvisorApprovalFilled = HasHandwrittenWord(words, advisorArea) ||
                                       IsFilled(image, advisorArea, words);
    }

    // "İmza / Kaşe" yazısının sağındaki alanda imza ve kaşe arama
    private void CheckEmployerSignature(SKBitmap image, List<OcrWord> words, OcrWord? studentHeading,
        int pageRight, ApprovalAreaResult result)
    {
        OcrWord? stampLabel = words.FirstOrDefault(word => Normalize(word.Text).EndsWith("KAŞE") ||
                                                           Normalize(word.Text).EndsWith("KASE"));
        if (stampLabel == null)
            return;

        // İmza hücresi "Görev / Unvanı" satırından öğrenci onayı başlığına kadar uzanır
        OcrWord? titleLabel = words
            .Where(word => Normalize(word.Text) == "GÖREV" && word.Left < stampLabel.Left &&
                           Math.Abs(word.Top - stampLabel.Top) < stampLabel.Height * 6)
            .FirstOrDefault();
        int top = titleLabel != null
            ? titleLabel.Top - titleLabel.Height
            : stampLabel.Top - stampLabel.Height * 3;
        int bottom = studentHeading != null && studentHeading.Top > stampLabel.Bottom
            ? studentHeading.Top - 2
            : stampLabel.Bottom + stampLabel.Height * 3;
        int left = stampLabel.Right + stampLabel.Height / 2;
        if (left >= pageRight || top >= bottom)
            return;

        SKRectI signatureArea = new SKRectI(left, Math.Max(0, top), pageRight, Math.Min(image.Height - 1, bottom));
        result.EmployerSignaturePresent = IsFilled(image, signatureArea, words);

        // Alanda en az iki okunabilir kelime varsa kaşe sayma, yoksa renkli mürekkebe bakma
        int stampWords = 0;
        foreach (OcrWord word in WordsInside(words, signatureArea))
        {
            if (!IsPrinted(word.Text) && Normalize(word.Text).Length >= 3)
                stampWords++;
        }
        // Mavi imza alanın %3'ü kadarını kapladığı için renkli kaşe eşiği %4,5 seçildi
        bool hasColoredStamp = MeasureColoredInk(image, signatureArea) > ColoredStampRatio;
        result.EmployerStampPresent = result.EmployerSignaturePresent == true && (stampWords >= 2 || hasColoredStamp);
    }

    // Alandaki renkli (mavi, mor, kırmızı) mürekkep piksellerinin oranını hesaplama
    private static double MeasureColoredInk(SKBitmap image, SKRectI area)
    {
        int colored = 0;
        int total = 0;
        for (int x = area.Left; x < area.Right; x++)
        {
            for (int y = area.Top; y < area.Bottom; y++)
            {
                total++;
                SKColor color = image.GetPixel(x, y);
                int max = Math.Max(color.Red, Math.Max(color.Green, color.Blue));
                int min = Math.Min(color.Red, Math.Min(color.Green, color.Blue));
                if (color.Alpha > 128 && max - min > 60 && (color.Red + color.Green + color.Blue) / 3 < 200)
                    colored++;
            }
        }
        return total == 0 ? 0 : (double)colored / total;
    }

    // Alanda basılı olmayan, harf içeren bir kelime varsa el yazısı kabul etme
    private bool HasHandwrittenWord(List<OcrWord> words, SKRectI area)
    {
        foreach (OcrWord word in WordsInside(words, area))
        {
            string text = Normalize(word.Text);
            if (text.Length >= 2 && !IsPrinted(word.Text))
                return true;
        }
        return false;
    }

    // Basılı yazı ve çizgiler dışındaki koyu piksellerle alanın dolu olup olmadığına bakma
    private bool IsFilled(SKBitmap image, SKRectI area, List<OcrWord> words)
    {
        int width = area.Width;
        int height = area.Height;
        if (width <= 0 || height <= 0)
            return false;

        bool[,] ink = new bool[width, height];
        for (int x = 0; x < width; x++)
        {
            for (int y = 0; y < height; y++)
            {
                SKColor color = image.GetPixel(area.Left + x, area.Top + y);
                // PDF görüntüsünde arka plan şeffaf gelebilir, şeffaf piksel mürekkep değildir
                ink[x, y] = color.Alpha > 128 && (color.Red + color.Green + color.Blue) / 3 < 140;
            }
        }

        // Basılı kelimelerin piksellerini sayma dışında bırakma (alana kısmen taşanlar dahil)
        foreach (OcrWord word in words)
        {
            bool touchesArea = word.Right >= area.Left && word.Left <= area.Right &&
                               word.Bottom >= area.Top && word.Top <= area.Bottom;
            if (!touchesArea)
                continue;
            if (!IsPrinted(word.Text))
                continue;
            for (int x = word.Left - 3; x <= word.Right + 3; x++)
            {
                for (int y = word.Top - 3; y <= word.Bottom + 3; y++)
                {
                    int localX = x - area.Left;
                    int localY = y - area.Top;
                    if (localX >= 0 && localX < width && localY >= 0 && localY < height)
                        ink[localX, localY] = false;
                }
            }
        }

        RemoveLongLines(ink, width, height, Math.Max(25, image.Width / 40));

        int inkCount = 0;
        foreach (bool pixel in ink)
        {
            if (pixel)
                inkCount++;
        }
        return inkCount > width * height * FilledInkRatio;
    }

    // Uzun düz çizgiler tablo kenarıdır, bunları mürekkep saymama
    private static void RemoveLongLines(bool[,] ink, int width, int height, int minLength)
    {
        bool[,] line = new bool[width, height];
        for (int y = 0; y < height; y++)
        {
            int start = 0;
            for (int x = 0; x <= width; x++)
            {
                if (x < width && ink[x, y])
                    continue;
                if (x - start >= minLength)
                    for (int i = start; i < x; i++) line[i, y] = true;
                start = x + 1;
            }
        }
        for (int x = 0; x < width; x++)
        {
            int start = 0;
            for (int y = 0; y <= height; y++)
            {
                if (y < height && ink[x, y])
                    continue;
                if (y - start >= minLength)
                    for (int i = start; i < y; i++) line[x, i] = true;
                start = y + 1;
            }
        }

        // Çizginin hemen yanındaki kenar yumuşatma piksellerini de temizleme
        for (int x = 0; x < width; x++)
        {
            for (int y = 0; y < height; y++)
            {
                if (!line[x, y])
                    continue;
                for (int dx = -2; dx <= 2; dx++)
                {
                    for (int dy = -2; dy <= 2; dy++)
                    {
                        int nx = x + dx;
                        int ny = y + dy;
                        if (nx >= 0 && nx < width && ny >= 0 && ny < height)
                            ink[nx, ny] = false;
                    }
                }
            }
        }
    }

    // Aynı satırda yan yana duran iki kelimeden oluşan başlığı bulma (ör. "ÖĞRENCİNİN ONAYI")
    private static OcrWord? FindHeading(List<OcrWord> words, string first, string second)
    {
        foreach (OcrWord word in words)
        {
            if (Normalize(word.Text) != first)
                continue;
            foreach (OcrWord next in words)
            {
                if (Normalize(next.Text) == second && next.Left > word.Left &&
                    Math.Abs(next.Top - word.Top) < word.Height)
                    return word;
            }
        }
        return null;
    }

    // Merkezi verilen alanın içinde kalan kelimeleri döndürme
    private static List<OcrWord> WordsInside(List<OcrWord> words, SKRectI area)
    {
        List<OcrWord> inside = new List<OcrWord>();
        foreach (OcrWord word in words)
        {
            int centerX = (word.Left + word.Right) / 2;
            int centerY = (word.Top + word.Bottom) / 2;
            if (area.Contains(centerX, centerY))
                inside.Add(word);
        }
        return inside;
    }

    // Kelime onay kutusunda önceden basılı bir kelime mi
    private bool IsPrinted(string text)
    {
        // Harf içermeyen OCR sonucu (ör. imza için "**") basılı yazı değildir
        string normalized = Normalize(text);
        if (normalized.Length == 0)
            return false;
        if (printedWords.Contains(normalized))
            return true;

        // Son iki harfi dışında basılı kelimeyle aynıysa basılı sayma (ör. "sıfatıma")
        if (normalized.Length >= 6)
        {
            string start = normalized.Substring(0, normalized.Length - 2);
            foreach (string printed in printedWords)
            {
                if (printed.StartsWith(start))
                    return true;
            }
        }

        // OCR bazen basılı kelimeyi ikiye böler (ör. "fiilde" → "fiil" "de")
        if (normalized.Length >= 4)
        {
            foreach (string printed in printedWords)
            {
                if (printed.Contains(normalized))
                    return true;
            }
        }
        return false;
    }

    // Kelimeyi büyük harfe çevirip harf dışındaki karakterleri atma
    private static string Normalize(string text)
    {
        string upper = text.ToUpper(TurkishCulture);
        return string.Concat(upper.Where(char.IsLetter));
    }
}

// Onay ve imza alanı kontrolünün sonucu, null "kontrol edilemedi" demektir
public class ApprovalAreaResult
{
    public bool? StudentApprovalFilled { get; set; }
    public bool? AdvisorApprovalFilled { get; set; }
    public bool? EmployerSignaturePresent { get; set; }
    public bool? EmployerStampPresent { get; set; }
}
