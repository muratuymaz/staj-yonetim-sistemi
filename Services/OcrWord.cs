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
}
