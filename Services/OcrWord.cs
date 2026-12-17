using Google.Cloud.Vision.V1;

namespace StajYonetimSistemi.Services;

// OCR ile okunan bir kelimeyi ve sayfadaki kutusunu tutma
public class OcrWord
{
    public string Text { get; set; } = "";
    public int Left { get; set; }
    public int Top { get; set; }
    public int Right { get; set; }
    public int Bottom { get; set; }

    public int Height
    {
        get { return Bottom - Top; }
    }

    // Kelimenin dikey ortasını hesaplama
    public double CenterY
    {
        get { return Top + Height / 2.0; }
    }

    // Vision sayfasındaki kelimeleri konumlarıyla birlikte listeye alma
    public static List<OcrWord> ReadWords(Page page)
    {
        List<OcrWord> words = new List<OcrWord>();
        foreach (Block block in page.Blocks)
        {
            foreach (Paragraph paragraph in block.Paragraphs)
            {
                foreach (Word word in paragraph.Words)
                {
                    if (word.BoundingBox == null || word.BoundingBox.Vertices.Count == 0)
                    {
                        continue;
                    }

                    words.Add(new OcrWord
                    {
                        Text = string.Concat(word.Symbols.Select(symbol => symbol.Text)),
                        Left = word.BoundingBox.Vertices.Min(vertex => vertex.X),
                        Top = word.BoundingBox.Vertices.Min(vertex => vertex.Y),
                        Right = word.BoundingBox.Vertices.Max(vertex => vertex.X),
                        Bottom = word.BoundingBox.Vertices.Max(vertex => vertex.Y)
                    });
                }
            }
        }
        return words;
    }

    // Dikey ortaları birbirine yakın kelimeleri aynı satıra toplama
    public static List<List<OcrWord>> GroupIntoRows(List<OcrWord> words, int minDistance)
    {
        List<List<OcrWord>> rows = new List<List<OcrWord>>();
        foreach (OcrWord word in words.OrderBy(item => item.Top))
        {
            List<OcrWord>? row = rows.LastOrDefault();
            if (row == null || Math.Abs(AverageCenter(row) - word.CenterY) > Math.Max(minDistance, word.Height * 0.6))
            {
                row = new List<OcrWord>();
                rows.Add(row);
            }
            row.Add(word);
        }
        return rows;
    }

    // Satırdaki kelimelerin ortalama dikey ortasını bulma
    private static double AverageCenter(List<OcrWord> row)
    {
        double total = 0;
        foreach (OcrWord word in row)
        {
            total += word.CenterY;
        }
        return total / row.Count;
    }
}
