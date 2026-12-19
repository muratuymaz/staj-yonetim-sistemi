using System.Text.RegularExpressions;

namespace StajYonetimSistemi.Services;

// İşaretlenen sağlık seçeneğini (1-6) bulma, emin değilse null döndürme
public static class HealthAidCheckboxDetector
{
    // OCR'ın boş ve işaretli kutu olarak okuyabildiği karakterleri tanımlama
    private const string EmptyBoxes = "□☐0OoD";
    private const string CheckedBoxes = "☑☒✓✔✗✘XxV";

    // PDF metninde altı kutunun görünüp yalnızca birinin seçili olduğuna bakma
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

        // OCR bir kutuyu atlayabildiği için en az 5 kutu okunmadan karar vermeme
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
            // Birden fazla işaretli kutu varsa seçimi belirsiz sayma
            if (marked != null)
            {
                return null;
            }
            marked = box.Key;
        }
        return marked;
    }
}
