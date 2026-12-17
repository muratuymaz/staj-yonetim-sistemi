using System.Globalization;
using System.Text.RegularExpressions;
using Google.Cloud.Vision.V1;
using SkiaSharp;

namespace StajYonetimSistemi.Services;

// OCR kelimelerini görüntüdeki tablo hücrelerine yerleştirip Ek-16 alanlarını "BAŞLIK: değer" satırlarına çevirme
public static class Ek16TableReader
{
    // Öğrenci bölümündeki başlıklar ve çıktıda kullanılacak adları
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

    // Staj yapılan yer bölümündeki başlıklar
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

    // Uzun açıklamalı başlıkların yalnızca başını karşılaştırma (ör. "HAFTA SONU ÇALIŞILIYOR MU?")
    private static readonly string[] WorkplaceLabelStarts =
    {
        "YURTDIŞI STAJIMI", "HAFTA SONU", "ÜCRET ALIYOR"
    };

    // İşveren veya yetkilinin bölümündeki başlıklar
    private static readonly Dictionary<string, string> EmployerLabels = new Dictionary<string, string>
    {
        { "E-POSTA ADRESİ", "E-POSTA ADRESİ" },
        { "TELEFON NO", "TELEFON NO" }
    };

    private static readonly CultureInfo TurkishCulture = CultureInfo.GetCultureInfo("tr-TR");

    // OCR'ın yazı bulamadığı ama içinde mürekkep olan hücreye yazılan işaret
    // Extractor bu işareti görünce alanı "belgede boş" değil "okunamadı" sayar
    public const string UnreadableInkMarker = "OKUNAMAYAN YAZI";

    // Görüntüde bulunan yatay veya dikey bir tablo çizgisini tutma
    private class TableLine
    {
        public int Position { get; set; }
        public int Start { get; set; }
        public int End { get; set; }

        public TableLine(int position, int start, int end)
        {
            Position = position;
            Start = start;
            End = end;
        }
    }

    // Dört çizgiyle çevrili bir tablo hücresini ve içindeki kelimeleri tutma
    private class TableCell
    {
        public int Left { get; set; }
        public int Right { get; set; }
        public int Top { get; set; }
        public int Bottom { get; set; }
        public List<OcrWord> Words { get; set; } = new List<OcrWord>();
        public string Text { get; set; } = "";
    }

    // Tabloyu okuyup alanları satır satır döndürme, belge düzeni tanınmazsa null döndürme
    public static string? Read(byte[] imageBytes, TextAnnotation annotation)
    {
        using SKBitmap? image = SKBitmap.Decode(imageBytes);
        if (image == null || annotation == null || annotation.Pages.Count != 1)
        {
            return null;
        }
        if (image.Width < 768 || image.Height < 768 || (long)image.Width * image.Height > 20000000)
        {
            return null;
        }

        List<OcrWord> words = OcrWord.ReadWords(annotation.Pages[0]);
        List<TableLine> horizontalLines = RemoveLinesThroughText(FindHorizontalLines(image), words);
        List<TableLine> verticalLines = FindVerticalLines(image);
        List<TableCell> cells = PlaceWordsInCells(words, horizontalLines, verticalLines);
        foreach (TableCell cell in cells)
        {
            cell.Text = ReadCellText(cell);
        }

        return CreateOutput(cells, image, verticalLines);
    }

    // Pikselin tablo çizgisine ait olabilecek kadar koyu olup olmadığını kontrol etme
    // Ekran görüntüsü ve düşük çözünürlüklü görsellerde ince çizgiler açık gri olabildiği için eşik yüksek tutulur
    private static bool IsDark(SKBitmap image, int x, int y)
    {
        SKColor color = image.GetPixel(x, y);
        return color.Alpha > 128 && color.Red < 215 && color.Green < 215 && color.Blue < 215;
    }

    // Düşük çözünürlükte ince çizgi iki piksele yayılabildiği için yanındaki pikselle birlikte bakma
    private static bool IsLineDark(SKBitmap image, int x, int y, bool vertical)
    {
        if (IsDark(image, x, y))
            return true;
        if (vertical)
            return x + 1 < image.Width && IsDark(image, x + 1, y);
        return y + 1 < image.Height && IsDark(image, x, y + 1);
    }

    // Her satırda sayfa genişliğinin yaklaşık %5'inden uzun koyu çizgileri bulma
    private static List<TableLine> FindHorizontalLines(SKBitmap image)
    {
        List<TableLine> lines = new List<TableLine>();
        for (int y = 0; y < image.Height; y++)
        {
            int start = -1;
            int gaps = 0;
            for (int x = 0; x < image.Width; x++)
            {
                if (IsLineDark(image, x, y, false))
                {
                    if (start < 0)
                    {
                        start = x;
                    }
                    gaps = 0;
                }
                else if (start >= 0)
                {
                    // İki piksele kadar boşluğu çizginin kopmuş kısmı sayma
                    gaps++;
                    if (gaps > 2)
                    {
                        int end = x - gaps;
                        if (end - start > image.Width * 0.055)
                        {
                            lines.Add(new TableLine(y, start, end));
                        }
                        start = -1;
                        gaps = 0;
                    }
                }
            }
        }
        return lines;
    }

    // Yazının içinden geçen yatay "çizgileri" eleme
    // Büyük puntolu yazıda harflerin alt çıkıntıları yan yana gelince çizgi gibi görünebilir, gerçek tablo çizgisi yazının üstünden geçmez
    private static List<TableLine> RemoveLinesThroughText(List<TableLine> lines, List<OcrWord> words)
    {
        List<TableLine> tableLines = new List<TableLine>();
        foreach (TableLine line in lines)
        {
            int coveredLength = 0;
            foreach (OcrWord word in words)
            {
                bool crossesWord = line.Position > word.Top && line.Position < word.Bottom;
                int overlap = Math.Min(line.End, word.Right) - Math.Max(line.Start, word.Left);
                if (crossesWord && overlap > 0)
                {
                    coveredLength += overlap;
                }
            }

            if (coveredLength * 2 < line.End - line.Start)
            {
                tableLines.Add(line);
            }
        }
        return tableLines;
    }

    // Her sütunda sayfa yüksekliğinin yaklaşık %1'inden uzun koyu çizgileri bulma
    private static List<TableLine> FindVerticalLines(SKBitmap image)
    {
        List<TableLine> lines = new List<TableLine>();
        for (int x = 0; x < image.Width; x++)
        {
            int start = -1;
            int gaps = 0;
            for (int y = 0; y < image.Height; y++)
            {
                if (IsLineDark(image, x, y, true))
                {
                    if (start < 0)
                    {
                        start = y;
                    }
                    gaps = 0;
                }
                else if (start >= 0)
                {
                    gaps++;
                    if (gaps > 2)
                    {
                        int end = y - gaps;
                        if (end - start > image.Height * 0.012)
                        {
                            lines.Add(new TableLine(x, start, end));
                        }
                        start = -1;
                        gaps = 0;
                    }
                }
            }
        }
        return lines;
    }

    // Her kelimeyi üstündeki, altındaki, solundaki ve sağındaki en yakın çizgilerle çevrili hücreye koyma
    private static List<TableCell> PlaceWordsInCells(List<OcrWord> words, List<TableLine> horizontalLines,
        List<TableLine> verticalLines)
    {
        List<TableCell> cells = new List<TableCell>();
        foreach (OcrWord word in words)
        {
            int centerX = (word.Left + word.Right) / 2;

            // İki yana yaslı metinde satır sonundaki kelime sağdaki hücre çizgisine birkaç piksel değebilir
            int touch = 4;

            TableLine? top = null;
            TableLine? bottom = null;
            foreach (TableLine line in horizontalLines)
            {
                if (line.Start > centerX || line.End < centerX)
                {
                    continue;
                }
                if (line.Position < word.Top && (top == null || line.Position > top.Position))
                {
                    top = line;
                }
                if (line.Position > word.Bottom && (bottom == null || line.Position < bottom.Position))
                {
                    bottom = line;
                }
            }
            if (top == null || bottom == null)
            {
                continue;
            }

            // Hücre kenarını hücrenin üstünden altına uzanan çizgilerden seçme, el yazısındaki kısa çizgileri kenar saymama
            int coverTop = top.Position + 4;
            int coverBottom = bottom.Position - 4;
            TableLine? left = null;
            TableLine? right = null;
            foreach (TableLine line in verticalLines)
            {
                if (line.Start > coverTop || line.End < coverBottom)
                {
                    continue;
                }
                if (line.Position < word.Left && (left == null || line.Position > left.Position))
                {
                    left = line;
                }
                if (line.Position > word.Right - touch && (right == null || line.Position < right.Position))
                {
                    right = line;
                }
            }
            if (left == null || right == null)
            {
                continue;
            }

            TableCell cell = FindOrAddCell(cells, left.Position, right.Position, top.Position, bottom.Position);
            cell.Words.Add(word);
        }
        return cells;
    }

    // Kenarları birkaç piksel farklı bulunan aynı hücreyi tek hücre sayma
    private static TableCell FindOrAddCell(List<TableCell> cells, int left, int right, int top, int bottom)
    {
        foreach (TableCell cell in cells)
        {
            if (Math.Abs(cell.Left - left) <= 4 && Math.Abs(cell.Right - right) <= 4 &&
                Math.Abs(cell.Top - top) <= 4 && Math.Abs(cell.Bottom - bottom) <= 4)
            {
                return cell;
            }
        }

        TableCell newCell = new TableCell { Left = left, Right = right, Top = top, Bottom = bottom };
        cells.Add(newCell);
        return newCell;
    }

    // Hücredeki kelimeleri satır satır, soldan sağa birleştirme
    private static string ReadCellText(TableCell cell)
    {
        string value = "";
        foreach (List<OcrWord> row in OcrWord.GroupIntoRows(cell.Words, 4))
        {
            List<OcrWord> words = row.OrderBy(item => item.Left).ToList();
            for (int index = 0; index < words.Count; index++)
            {
                if (value == "")
                {
                    value = words[index].Text;
                }
                else if (index == 0 && IsSplitAddress(value, words[index].Text))
                {
                    // Önceki satır bir e-posta/web adresinin ortasında bittiyse boşluksuz devam etme
                    value += words[index].Text;
                }
                else
                {
                    value += " " + words[index].Text;
                }
            }
        }

        // E-posta ve web adreslerinde OCR'ın "@" ve "." çevresine koyduğu boşlukları silme
        value = Regex.Replace(value, @"\s*([@.])\s*", "$1");
        return value.Trim();
    }

    // Başlık hücrelerini tanıyıp her başlığı sağındaki değer hücresiyle "BAŞLIK: değer" olarak yazma
    private static string? CreateOutput(List<TableCell> cells, SKBitmap image, List<TableLine> verticalLines)
    {
        List<string> output = new List<string>();
        bool inWorkplace = false;
        bool inEmployer = false;

        foreach (TableCell cell in cells.OrderBy(item => item.Top).ThenBy(item => item.Left))
        {
            string label = NormalizeLabel(cell.Text);
            string? canonical;

            // İlk "ADI" hücresini staj yapılan yer, sonraki "ADI SOYADI" hücresini işveren bölümünün başı sayma
            if ((label == "ADI" || label == "ADİ") && !inWorkplace)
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

            TableCell? valueCell = FindValueCell(cells, cell);
            string value = "";
            if (valueCell != null)
            {
                value = valueCell.Text;
            }
            else if (HasInkRightOf(image, cell, verticalLines))
            {
                // OCR yazı bulamadı ama hücre boş değil, alanı "boş" saymamak için işaret koyma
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

    // Satır sonu bir e-posta ya da web adresinin ortası mı (ör. "info@firma.c" + "om")
    // Sonraki satır küçük harfle başlamalı, böylece "Mah." + "Atatürk" gibi normal kelimeler birleşmez
    private static bool IsSplitAddress(string textSoFar, string nextWord)
    {
        if (nextWord.Length == 0 || !char.IsLower(nextWord[0]))
            return false;

        string lastWord = textSoFar.Substring(textSoFar.LastIndexOf(' ') + 1);
        return lastWord.Contains('@') ||
               lastWord.StartsWith("www", StringComparison.OrdinalIgnoreCase) ||
               Regex.IsMatch(lastWord, @"\.\p{Ll}+$");
    }

    // Başlığı büyük harfe çevirip tire ve eğik çizgi çevresindeki boşlukları silme
    // OCR'ın "Â" harfini "Å" okumasını ve sondaki noktayı (ör. "FAX NO.") düzeltme
    private static string NormalizeLabel(string text)
    {
        string label = text.ToUpper(TurkishCulture).Replace('Å', 'Â');
        label = Regex.Replace(label, @"\s*-\s*", "-");
        label = Regex.Replace(label, @"\s*/\s*", "/");
        return label.TrimEnd('.', ':', ' ');
    }

    // Öğrenci bölümündeki başlığı tanıma
    private static string? FindStudentLabel(string label)
    {
        // OCR "/" işaretini atlayabildiği için iki kelimenin geçmesi yeterli
        if (label.Contains("E-POSTA") && label.Contains("TELEFON"))
        {
            return "E-POSTA ADRESİ/TELEFON NO";
        }
        if (label.Contains("KİMLİK NO") && label.Contains("UYRUĞU"))
        {
            return "T.C. KİMLİK NO/UYRUĞU";
        }
        if (label.StartsWith("DAHA ÖNCE YAPTIĞI STAJ GÜN SAYISI"))
        {
            return "DAHA ÖNCE YAPTIĞI STAJ GÜN SAYISI";
        }
        if (StudentLabels.ContainsKey(label))
        {
            return StudentLabels[label];
        }
        return null;
    }

    // Staj yapılan yer bölümündeki başlığı tanıma
    private static string? FindWorkplaceLabel(string label)
    {
        // Eski şablonda "Yurtdışı Stajım?", yenisinde "Yurtdışı Stajımı?" yazar
        if (label.StartsWith("YURTDIŞI STAJ"))
        {
            return "YURTDIŞI STAJIMI";
        }
        foreach (string start in WorkplaceLabelStarts)
        {
            if (label.StartsWith(start))
            {
                return start;
            }
        }
        if (WorkplaceLabels.ContainsKey(label))
        {
            return WorkplaceLabels[label];
        }
        return null;
    }

    // İşveren bölümündeki başlığı tanıma, "işveren kısmı tamamen dolu mu" kontrolü için gerekli
    private static string? FindEmployerLabel(string label)
    {
        if (label.StartsWith("GÖREV"))
        {
            return "GÖREV/UNVANI";
        }
        if (EmployerLabels.ContainsKey(label))
        {
            return EmployerLabels[label];
        }
        return null;
    }

    // Başlık hücresinin sağındaki değer hücresinde mürekkep olup olmadığını kontrol etme
    // Hücrenin sağ kenarı, satırı boydan boya kesen bir sonraki dikey çizgidir
    private static bool HasInkRightOf(SKBitmap image, TableCell labelCell, List<TableLine> verticalLines)
    {
        int right = -1;
        foreach (TableLine line in verticalLines)
        {
            bool coversRow = line.Start <= labelCell.Top + 4 && line.End >= labelCell.Bottom - 4;
            if (coversRow && line.Position > labelCell.Right + 2 && (right == -1 || line.Position < right))
            {
                right = line.Position;
            }
        }
        if (right == -1)
        {
            return false;
        }

        // Hücre kenarlarındaki çizgileri saymamak için her kenardan biraz içeride kalma
        int left = labelCell.Right + 5;
        int top = labelCell.Top + 5;
        int bottom = labelCell.Bottom - 5;
        right = right - 5;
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

        // Küçük lekeleri yazı saymamak için alanın en az binde 5'i ve en az 15 piksel mürekkep olmalı
        int area = (right - left) * (bottom - top);
        return inkCount >= 15 && inkCount > area * 0.005;
    }

    // Başlık hücresinin hemen sağında, aynı satırda duran değer hücresini bulma
    private static TableCell? FindValueCell(List<TableCell> cells, TableCell labelCell)
    {
        TableCell? valueCell = null;
        foreach (TableCell cell in cells)
        {
            bool sameRow = Math.Abs(cell.Top - labelCell.Top) <= 3 && Math.Abs(cell.Bottom - labelCell.Bottom) <= 3;
            bool rightNext = cell.Left >= labelCell.Right && cell.Left - labelCell.Right <= 6;
            if (sameRow && rightNext && (valueCell == null || cell.Left < valueCell.Left))
            {
                valueCell = cell;
            }
        }
        return valueCell;
    }
}
