using System.ComponentModel.DataAnnotations;
using StajYonetimSistemi.Models;

namespace StajYonetimSistemi.Services;

public static class StudentProfileValidator
{
    public static readonly string[] AllowedDays = ["monday", "tuesday", "wednesday", "thursday", "friday"];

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

        form.FullName = form.FullName.Trim();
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

        string[] allowedDays = AllowedDays;
        if (form.InternshipDays == null || form.InternshipDays.Count == 0 ||
            form.InternshipDays.Any(day => !allowedDays.Contains(day)))
            return "En az bir geçerli staj günü seçin.";

        // Girilen mühendis sayısına göre bölüm bilgilerini kontrol etme
        if (form.EngineerCount.HasValue && (form.EngineerCount < 1 ||
            (form.EngineerCount < 5 && (form.EngineerDepartments.Count != form.EngineerCount ||
                form.EngineerDepartments.Any(string.IsNullOrWhiteSpace)))))
            return "Mühendis sayısını ve mezuniyet bölümlerini kontrol edin.";

        return null;
    }
}
