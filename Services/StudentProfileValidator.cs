using System.Text.RegularExpressions;
using StajYonetimSistemi.Models;

namespace StajYonetimSistemi.Services;

public static class StudentProfileValidator
{
    // Şartname 6.1: telefon "+90 xxx xxx xx xx" biçiminde olmalı
    private static readonly Regex PhonePattern = new Regex(@"^\+90 \d{3} \d{3} \d{2} \d{2}$");

    // Şartname 6.1: adresin parçaları ve bulunmaları gereken sıra
    private static readonly string[] AddressParts =
    {
        @"\b(Mah\.?|Mahalle|Mahallesi)(?![\p{L}])",
        @"\b(Cad\.?|Cadde|Caddesi|Sok\.?|Sk\.?|Sokak|Sokağı|Bulvar|Bulvarı|Blv\.?)(?![\p{L}])",
        @"\bNo\s*[:.]?\s*\d+",
        @"\b(Daire|D)\.?\s*[:.]?\s*\d+",
        @"[\p{L}]+\s*/\s*[\p{L}]+\s*$"
    };

    public static readonly string[] Weekdays = ["monday", "tuesday", "wednesday", "thursday", "friday"];
    public static readonly string[] WeekendDays = ["saturday", "sunday"];

    public static string[] AllowedDaysFor(StudentProfileForm form) => form.Workplace?.Weekend == "E"
        ? [.. Weekdays, .. WeekendDays]
        : Weekdays;

    public static string? ValidateInternshipDays(StudentProfileForm form)
    {
        string? weekend = form.Workplace?.Weekend;
        if (weekend is not ("E" or "H"))
            return "Hafta sonu çalışma durumunu seçin (Evet/Hayır).";

        string[] allowedDays = AllowedDaysFor(form);
        if (form.InternshipDays == null || form.InternshipDays.Count == 0 ||
            form.InternshipDays.Any(day => !allowedDays.Contains(day)) ||
            form.InternshipDays.Distinct(StringComparer.Ordinal).Count() != form.InternshipDays.Count)
            return weekend == "E" ? "En az bir geçerli staj günü seçin."
                : "Hafta sonu izni yok. Yalnızca hafta içi günlerini seçin.";

        return null;
    }

    // Şartname 6.1: telefon ve adres biçimini kontrol etme, öğrenci ve admin kaydında kullanılır
    public static string? ValidatePhoneAndAddress(StudentProfileForm form)
    {
        string? phoneError = ValidatePhones(form);
        if (phoneError != null)
            return phoneError;

        if (!IsAddressInOrder(form.Address))
            return "Adres mahalle, cadde/sokak, bina no, daire no ve ilçe/il sırasıyla yazılmalıdır " +
                   "(örn. Yeni Mah. Atatürk Cad. No:5 Daire:3 İzmit/Kocaeli).";
        return null;
    }

    // Öğrenci telefonunu zorunlu, işyeri ve yetkili telefonlarını doluysa "+90 xxx xxx xx xx" biçiminde kontrol etme
    // Faks boş bırakılabilir, doluysa aynı biçimde olmalı
    private static string? ValidatePhones(StudentProfileForm form)
    {
        if (!PhonePattern.IsMatch(form.PhoneNumber))
            return "Telefon numarası +90 xxx xxx xx xx biçiminde olmalıdır.";

        Dictionary<string, string?> optionalPhones = new Dictionary<string, string?>
        {
            { "İşyeri telefonu", form.Workplace?.Phone },
            { "İşyeri faksı", form.Workplace?.Fax },
            { "Yetkili telefonu", form.Workplace?.ContactPhone }
        };
        foreach (KeyValuePair<string, string?> phone in optionalPhones)
        {
            string value = (phone.Value ?? "").Trim();
            if (value != "" && !PhonePattern.IsMatch(value))
                return $"{phone.Key} +90 xxx xxx xx xx biçiminde olmalıdır.";
        }
        return null;
    }

    // Adres parçalarının hepsinin bulunduğunu ve sırayla yazıldığını kontrol etme
    public static bool IsAddressInOrder(string address)
    {
        int lastPosition = -1;
        foreach (string part in AddressParts)
        {
            Match match = Regex.Match(address ?? "", part, RegexOptions.IgnoreCase);
            if (!match.Success || match.Index <= lastPosition)
                return false;
            lastPosition = match.Index;
        }
        return true;
    }
}
