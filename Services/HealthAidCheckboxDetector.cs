using System.Text.RegularExpressions;
using Google.Cloud.Vision.V1;
using SkiaSharp;

namespace StajYonetimSistemi.Services;

// Sağlık yardım statüsünde işaretlenen tek seçeneği (1-6) bulma, emin olunamazsa null döndürme
public static class HealthAidCheckboxDetector
{
    // OCR'ın boş kutu ve işaretli kutu olarak okuyabildiği karakterler
    private const string EmptyBoxes = "□☐0OoD";
    private const string CheckedBoxes = "☑☒✓✔✗✘XxV";

    // PDF metninde altı kutu da açıkça görünmeli ve yalnızca biri seçili olmalı
    public static int? DetectPdfSelection(string text)
    {
        MatchCollection boxes = Regex.Matches(text, @"(?<!\d)([1-6])\s*[-–.]\s*([☐□☑☒])");
        if (boxes.Count != 6)
            return null;

        int? selected = null;
        for (int index = 0; index < boxes.Count; index++)
        {
            if (int.Parse(boxes[index].Groups[1].Value) != index + 1)
                return null;

            if (CheckedBoxes.Contains(boxes[index].Groups[2].Value))
            {
                if (selected != null)
                    return null;
                selected = index + 1;
            }
        }
        return selected;
    }

    // Seçenek numarasını ve sayfadaki yerini tutma
    private class OptionLabel
    {
        public int Number { get; set; }
        public OcrWord Word { get; set; } = new OcrWord();
    }

    // Görüntüde bulunan kare bir kutuyu ve içinin ne kadar dolu olduğunu tutma
    private class CheckBox
    {
        public int X { get; set; }
        public int Y { get; set; }
        public int Size { get; set; }
        public double Fill { get; set; }
    }

    // OCR metnindeki "1-☐ 2-☑ 3-☐ ..." gibi kutu sembollerinden işaretli seçeneği bulma
    public static int? DetectFromText(string text)
    {
        Dictionary<int, bool> boxes = new Dictionary<int, bool>();
        foreach (Match match in Regex.Matches(text ?? "", @"(?<!\d)([1-6])\s*[-–.]\s*(\S)(?=\s|$)"))
        {
            int number = int.Parse(match.Groups[1].Value);
            char box = match.Groups[2].Value[0];

            bool isChecked;
            if (CheckedBoxes.Contains(box))
            {
                isChecked = true;
            }
            else if (EmptyBoxes.Contains(box))
            {
                isChecked = false;
            }
            else
            {
                // "1-Genel Sağlık..." gibi açıklama satırlarını atlama
                continue;
            }

            // Aynı numara iki kez kutu olarak okunduysa sonuca güvenmeme
            if (boxes.ContainsKey(number))
            {
                return null;
            }
            boxes[number] = isChecked;
        }

        // OCR boş kutulardan birini atlayabildiği için en az 5 kutu okunmuş olmalı
        // Daha az kutu okunduysa okunmayan kutu da işaretli olabileceğinden karar verilmez
        if (boxes.Count < 5)
        {
            return null;
        }

        int? marked = null;
        foreach (KeyValuePair<int, bool> box in boxes)
        {
            if (!box.Value)
            {
                continue;
            }
            // Birden fazla işaretli kutu varsa seçim belirsizdir
            if (marked != null)
            {
                return null;
            }
            marked = box.Key;
        }
        return marked;
    }

    // Kutuları görüntünün piksellerinden bulup tek işaretli kutuyu döndürme
    public static int? Detect(byte[] imageBytes, TextAnnotation annotation)
    {
        using SKBitmap? image = SKBitmap.Decode(imageBytes);
        if (image == null || annotation == null || annotation.Pages.Count != 1)
        {
            return null;
        }
        if (Math.Max(image.Width, image.Height) < 1024 || Math.Min(image.Width, image.Height) < 768)
        {
            return null;
        }

        List<OptionLabel>? options = FindOptionLabels(image, OcrWord.ReadWords(annotation.Pages[0]));
        if (options == null)
        {
            return null;
        }

        List<CheckBox> boxes = FindCheckBoxes(image, options);
        List<CheckBox>? column = FindBoxColumn(boxes);
        if (column == null)
        {
            return null;
        }
        return FindMarkedBox(column);
    }

    // Sayfanın sağ yarısında alt alta duran 1'den 6'ya kadar seçenek numaralarını bulma
    private static List<OptionLabel>? FindOptionLabels(SKBitmap image, List<OcrWord> words)
    {
        List<OptionLabel> labels = new List<OptionLabel>();
        foreach (OcrWord word in words)
        {
            // OCR numarayı tek başına veya kutuyla birlikte (ör. "1-0") döndürebilir
            Match match = Regex.Match(word.Text, @"^([1-6])(?:[-–.].*)?$");
            if (match.Success && word.Left >= image.Width / 2)
            {
                labels.Add(new OptionLabel { Number = int.Parse(match.Groups[1].Value), Word = word });
            }
        }

        // Her "1" numarasından başlayıp aynı sütunda aşağıya doğru 2-6'yı arama
        List<List<OptionLabel>> sequences = new List<List<OptionLabel>>();
        foreach (OptionLabel first in labels)
        {
            if (first.Number != 1)
            {
                continue;
            }

            List<OptionLabel> sequence = new List<OptionLabel> { first };
            for (int number = 2; number <= 6; number++)
            {
                OptionLabel previous = sequence[sequence.Count - 1];
                List<OptionLabel> candidates = new List<OptionLabel>();
                foreach (OptionLabel label in labels)
                {
                    bool sameColumn = Math.Abs(label.Word.Left - first.Word.Left) <= image.Width * 0.025;
                    bool below = label.Word.Top > previous.Word.Top;
                    bool closeEnough = label.Word.Top - first.Word.Top < image.Height * 0.20;
                    if (label.Number == number && sameColumn && below && closeEnough)
                    {
                        candidates.Add(label);
                    }
                }

                // Aynı numara için birden fazla aday varsa hangisinin doğru olduğu bilinemez
                if (candidates.Count != 1)
                {
                    break;
                }
                sequence.Add(candidates[0]);
            }

            if (sequence.Count == 6)
            {
                sequences.Add(sequence);
            }
        }

        if (sequences.Count != 1)
        {
            return null;
        }
        return sequences[0];
    }

    // Seçenek numaralarının çevresinde kenarları koyu olan kare kutuları arama
    private static List<CheckBox> FindCheckBoxes(SKBitmap image, List<OptionLabel> options)
    {
        OptionLabel first = options[0];
        OptionLabel last = options[options.Count - 1];
        int left = Math.Max(0, options.Min(option => option.Word.Left));
        int right = Math.Min(image.Width - 1, options.Max(option => option.Word.Right) + (int)(image.Width * 0.035));
        int top = Math.Max(0, first.Word.Top - (int)(image.Width * 0.015));
        int bottom = Math.Min(image.Height - 1, last.Word.Bottom + (int)(image.Width * 0.025));
        int minSize = Math.Max(7, (int)(image.Width * 0.005));
        int maxSize = Math.Min(40, (int)(image.Width * 0.012));

        List<CheckBox> boxes = new List<CheckBox>();
        for (int size = minSize; size <= maxSize; size++)
        {
            for (int x = left; x + size <= right; x++)
            {
                for (int y = top; y + size <= bottom; y++)
                {
                    // Kenar piksellerinin en az %86'sı koyu ise kutu kabul etme
                    if (CountBorderPixels(image, x, y, size) < size * 4 * 0.86)
                    {
                        continue;
                    }
                    boxes.Add(new CheckBox { X = x, Y = y, Size = size, Fill = MeasureFill(image, x, y, size) });
                }
            }
        }
        return boxes;
    }

    // Kutunun dört kenarındaki koyu pikselleri sayma
    private static int CountBorderPixels(SKBitmap image, int x, int y, int size)
    {
        int count = 0;
        for (int pixel = 0; pixel < size; pixel++)
        {
            if (IsDark(image, x + pixel, y)) count++;
            if (IsDark(image, x + pixel, y + size - 1)) count++;
            if (IsDark(image, x, y + pixel)) count++;
            if (IsDark(image, x + size - 1, y + pixel)) count++;
        }
        return count;
    }

    // Kutunun kenarlar hariç içindeki koyu piksel oranını hesaplama
    private static double MeasureFill(SKBitmap image, int x, int y, int size)
    {
        int dark = 0;
        for (int row = y + 2; row < y + size - 2; row++)
        {
            for (int column = x + 2; column < x + size - 2; column++)
            {
                if (IsDark(image, column, row))
                {
                    dark++;
                }
            }
        }
        return (double)dark / ((size - 4) * (size - 4));
    }

    // Aynı sütunda ve aynı boyda tam altı kutu varsa onları döndürme
    private static List<CheckBox>? FindBoxColumn(List<CheckBox> boxes)
    {
        // Kutuları sol kenarına ve boyuna göre gruplama
        Dictionary<string, List<CheckBox>> groups = new Dictionary<string, List<CheckBox>>();
        foreach (CheckBox box in boxes)
        {
            string key = box.X + "-" + box.Size;
            if (!groups.ContainsKey(key))
            {
                groups[key] = new List<CheckBox>();
            }
            groups[key].Add(box);
        }

        List<List<CheckBox>> validColumns = new List<List<CheckBox>>();
        foreach (List<CheckBox> group in groups.Values)
        {
            // Birbirine çok yakın bulunan aynı kutuyu bir kez sayma
            List<CheckBox> column = new List<CheckBox>();
            foreach (CheckBox box in group.OrderBy(item => item.Y))
            {
                if (column.Count == 0 || box.Y - column[column.Count - 1].Y > box.Size / 2)
                {
                    column.Add(box);
                }
            }
            if (column.Count == 6)
            {
                validColumns.Add(column);
            }
        }

        if (validColumns.Count != 1)
        {
            return null;
        }
        return validColumns[0];
    }

    // İçi yeterince dolu tek kutunun numarasını döndürme, yarı dolu veya birden fazla işaret varsa null döndürme
    private static int? FindMarkedBox(List<CheckBox> column)
    {
        List<int> marked = new List<int>();
        for (int index = 0; index < column.Count; index++)
        {
            if (column[index].Fill >= 0.23)
            {
                marked.Add(index + 1);
            }
            else if (column[index].Fill > 0.10)
            {
                return null;
            }
        }

        if (marked.Count != 1)
        {
            return null;
        }
        return marked[0];
    }

    // Pikselin işaret veya kutu kenarı olabilecek kadar koyu olup olmadığını kontrol etme
    private static bool IsDark(SKBitmap image, int x, int y)
    {
        SKColor color = image.GetPixel(x, y);
        return color.Alpha > 128 && color.Red < 150 && color.Green < 150 && color.Blue < 150;
    }
}
