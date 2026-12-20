namespace StajYonetimSistemi.Services;

public static class IdentityNumberValidator
{
    // Kimlik numarasını seçilen uyruğa göre kontrol etme
    public static bool IsValid(string? identityNumber, string? nationality)
    {
        if (string.IsNullOrWhiteSpace(identityNumber) ||
            string.IsNullOrWhiteSpace(nationality) ||
            identityNumber.Length != 11 ||
            identityNumber.Any(character => character < '0' || character > '9'))
        {
            return false;
        }

        string normalizedNationality = new(nationality
            .Where(char.IsLetterOrDigit)
            .ToArray());
        // "Yabancı" yazımındaki Türkçe ı harfi büyütülünce I olsun diye önce i yapma
        normalizedNationality = normalizedNationality.Replace('ı', 'i').ToUpperInvariant();

        if (normalizedNationality == "TC")
        {
            return identityNumber[0] != '0';
        }

        if (normalizedNationality == "FOREIGN" || normalizedNationality == "YABANCI" ||
            normalizedNationality == "YABANCIUYRUKLU")
        {
            return identityNumber.StartsWith("99", StringComparison.Ordinal);
        }

        return false;
    }
}
