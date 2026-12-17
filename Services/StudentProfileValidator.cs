using System.ComponentModel.DataAnnotations;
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

    public static string? Validate(StudentProfileForm form, bool modelIsValid)
    {
        // Google Form bağlantısının adres biçimini kontrol etme
        string googleFormUrl = (form.GoogleFormUrl ?? "").Trim();
        if (googleFormUrl != "")
        {
            bool isValidUrl = Uri.TryCreate(googleFormUrl, UriKind.Absolute, out Uri? formUri);
            if (isValidUrl == false || formUri == null || formUri.Scheme != Uri.UriSchemeHttps ||
                !((formUri.Host == "docs.google.com" && formUri.AbsolutePath.StartsWith("/forms/")) ||
                  (formUri.Host == "forms.gle" && formUri.AbsolutePath.Length > 1)))
            {
                return "Geçerli bir Google Form bağlantısı girin.";
            }
        }

        if (!modelIsValid || form.BirthDate == DateTime.MinValue ||
            form.BirthDate > DateTime.Today || form.HealthAidStatus is < 1 or > 6)
            return "Öğrenci bilgilerini kontrol edin.";

        form.FirstName = form.FirstName.Trim();
        form.LastName = form.LastName.Trim();
        form.StudentNumber = form.StudentNumber.Trim();
        form.IdentityNumber = form.IdentityNumber.Trim();
        form.Nationality = form.Nationality.Trim();
        form.Address = form.Address.Trim();
        form.Department = form.Department.Trim();
        form.AcademicYear = form.AcademicYear.Trim();
        form.Email = form.Email.Trim();
        form.PhoneNumber = form.PhoneNumber.Trim();

        if (!IdentityNumberValidator.IsValid(form.IdentityNumber, form.Nationality))
            return "Kimlik numarasını uyruk seçimine göre kontrol edin.";

        string? formatError = ValidatePhoneAndAddress(form);
        if (formatError != null) return formatError;

        if (new EmailAddressAttribute().IsValid(form.Email) == false ||
            form.PreviousInternshipDays < 0 ||
            new[] { form.FullName, form.StudentNumber, form.IdentityNumber, form.Nationality,
                form.Address, form.Department, form.AcademicYear, form.Email, form.PhoneNumber }
                .Any(string.IsNullOrWhiteSpace))
            return "Zorunlu alanları ve e-posta adresini kontrol edin.";

        if (form.InternshipStartDate == DateTime.MinValue ||
            form.InternshipEndDate == DateTime.MinValue ||
            form.InternshipEndDate < form.InternshipStartDate)
            return "Staj başlangıç ve bitiş tarihlerini kontrol edin.";

        if (!AcademicYearValidator.IsValid(
            form.AcademicYear, form.InternshipStartDate, form.InternshipEndDate))
            return "Öğretim yılı ve staj tarihlerini kontrol edin.";

        string? internshipDaysError = ValidateInternshipDays(form);
        if (internshipDaysError != null) return internshipDaysError;

        // Girilen mühendis sayısına göre bölüm bilgilerini kontrol etme
        if (form.EngineerCount.HasValue && (form.EngineerCount < 1 ||
            (form.EngineerCount < 5 && (form.EngineerDepartments.Count != form.EngineerCount ||
                form.EngineerDepartments.Any(string.IsNullOrWhiteSpace)))))
            return "Mühendis sayısını ve mezuniyet bölümlerini kontrol edin.";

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
