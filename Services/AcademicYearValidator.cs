using System.Text.RegularExpressions;

namespace StajYonetimSistemi.Services;

public static class AcademicYearValidator
{
    private static readonly string[] Semesters = ["Güz", "Bahar", "Yaz"];

    // Öğretim yılı ve varsa yarıyıl bilgisini kontrol etme
    public static bool IsValid(
        string? academicYear,
        DateTime? startDate = null,
        DateTime? endDate = null,
        bool requireSemester = true)
    {
        if (string.IsNullOrWhiteSpace(academicYear)) return false;

        // OCR'ın "2025 - 2026" diye okuduğu yılda tire çevresindeki boşlukları silme
        string cleanYear = Regex.Replace(academicYear.Trim(), @"\s*-\s*", "-");
        string[] parts = cleanYear.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        string[] years = parts[0].Split('-');
        if (parts.Length > 2 || years.Length != 2 || years[0].Length != 4 || years[1].Length != 4 ||
            !int.TryParse(years[0], out int firstYear) || !int.TryParse(years[1], out int secondYear) ||
            firstYear < 1 || secondYear > 9999 || secondYear != firstYear + 1 ||
            (requireSemester && parts.Length != 2) ||
            (parts.Length == 2 && !Semesters.Contains(parts[1], StringComparer.OrdinalIgnoreCase)))
        {
            return false;
        }

        if (!startDate.HasValue && !endDate.HasValue) return true;
        if (!startDate.HasValue || !endDate.HasValue || parts.Length != 2 ||
            startDate == DateTime.MinValue || endDate < startDate)
            return false;

        DateTime periodStart = parts[1].ToUpperInvariant() switch
        {
            "GÜZ" => new DateTime(firstYear, 9, 1),
            "BAHAR" => new DateTime(secondYear, 2, 1),
            _ => new DateTime(secondYear, 6, 1)
        };
        DateTime periodEnd = parts[1].ToUpperInvariant() switch
        {
            "GÜZ" => new DateTime(secondYear, 1, 31),
            "BAHAR" => new DateTime(secondYear, 6, 30),
            _ => new DateTime(secondYear, 8, 31)
        };

        // Staj tarihlerini seçilen yarıyıl aralığında tutma
        return startDate.Value.Date >= periodStart && endDate.Value.Date <= periodEnd;
    }
}
