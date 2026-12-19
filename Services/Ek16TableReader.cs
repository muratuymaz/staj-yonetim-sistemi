using System.Globalization;
using System.Text.RegularExpressions;
using SkiaSharp;

namespace StajYonetimSistemi.Services;

// Azure tablo hücrelerini Ek-16 için "BAŞLIK: değer" satırlarına çevirme
public static class Ek16TableReader
{
    // Öğrenci bölümündeki başlıkları ve çıktı adlarını tanımlama
    private static readonly Dictionary<string, string> StudentLabels = new Dictionary<string, string>
    {
        { "ADI SOYADI", "ADI SOYADI" },
        { "BÖLÜMÜ", "BÖLÜMÜ" },
        { "DOĞUM TARİHİ", "DOĞUM TARİHİ" },
        { "ÖĞRETİM YILI", "ÖĞRETİM YILI" },
        { "ÖĞRENCİ NUMARASI", "ÖĞRENCİ NUMARASI" },
        { "E-POSTA ADRESİ/TELEFON NO", "E-POSTA ADRESİ/TELEFON NO" },
        { "İKAMETGÂH ADRESİ", "İKAMETGÂH ADRESİ" },
        { "İKAMETGAH ADRESİ", "İKAMETGÂH ADRESİ" }
    };

    // Staj yapılan yer bölümündeki başlıkları tanımlama
    private static readonly Dictionary<string, string> WorkplaceLabels = new Dictionary<string, string>
    {
        { "HİZMET ALANI", "HİZMET ALANI" },
        { "STAJ BAŞLAMA TARİHİ", "STAJ BAŞLAMA TARİHİ" },
        { "STAJ BİTİŞ TARİHİ", "STAJ BİTİŞ TARİHİ" },
        { "STAJ GÜN SAYISI", "STAJ GÜN SAYISI" },
        { "TELEFON NO", "TELEFON NO" },
        { "FAKS NO", "FAKS NO" },
        { "FAX NO", "FAKS NO" },
        { "E-POSTA ADRESİ", "E-POSTA ADRESİ" },
        { "WEB ADRESİ", "WEB ADRESİ" },
        { "ÇALIŞAN SAYISI", "ÇALIŞAN SAYISI" },
        { "MÜHENDİS SAYISI", "MÜHENDİS SAYISI" },
        { "ADRES BİLGİSİ", "ADRES BİLGİSİ" }
    };

    // Uzun başlıkların yalnızca başını karşılaştırma
    private static readonly string[] WorkplaceLabelStarts =
    {
        "YURTDIŞI STAJIMI", "HAFTA SONU", "ÜCRET ALIYOR"
    };

    // İşveren veya yetkilinin bölümündeki başlıkları tanımlama
    private static readonly Dictionary<string, string> EmployerLabels = new Dictionary<string, string>
    {
        { "E-POSTA ADRESİ", "E-POSTA ADRESİ" },
        { "TELEFON NO", "TELEFON NO" }
    };

    private static readonly CultureInfo TurkishCulture = CultureInfo.GetCultureInfo("tr-TR");

    // Mürekkep olup yazısı okunamayan hücre için işaret tanımlama
    public const string UnreadableInkMarker = "OKUNAMAYAN YAZI";

    // Hücreleri tablo, satır ve sütun sırasıyla okuyup başlıkları sağındaki değerle eşleme
    public static string? Read(byte[] imageBytes, List<OcrTableCell> cells)
    {
        if (cells.Count == 0)
        {
            return null;
        }

        using SKBitmap? image = SKBitmap.Decode(imageBytes);
        List<string> output = new List<string>();
        bool inWorkplace = false;
        bool inEmployer = false;

        foreach (OcrTableCell cell in cells.OrderBy(item => item.Table).ThenBy(item => item.Row).ThenBy(item => item.Column))
        {
            string label = NormalizeLabel(CleanText(cell.Text));
            string? canonical;

            // İlk "ADI" hücresini işyeri, "ADI SOYADI" hücresini işveren bölümü sayma
            if (label == "ADI" && !inWorkplace)
            {
                inWorkplace = true;
                output.Add("SAĞLIK YARDIM STATÜSÜ");
                output.Add("STAJ YAPILAN YERİN");
                canonical = "ADI";
            }
            else if (label == "ADI SOYADI" && inWorkplace)
            {
                inEmployer = true;
                output.Add("İŞVEREN VEYA YETKİLİNİN");
                canonical = "ADI SOYADI";
            }
            else if (!inWorkplace)
            {
                canonical = FindStudentLabel(label);
            }
            else if (!inEmployer)
            {
                canonical = FindWorkplaceLabel(label);
            }
            else
            {
                canonical = FindEmployerLabel(label);
            }

            if (canonical == null)
            {
                continue;
            }

            OcrTableCell? valueCell = FindValueCell(cells, cell);
            string value = valueCell == null ? "" : CleanText(valueCell.Text);
            // Yazı bulunamayan ama mürekkep olan hücreye işaret koyma
            if (value.Length == 0 && valueCell != null && image != null && HasInk(image, valueCell))
            {
                value = UnreadableInkMarker;
            }
            output.Add(canonical + ": " + value);
        }

        // Belge düzeni yeterince tanınmadıysa yanlış eşleme üretmemek için sonuç vermeme
        if (!inWorkplace || !inEmployer || output.Count < 18)
        {
            return null;
        }
        return string.Join(Environment.NewLine, output);
    }

    // Aynı tablo ve satırda, başlığın hemen sağındaki sütunda duran hücreyi bulma
    private static OcrTableCell? FindValueCell(List<OcrTableCell> cells, OcrTableCell labelCell)
    {
        int nextColumn = labelCell.Column + labelCell.ColumnSpan;
        foreach (OcrTableCell cell in cells)
        {
            if (cell.Table == labelCell.Table && cell.Row == labelCell.Row && cell.Column == nextColumn)
            {
                return cell;
            }
        }
        return null;
    }

    // Hücre metnindeki işaret kutusu etiketlerini atıp alt satıra taşan değeri birleştirme
    private static string CleanText(string text)
    {
        string cleaned = text.Replace(":selected:", "").Replace(":unselected:", "");
        string result = "";
        foreach (string part in cleaned.Split('\n'))
        {
            string line = part.Trim();
            if (line.Length == 0)
            {
                continue;
            }
            if (result.Length == 0)
            {
                result = line;
            }
            // "staj@ornek-" + "bilisim.invalid" gibi satır sonunda bölünmüş adresi boşluksuz birleştirme
            else if ((result.EndsWith('-') && char.IsLower(line[0])) || IsSplitAddress(result, line))
            {
                result += line;
            }
            else
            {
                result += " " + line;
            }
        }
        return result;
    }

    // Değer hücresinin kenarlarından içeride mürekkep olup olmadığına bakma
    private static bool HasInk(SKBitmap image, OcrTableCell cell)
    {
        int left = Math.Max(0, cell.Left + 5);
        int top = Math.Max(0, cell.Top + 5);
        int right = Math.Min(image.Width, cell.Right - 5);
        int bottom = Math.Min(image.Height, cell.Bottom - 5);
        if (right <= left || bottom <= top)
        {
            return false;
        }

        int inkCount = 0;
        for (int x = left; x < right; x++)
        {
            for (int y = top; y < bottom; y++)
            {
                // Mavi kalem de mürekkep sayılsın diye üç rengin ortalamasına bakma
                SKColor color = image.GetPixel(x, y);
                if (color.Alpha > 128 && (color.Red + color.Green + color.Blue) / 3 < 140)
                {
                    inkCount++;
                }
            }
        }

        // Küçük lekeleri yazı saymamak için en az binde 5 ve 15 piksel mürekkep arama
        int area = (right - left) * (bottom - top);
        return inkCount >= 15 && inkCount > area * 0.005;
    }

    // Satır sonunun bölünmüş e-posta veya web adresi olup olmadığına bakma
    private static bool IsSplitAddress(string textSoFar, string nextWord)
    {
        if (nextWord.Length == 0 || !char.IsLower(nextWord[0]))
            return false;

        string lastWord = textSoFar.Substring(textSoFar.LastIndexOf(' ') + 1);
        return lastWord.Contains('@') ||
               lastWord.StartsWith("www", StringComparison.OrdinalIgnoreCase) ||
               Regex.IsMatch(lastWord, @"\.\p{Ll}+$");
    }

    // Başlığı büyük harfe çevirip "Å" hatasını, sondaki noktayı ve İ/I farkını düzeltme
    private static string NormalizeLabel(string text)
    {
        string label = text.ToUpper(TurkishCulture).Replace('Å', 'Â').Replace('İ', 'I');
        label = Regex.Replace(label, @"\s*-\s*", "-");
        label = Regex.Replace(label, @"\s*/\s*", "/");
        return label.TrimEnd('.', ':', ' ');
    }

    // Öğrenci bölümündeki başlığı tanıma
    private static string? FindStudentLabel(string label)
    {
        // OCR "/" işaretini atlayabildiği için iki kelimenin geçmesine bakma
        if (label.Contains(Fold("E-POSTA")) && label.Contains(Fold("TELEFON")))
        {
            return "E-POSTA ADRESİ/TELEFON NO";
        }
        if (label.Contains(Fold("KİMLİK NO")) && label.Contains(Fold("UYRUĞU")))
        {
            return "T.C. KİMLİK NO/UYRUĞU";
        }
        if (label.StartsWith(Fold("DAHA ÖNCE YAPTIĞI STAJ GÜN SAYISI")))
        {
            return "DAHA ÖNCE YAPTIĞI STAJ GÜN SAYISI";
        }
        if (FindKey(StudentLabels, label) != null)
        {
            return StudentLabels[FindKey(StudentLabels, label)!];
        }
        return null;
    }

    // Staj yapılan yer bölümündeki başlığı tanıma
    private static string? FindWorkplaceLabel(string label)
    {
        // Eski ve yeni şablondaki yurt dışı staj başlığını birlikte tanıma
        if (label.StartsWith(Fold("YURTDIŞI STAJ")))
        {
            return "YURTDIŞI STAJIMI";
        }
        foreach (string start in WorkplaceLabelStarts)
        {
            if (label.StartsWith(Fold(start)))
            {
                return start;
            }
        }
        if (FindKey(WorkplaceLabels, label) != null)
        {
            return WorkplaceLabels[FindKey(WorkplaceLabels, label)!];
        }
        return null;
    }

    // İşveren kısmının doluluğu için işveren bölümündeki başlığı tanıma
    private static string? FindEmployerLabel(string label)
    {
        if (label.StartsWith(Fold("GÖREV")))
        {
            return "GÖREV/UNVANI";
        }
        if (FindKey(EmployerLabels, label) != null)
        {
            return EmployerLabels[FindKey(EmployerLabels, label)!];
        }
        return null;
    }

    // Karşılaştırmada İ ile I'yı aynı saymak için İ harflerini I yapma
    private static string Fold(string text)
    {
        return text.Replace('İ', 'I');
    }

    // Sözlükte İ/I farkını yok sayarak başlığa karşılık gelen anahtarı bulma
    private static string? FindKey(Dictionary<string, string> labels, string label)
    {
        foreach (string key in labels.Keys)
        {
            if (Fold(key) == label)
            {
                return key;
            }
        }
        return null;
    }
}

// Azure'un bulduğu bir tablo hücresinin yerini ve metnini tutma
public class OcrTableCell
{
    public int Table { get; set; }
    public int Row { get; set; }
    public int Column { get; set; }
    public int ColumnSpan { get; set; } = 1;
    public string Text { get; set; } = "";
    public int Left { get; set; }
    public int Top { get; set; }
    public int Right { get; set; }
    public int Bottom { get; set; }
}
