using System.ComponentModel.DataAnnotations;
using StajYonetimSistemi.Models;

namespace StajYonetimSistemi.Services;

public static class StudentProfileValidator
{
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
        form.FullName = $"{form.FirstName} {form.LastName}";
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
}
