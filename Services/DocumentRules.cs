using StajYonetimSistemi.Models;

namespace StajYonetimSistemi.Services;

// Kuralların ihtiyaç duyduğu belge, form ve teslim zamanını bir arada tutma
public class DocumentRuleContext
{
    public DocumentReadResult Document { get; }
    public StudentProfileForm? Form { get; }
    public DateTime SubmittedAtUtc { get; }

    public DocumentRuleContext(DocumentReadResult document, StudentProfileForm? form, DateTime submittedAtUtc)
    {
        Document = document;
        Form = form;
        SubmittedAtUtc = submittedAtUtc;
    }

    // Öğretim yılını belgeden, okunamadıysa formdan alma
    public string AcademicYear
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(Document.AcademicYear))
                return Document.AcademicYear;
            return Form?.AcademicYear ?? "";
        }
    }

    // Staj başlangıç tarihini belgeden, okunamadıysa formdan alma
    public DateTime StartDate
    {
        get { return Document.InternshipStartDate ?? Form?.InternshipStartDate ?? DateTime.MinValue; }
    }

    // Staj bitiş tarihini belgeden, okunamadıysa formdan alma
    public DateTime EndDate
    {
        get { return Document.InternshipEndDate ?? Form?.InternshipEndDate ?? DateTime.MinValue; }
    }
}

// Ek-16 doğrulama kurallarının ortak Check metodunu tanımlama
public abstract class DocumentRule
{
    // Raporda kuralı tanıtan alan adını tutma
    public abstract string FieldName { get; }

    // Kuralı belgeye uygulayıp sonucunu döndürme
    public abstract DocumentRuleResult Check(DocumentRuleContext context);

    // Kural sonucunu ortak biçimde oluşturma
    protected DocumentRuleResult Result(string status, string message, bool blocksApproval, int? documentValue = null)
    {
        return new DocumentRuleResult
        {
            FieldName = FieldName,
            DocumentValue = documentValue,
            Status = status,
            Message = message,
            BlocksApproval = blocksApproval
        };
    }
}

// Madde 6.3: öğretim yılını ve staj tarihlerinin dönemde kaldığını kontrol etme
public class AcademicYearRule : DocumentRule
{
    public override string FieldName
    {
        get { return "AcademicYearPeriod"; }
    }

    public override DocumentRuleResult Check(DocumentRuleContext context)
    {
        string academicYear = context.AcademicYear;
        if (AcademicYearValidator.IsValid(academicYear, context.StartDate, context.EndDate))
        {
            return Result(DocumentRuleStatus.Valid, $"Öğretim yılı ({academicYear}) staj tarihleriyle uyumlu.", false);
        }

        return Result(DocumentRuleStatus.Error,
            $"Öğretim yılı ({academicYear}) ile staj tarihleri uyumlu değil. " +
            "Yıllar ardışık olmalı (örn. 2025-2026 Bahar) ve staj seçilen dönemin içinde kalmalı.", true);
    }
}

// Madde 6.3: belgenin staj başlangıcından en az 30 gün önce teslim edildiğini kontrol etme
public class SubmissionDeadlineRule : DocumentRule
{
    public override string FieldName
    {
        get { return "SubmissionDeadline"; }
    }

    public override DocumentRuleResult Check(DocumentRuleContext context)
    {
        string? deadlineError = StudentProfileService.GetDocumentDeadlineError(context.StartDate, context.SubmittedAtUtc);
        if (deadlineError == null)
        {
            return Result(DocumentRuleStatus.Valid, "Belge staj başlangıcından en az 30 gün önce teslim ediliyor.", false);
        }
        return Result(DocumentRuleStatus.Error, deadlineError, true);
    }
}

// Madde 6.4: onay kısımlarının boş olduğunu kontrol eden ortak kuralı tanımlama
public abstract class EmptyApprovalAreaRule : DocumentRule
{
    // Raporda gösterilecek kısım adını tutma
    protected abstract string AreaName { get; }

    // Kısmın belgede dolu olup olmadığını okuma, bulunamadıysa null döndürme
    protected abstract bool? IsFilled(DocumentReadResult document);

    public override DocumentRuleResult Check(DocumentRuleContext context)
    {
        bool? filled = IsFilled(context.Document);
        if (filled == null)
        {
            return Result(DocumentRuleStatus.Unreadable,
                $"{AreaName} belgede bulunamadı; admin tarafından kontrol edilmeli.", false);
        }
        if (filled == true)
        {
            return Result(DocumentRuleStatus.Error, $"{AreaName} boş olmalı, ancak belgede doldurulmuş.", true);
        }
        return Result(DocumentRuleStatus.Valid, $"{AreaName} boş.", false);
    }
}

// Öğrenci onay kısmının boş olduğunu kontrol etme
public class StudentApprovalRule : EmptyApprovalAreaRule
{
    public override string FieldName
    {
        get { return "StudentApproval"; }
    }

    protected override string AreaName
    {
        get { return "Öğrenci onay kısmı"; }
    }

    protected override bool? IsFilled(DocumentReadResult document)
    {
        return document.StudentApprovalAreaFilled;
    }
}

// Staj danışmanı onay kısmının boş olduğunu kontrol etme
public class AdvisorApprovalRule : EmptyApprovalAreaRule
{
    public override string FieldName
    {
        get { return "AdvisorApproval"; }
    }

    protected override string AreaName
    {
        get { return "Staj danışmanı onay kısmı"; }
    }

    protected override bool? IsFilled(DocumentReadResult document)
    {
        return document.AdvisorApprovalAreaFilled;
    }
}

// Madde 6.4: işveren veya yetkilinin bilgilerinin dolu olduğuna bakma
public class EmployerSectionRule : DocumentRule
{
    // Kontrol edilen işveren alanlarını ve raporda gösterilecek adlarını tanımlama
    private static readonly Dictionary<string, string> Fields = new Dictionary<string, string>
    {
        { "EmployerOrAuthorizedPerson", "adı soyadı" },
        { "EmployerTitle", "görev/unvanı" },
        { "EmployerContactEmail", "e-posta adresi" },
        { "EmployerContactPhone", "telefon numarası" }
    };

    public override string FieldName
    {
        get { return "EmployerSection"; }
    }

    public override DocumentRuleResult Check(DocumentRuleContext context)
    {
        List<string> emptyNames = FindNames(context.Document.EmptyFields);
        if (emptyNames.Count > 0)
        {
            return Result(DocumentRuleStatus.Error,
                "İşveren kısmında boş alan var: " + string.Join(", ", emptyNames) + ".", true);
        }

        // Başlığı okunamayan alanı dolu saymadan admine kontrol ettirme
        List<string> uncheckedNames = FindNames(context.Document.UncheckedEmployerFields);
        if (uncheckedNames.Count > 0)
        {
            return Result(DocumentRuleStatus.Warning,
                "İşveren kısmında kontrol edilemeyen alan var: " + string.Join(", ", uncheckedNames) +
                "; admin belge üzerinde kontrol etmeli.", false);
        }

        return Result(DocumentRuleStatus.Valid, "İşveren kısmındaki alanlarda boş bulunmadı.", false);
    }

    // Listede geçen işveren alanlarının raporda gösterilecek adlarını toplama
    private static List<string> FindNames(List<string> fieldNames)
    {
        List<string> names = new List<string>();
        foreach (KeyValuePair<string, string> field in Fields)
        {
            if (fieldNames.Contains(field.Key))
            {
                names.Add(field.Value);
            }
        }
        return names;
    }
}

// Madde 6.4: işveren imza alanının dolu olduğunu kontrol etme
public class EmployerSignatureRule : DocumentRule
{
    public override string FieldName
    {
        get { return "EmployerSignature"; }
    }

    public override DocumentRuleResult Check(DocumentRuleContext context)
    {
        bool? present = context.Document.EmployerSignaturePresent;
        if (present == null)
        {
            return Result(DocumentRuleStatus.Unreadable,
                "İşveren imza alanı bulunamadı; admin tarafından kontrol edilmeli.", false);
        }
        if (present == false)
        {
            return Result(DocumentRuleStatus.Error,
                "İşveren imza/kaşe alanı boş. Belge işyerine imzalatılmalı.", true);
        }
        return Result(DocumentRuleStatus.Valid, "İşveren imza alanı dolu.", false);
    }
}

// Kaşe imzadan güvenilir şekilde ayrılamadığı için kaşeyi yalnızca uyarı olarak raporlama
public class EmployerStampRule : DocumentRule
{
    public override string FieldName
    {
        get { return "EmployerStamp"; }
    }

    public override DocumentRuleResult Check(DocumentRuleContext context)
    {
        bool? present = context.Document.EmployerStampPresent;
        if (present == true)
        {
            return Result(DocumentRuleStatus.Valid, "İmza alanında kaşe bulundu.", false);
        }

        string status = present == null ? DocumentRuleStatus.Unreadable : DocumentRuleStatus.Warning;
        return Result(status, "Kaşe tespit edilemedi; admin belge üzerinde kontrol etmeli.", false);
    }
}

// Madde 6.5: mühendis sayısının en az 1 olduğunu ve 5'in altını kontrol etme
public class EngineerCountRule : DocumentRule
{
    public override string FieldName
    {
        get { return "EngineerCount"; }
    }

    public override DocumentRuleResult Check(DocumentRuleContext context)
    {
        int? count = context.Document.EngineerCount;
        if (!count.HasValue)
        {
            return Result(DocumentRuleStatus.Unreadable,
                "Mühendis sayısı belgeden okunamadı; bilgi kontrol edilmeli.", true);
        }
        if (count.Value < 1)
        {
            return Result(DocumentRuleStatus.Error, "Mühendis sayısı en az 1 olmalıdır.", true, count.Value);
        }
        if (count.Value < 5)
        {
            return Result(DocumentRuleStatus.Warning,
                "Mühendis sayısı 5'in altında. Mezun olunan mühendislik bölümü sorulup doğrulanmalı.", false, count.Value);
        }
        return Result(DocumentRuleStatus.Valid, "Mühendis sayısı kuralı uygun.", false, count.Value);
    }
}
