using System.Globalization;
using SkiaSharp;

namespace StajYonetimSistemi.Services;

// Ek-16'da onay alanlarının boşluğunu ve işveren imza/kaşesini kontrol etme
public class ApprovalAreaChecker
{
    // Onay kutularında ve imza alanında basılı olan kelimeleri tanımlama
    private const string PrintedText =
        "Belge üzerindeki bilgilerin doğru olduğunu bildirir staj yapacağım firmanın iş yeri " +
        "kurallarına uyacağımı öğrencilik sıfatına yakışmayan hiçbir eylem ve fiilde " +
        "bulunmayacağıma üniversitem ve fakültem adına iyi bir çalışma sergileyeceğimi arz ederim " +
        "Tarih İmza Adı Soyadı Kaşe";

    // Alanı dolu saymak için en az mürekkep oranını binde 2 belirleme
    private const double FilledInkRatio = 0.002;

    // Kaşe saymak için en az renkli mürekkep oranını %4,5 belirleme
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
    public ApprovalAreaResult Check(byte[] imageBytes, List<OcrWord> words)
    {
        ApprovalAreaResult result = new ApprovalAreaResult();
        using SKBitmap? image = SKBitmap.Decode(imageBytes);
        if (image == null)
            return result;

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
        // Bazı şablonlarda "Adı:" başlığa yakın olduğu için kutuyu hemen alttan başlatma
        int top = Math.Max(studentHeading.Bottom, advisorHeading.Bottom) + 2;

        // Kutuların altını "ÖNEMLİ NOT" yazısından, bulunamazsa sayfanın bir bölümünden alma
        OcrWord? note = words
            .Where(word => Normalize(word.Text) == "ÖNEMLI" && word.Top > top)
            .OrderBy(word => word.Top)
            .FirstOrDefault();
        int bottom = note != null
            ? note.Top - note.Height / 2
            : Math.Min(image.Height - 1, top + image.Height / 8);

        // Kutunun son "Tarih/İmza" satırının altındaki notları ölçmeme
        List<OcrWord> lastRow = words
            .Where(word => (Normalize(word.Text) == "TARIH" || Normalize(word.Text) == "IMZA") &&
                           word.Top > top && word.Top < bottom)
            .ToList();
        if (lastRow.Count > 0)
        {
            OcrWord lowest = lastRow.OrderByDescending(word => word.Bottom).First();
            bottom = Math.Min(bottom, lowest.Bottom + lowest.Height);
        }

        // Danışman kutusunu sağdaki "Adı:" yazısının biraz solundan başlatma
        OcrWord? advisorName = words
            .Where(word => Normalize(word.Text) == "ADI" && word.Top > top && word.Top < bottom &&
                           word.Left > image.Width * 0.35)
            .OrderBy(word => word.Top)
            .FirstOrDefault();
        if (advisorName == null || bottom <= top)
            return;

        int split = advisorName.Left - advisorName.Height;

        // Fotoğrafta eğik kalan kutu kenarlarını mürekkep saymamak için kenarlardan içeride ölçme
        int inset = Math.Max(6, image.Width / 150);
        int inkTop = top + studentHeading.Height / 2 + inset;
        SKRectI studentArea = new SKRectI(pageLeft + inset, inkTop, split - inset, bottom - inset);
        SKRectI advisorArea = new SKRectI(split + inset, inkTop, pageRight - inset, bottom - inset);
        if (studentArea.Width <= 0 || studentArea.Height <= 0 || advisorArea.Width <= 0 || advisorArea.Height <= 0)
            return;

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

        // İmza hücresini "Görev / Unvanı" satırından öğrenci onayı başlığına kadar alma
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
        // Mavi imza alanın %3'ünü kapladığı için renkli kaşe eşiğini %4,5 seçme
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

        // Gri veya gölgeli fotoğrafta koyu sınırını kutunun kendi kağıt rengine göre düşürme
        int darkLimit = Math.Min(140, (int)(PaperBrightness(image, area) * 0.65));

        bool[,] ink = new bool[width, height];
        for (int x = 0; x < width; x++)
        {
            for (int y = 0; y < height; y++)
            {
                SKColor color = image.GetPixel(area.Left + x, area.Top + y);
                // PDF görüntüsündeki şeffaf pikselleri mürekkep saymama
                ink[x, y] = color.Alpha > 128 && (color.Red + color.Green + color.Blue) / 3 < darkLimit;
            }
        }

        // Basılı kelimelerin piksellerini sayma dışında bırakma (alana kısmen taşanlar dahil)
        foreach (OcrWord word in words)
        {
            bool touchesArea = word.Right >= area.Left && word.Left <= area.Right &&
                               word.Bottom >= area.Top && word.Top <= area.Bottom;
            if (!touchesArea)
                continue;
            // OCR'ın ayrı okuduğu ":" ve "," gibi basılı noktalama işaretlerini de maskeleme
            if (!IsPrinted(word.Text) && !IsPunctuation(word.Text))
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

    // Kutudaki kağıdın parlaklığını en parlak piksellerden bulma
    private static int PaperBrightness(SKBitmap image, SKRectI area)
    {
        List<int> values = new List<int>();
        for (int x = area.Left; x < area.Right; x += 3)
        {
            for (int y = area.Top; y < area.Bottom; y += 3)
            {
                SKColor color = image.GetPixel(x, y);
                values.Add((color.Red + color.Green + color.Blue) / 3);
            }
        }
        if (values.Count == 0)
            return 255;
        values.Sort();
        return values[(int)(values.Count * 0.9)];
    }

    // Kelimenin yalnızca basılı noktalama işaretinden oluşup oluşmadığına bakma
    private static bool IsPunctuation(string text)
    {
        return text.Length > 0 && text.Length <= 2 && text.All(character => ":,.;".Contains(character));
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
            if (Normalize(word.Text) != Normalize(first))
                continue;
            foreach (OcrWord next in words)
            {
                if (Normalize(next.Text) == Normalize(second) && next.Left > word.Left &&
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

    // Kelimenin onay kutusunda basılı bir kelime olup olmadığına bakma
    private bool IsPrinted(string text)
    {
        // Harf içermeyen OCR sonucunu (ör. imza için "**") basılı yazı saymama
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

        // OCR'ın ikiye böldüğü basılı kelimeyi de tanıma (ör. "fiil" "de")
        if (normalized.Length >= 4)
        {
            foreach (string printed in printedWords)
            {
                if (printed.Contains(normalized))
                    return true;
            }
        }

        // Tek harfi eksik, fazla veya farklı okunan basılı kelimeyi tanıma (ör. "filde")
        if (normalized.Length >= 5)
        {
            foreach (string printed in printedWords)
            {
                if (IsOneLetterAway(normalized, printed))
                    return true;
            }
        }
        return false;
    }

    // İki kelimenin en fazla bir harf farkla aynı olup olmadığına bakma
    private static bool IsOneLetterAway(string first, string second)
    {
        if (Math.Abs(first.Length - second.Length) > 1)
            return false;

        int i = 0;
        int j = 0;
        int differences = 0;
        while (i < first.Length && j < second.Length)
        {
            if (first[i] == second[j])
            {
                i++;
                j++;
                continue;
            }

            differences++;
            if (differences > 1)
                return false;

            // Uzun olan kelimede bir harf atlama, eşit uzunlukta ikisinde de ilerleme
            if (first.Length > second.Length)
                i++;
            else if (second.Length > first.Length)
                j++;
            else
            {
                i++;
                j++;
            }
        }
        return differences + (first.Length - i) + (second.Length - j) <= 1;
    }

    // Kelimeyi büyük harfe çevirip harf dışını atma, OCR hatası için İ ile I'yı eşitleme
    private static string Normalize(string text)
    {
        string upper = text.ToUpper(TurkishCulture).Replace('İ', 'I');
        return string.Concat(upper.Where(char.IsLetter));
    }
}

// Onay ve imza alanı kontrolünün sonucunu tutma, null kontrol edilemedi demek
public class ApprovalAreaResult
{
    public bool? StudentApprovalFilled { get; set; }
    public bool? AdvisorApprovalFilled { get; set; }
    public bool? EmployerSignaturePresent { get; set; }
    public bool? EmployerStampPresent { get; set; }
}
