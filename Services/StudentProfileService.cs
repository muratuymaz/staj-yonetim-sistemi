using System.Globalization;
using System.Text.Json;
using StajYonetimSistemi.Models;

namespace StajYonetimSistemi.Services;

public static class StudentProfileService
{
    private const int DocumentSubmissionLeadDays = 30;
    private static readonly TimeZoneInfo TurkeyTimeZone = TimeZoneInfo.FindSystemTimeZoneById(
        OperatingSystem.IsWindows() ? "Turkey Standard Time" : "Europe/Istanbul");

    // Kaydedilen işyeri ve mühendis bilgilerini forma aktarma
    public static void LoadWorkplaceInformation(StudentProfileForm profile, Document? document)
    {
        string? savedInformation = document?.EngineerGraduationDepartment;
        if (string.IsNullOrWhiteSpace(savedInformation)) return;

        try
        {
            EngineerInformation? information = JsonSerializer.Deserialize<EngineerInformation>(savedInformation);
            profile.EngineerCount = information?.Count;
            profile.EngineerDepartments = information?.Departments ?? new();
            profile.Workplace = information?.Workplace;
        }
        catch (JsonException)
        {
            profile.EngineerDepartments = new List<string> { savedInformation };
        }
    }

    // İşyeri ve mühendis bilgilerini kayıt için hazırlama
    public static string PrepareWorkplaceInformation(StudentProfileForm form)
    {
        return JsonSerializer.Serialize(new EngineerInformation
        {
            Count = form.EngineerCount,
            Departments = form.EngineerCount.HasValue && form.EngineerCount < 5
                ? form.EngineerDepartments.Select(department => department.Trim()).ToList()
                : new List<string>(),
            Workplace = form.Workplace
        });
    }

    // Staj başlangıcından 30 gün önceki önerilen (en geç) teslim tarihini hesaplama
    public static DateTime? GetDocumentDeadline(DateTime internshipStartDate)
    {
        DateTime startDate = internshipStartDate.Date;
        return startDate >= DateTime.MinValue.AddDays(DocumentSubmissionLeadDays)
            ? startDate.AddDays(-DocumentSubmissionLeadDays)
            : null;
    }

    // Yükleme ve onay işlemlerinde Türkiye saatine göre teslim gününü kontrol etme
    public static string? GetDocumentDeadlineError(DateTime internshipStartDate, DateTime attemptedAtUtc)
    {
        DateTime? deadline = GetDocumentDeadline(internshipStartDate);
        if (deadline == null)
            return "Kaydedilmiş staj başlangıç tarihi geçersiz. Önce bilgi formunu güncelleyin.";

        DateTime attemptedDay = TimeZoneInfo.ConvertTimeFromUtc(attemptedAtUtc, TurkeyTimeZone).Date;
        if (attemptedDay <= deadline.Value)
            return null;

        // Önerilen teslim tarihi geçtiyse bugün teslim edilirse stajın en erken başlayabileceği tarihi önerme
        string deadlineText = deadline.Value.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture);
        string earliestStartText = attemptedDay.AddDays(DocumentSubmissionLeadDays).ToString("dd.MM.yyyy", CultureInfo.InvariantCulture);
        return $"Ek-16, staj başlangıcından en az {DocumentSubmissionLeadDays} gün önce teslim edilmelidir. " +
               $"Önerilen teslim tarihi {deadlineText} idi. Bugün teslim ederseniz staj en erken {earliestStartText} tarihinde başlayabilir; " +
               "staj tarihlerini bilgi formunda güncelleyin.";
    }

    public static StudentProfileForm CreateSavedForm(Student student, Document? document)
    {
        StudentProfileForm profile = new StudentProfileForm
        {
            Email = student.Email,
            StudentNumber = student.StudentNumber,
            FirstName = student.FirstName ?? "",
            LastName = student.LastName ?? "",
            IdentityNumber = student.IdentityNumber,
            Nationality = student.Nationality,
            BirthDate = student.BirthDate,
            Address = student.Address,
            PhoneNumber = student.PhoneNumber,
            Department = student.Department,
            AcademicYear = student.AcademicYear,
            PreviousInternshipDays = student.PreviousInternshipDays,
            HealthAidStatus = student.HealthAidStatus,
            GoogleFormUrl = document?.GoogleFormUrl ?? "",
            InternshipStartDate = document?.InternshipStartDate ?? DateTime.MinValue,
            InternshipEndDate = document?.InternshipEndDate ?? DateTime.MinValue,
            InternshipDays = document?.WeeklyWorkDays
                .Split(',', StringSplitOptions.RemoveEmptyEntries).ToList() ?? []
        };

        LoadWorkplaceInformation(profile, document);
        return profile;
    }

    public static string GetProfileStatus(Document? document)
    {
        if (document == null)
            return StudentProfileStatus.Draft;

        return document.Status switch
        {
            DocumentStatus.ProfileReviewing => StudentProfileStatus.Reviewing,
            DocumentStatus.ProfileApproved => StudentProfileStatus.Approved,
            DocumentStatus.ProfileNeedsCorrection => StudentProfileStatus.NeedsCorrection,
            DocumentStatus.Completed => "Completed",
            _ when CanUploadDocument(document) => StudentProfileStatus.Approved,
            _ => StudentProfileStatus.Draft
        };
    }

    // Form onayından sonraki belge yükleme ve düzeltme adımlarına izin verme
    public static bool CanUploadDocument(Document? document)
    {
        if (document == null)
            return false;

        if (document.Status == DocumentStatus.ProfileApproved)
            return true;

        bool hasUploadedDocument = string.IsNullOrWhiteSpace(document.FilePath) == false;
        bool formWasApproved = document.Status is DocumentStatus.Uploaded or
            DocumentStatus.Reviewing or DocumentStatus.Incomplete or
            DocumentStatus.AwaitingStudentApproval or DocumentStatus.Approved;

        return hasUploadedDocument && formWasApproved;
    }

}
