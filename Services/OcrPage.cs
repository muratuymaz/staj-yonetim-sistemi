using System.Text.Json;

namespace StajYonetimSistemi.Services;

// Azure'un sayfa için döndürdüğü metin, kelime, hücre ve kutuları tutma
public class OcrPage
{
    public string Text { get; set; } = "";
    public List<OcrWord> Words { get; set; } = new List<OcrWord>();
    public List<OcrTableCell> Cells { get; set; } = new List<OcrTableCell>();
    public List<OcrSelectionMark> Marks { get; set; } = new List<OcrSelectionMark>();

    // Sayfadaki yazının saat yönünde kaç derece döndüğünü tutma
    public double Angle { get; set; }

    // Azure cevabındaki ilk sayfanın bilgilerini okuma
    public static OcrPage FromAzure(JsonElement result)
    {
        OcrPage page = new OcrPage();
        if (result.TryGetProperty("content", out JsonElement content))
        {
            page.Text = content.GetString() ?? "";
        }

        if (result.TryGetProperty("pages", out JsonElement pages) && pages.GetArrayLength() > 0)
        {
            JsonElement firstPage = pages[0];
            if (firstPage.TryGetProperty("angle", out JsonElement angle))
            {
                page.Angle = angle.GetDouble();
            }
            if (firstPage.TryGetProperty("words", out JsonElement words))
            {
                foreach (JsonElement word in words.EnumerateArray())
                {
                    Box box = Box.FromPolygon(word.GetProperty("polygon"));
                    page.Words.Add(new OcrWord
                    {
                        Text = word.GetProperty("content").GetString() ?? "",
                        Left = box.Left,
                        Top = box.Top,
                        Right = box.Right,
                        Bottom = box.Bottom
                    });
                }
            }
            if (firstPage.TryGetProperty("selectionMarks", out JsonElement marks))
            {
                foreach (JsonElement mark in marks.EnumerateArray())
                {
                    Box box = Box.FromPolygon(mark.GetProperty("polygon"));
                    page.Marks.Add(new OcrSelectionMark
                    {
                        Selected = mark.GetProperty("state").GetString() == "selected",
                        CenterX = (box.Left + box.Right) / 2,
                        CenterY = (box.Top + box.Bottom) / 2
                    });
                }
            }
        }

        if (result.TryGetProperty("tables", out JsonElement tables))
        {
            int tableIndex = 0;
            foreach (JsonElement table in tables.EnumerateArray())
            {
                foreach (JsonElement cell in table.GetProperty("cells").EnumerateArray())
                {
                    // Yalnızca ilk sayfadaki hücreleri alma
                    if (!cell.TryGetProperty("boundingRegions", out JsonElement regions) || regions.GetArrayLength() == 0 ||
                        regions[0].GetProperty("pageNumber").GetInt32() != 1)
                    {
                        continue;
                    }

                    Box box = Box.FromPolygon(regions[0].GetProperty("polygon"));
                    page.Cells.Add(new OcrTableCell
                    {
                        Table = tableIndex,
                        Row = cell.GetProperty("rowIndex").GetInt32(),
                        Column = cell.GetProperty("columnIndex").GetInt32(),
                        ColumnSpan = cell.TryGetProperty("columnSpan", out JsonElement span) ? span.GetInt32() : 1,
                        Text = cell.GetProperty("content").GetString() ?? "",
                        Left = box.Left,
                        Top = box.Top,
                        Right = box.Right,
                        Bottom = box.Bottom
                    });
                }
                tableIndex++;
            }
        }
        return page;
    }

    // Azure'un köşe noktalarından oluşan çokgenini dikdörtgene çevirme
    private class Box
    {
        public int Left { get; set; }
        public int Top { get; set; }
        public int Right { get; set; }
        public int Bottom { get; set; }

        public static Box FromPolygon(JsonElement polygon)
        {
            List<double> xs = new List<double>();
            List<double> ys = new List<double>();
            int index = 0;
            foreach (JsonElement value in polygon.EnumerateArray())
            {
                if (index % 2 == 0)
                {
                    xs.Add(value.GetDouble());
                }
                else
                {
                    ys.Add(value.GetDouble());
                }
                index++;
            }

            if (xs.Count == 0 || ys.Count == 0)
            {
                return new Box();
            }
            return new Box
            {
                Left = (int)xs.Min(),
                Top = (int)ys.Min(),
                Right = (int)Math.Ceiling(xs.Max()),
                Bottom = (int)Math.Ceiling(ys.Max())
            };
        }
    }
}

// Azure'un bulduğu bir işaret kutusunun durumunu ve yerini tutma
public class OcrSelectionMark
{
    public bool Selected { get; set; }
    public int CenterX { get; set; }
    public int CenterY { get; set; }
}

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
