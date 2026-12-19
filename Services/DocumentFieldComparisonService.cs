using System.Globalization;
using System.Text.RegularExpressions;
using StajYonetimSistemi.Models;

namespace StajYonetimSistemi.Services;

public sealed class DocumentFieldComparisonService
{
    // Boş bırakılabilen işyeri alanlarını tanımlama
    private static readonly string[] OptionalFields = { "EmployerFaxNumber", "EmployerWebsite" };

    // Madde 6.4 onay alanı kurallarını ortak DocumentRule türünde tutma
    private static readonly List<DocumentRule> ApprovalRules = new List<DocumentRule>
    {
        new StudentApprovalRule(),
        new AdvisorApprovalRule(),
        new EmployerSectionRule(),
        new EmployerSignatureRule(),
        new EmployerStampRule()
    };

    // Madde 6.3 tarih ve dönem kurallarını ortak DocumentRule türünde tutma
    private static readonly List<DocumentRule> DateRules = new List<DocumentRule>
    {
        new AcademicYearRule(),
        new SubmissionDeadlineRule()
    };

    private static readonly DocumentRule EngineerRule = new EngineerCountRule();

    // Madde 6.5: mühendis sayısı kuralını profil karşılaştırmasından ayrı denetleme
    public DocumentRuleResult ValidateEngineerCount(DocumentReadResult document)
    {
        return EngineerRule.Check(new DocumentRuleContext(document, null, DateTime.UtcNow));
    }

    // Belgeden okunan bilgileri öğrenci formuyla karşılaştırma
    public List<FieldComparisonResult> Compare(
        DocumentReadResult document,
        StudentProfileForm form)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(form);

        List<FieldComparisonResult> results = CompareDocumentFields(
            ToProfile(document), ToProfile(form));
        results.Add(CompareDate("InternshipStartDate", document.InternshipStartDate, form.InternshipStartDate));
        results.Add(CompareDate("InternshipEndDate", document.InternshipEndDate, form.InternshipEndDate));
        results.Add(CompareInternshipDays(document, form));
        results.AddRange(CompareWorkplace(document, form.Workplace));

        // Belgede boş bırakılan alanı "okunamadı" yerine "belgede boş" olarak gösterme
        for (int index = 0; index < results.Count; index++)
        {
            FieldComparisonResult item = results[index];
            if (item.Status == FieldComparisonStatus.Unreadable && document.EmptyFields.Contains(item.FieldName))
            {
                // Faks ve web adresi belgede de formda da boşsa eşleşmiş sayma (şartname 6.1)
                bool optionalBothEmpty = OptionalFields.Contains(item.FieldName) &&
                    string.IsNullOrWhiteSpace(item.FormValue);

                results[index] = new FieldComparisonResult
                {
                    FieldName = item.FieldName,
                    DocumentValue = item.DocumentValue,
                    FormValue = item.FormValue,
                    Status = optionalBothEmpty ? FieldComparisonStatus.Match : FieldComparisonStatus.DocumentEmpty
                };
            }
        }
        return results;
    }

    // Madde 6.4: onay kısımlarının boş, işveren kısmının dolu olduğunu kontrol etme
    public List<DocumentRuleResult> ValidateApprovalAreas(DocumentReadResult document)
    {
        return RunRules(ApprovalRules, new DocumentRuleContext(document, null, DateTime.UtcNow));
    }

    // Madde 6.3: dönem ve staj tarihlerini, 30 gün önce teslim kuralını kontrol etme
    public List<DocumentRuleResult> ValidateDates(DocumentReadResult document, StudentProfileForm form, DateTime submittedAtUtc)
    {
        return RunRules(DateRules, new DocumentRuleContext(document, form, submittedAtUtc));
    }

    // Her kuralı ortak Check metoduyla, kendi kontrolünü yapacak şekilde çalıştırma
    private static List<DocumentRuleResult> RunRules(List<DocumentRule> rules, DocumentRuleContext context)
    {
        List<DocumentRuleResult> results = new List<DocumentRuleResult>();
        foreach (DocumentRule rule in rules)
        {
            results.Add(rule.Check(context));
        }
        return results;
    }

    // Ek-16 işyeri ve işveren alanlarını kayıtlı formla karşılaştırma
    private static List<FieldComparisonResult> CompareWorkplace(
        DocumentReadResult document,
        WorkplaceInformation? workplace)
    {
        // Ek-16'daki yetkili adını ve unvanını ayrı alanlar olarak karşılaştırma
        string? authorizedPerson = workplace?.ContactName;

        return new List<FieldComparisonResult>
        {
            CompareText("WorkplaceName", document.WorkplaceName, workplace?.Name),
            CompareText("EmployerOrAuthorizedPerson", document.EmployerOrAuthorizedPerson, authorizedPerson),
            ComparePhone("EmployerPhoneNumber", document.EmployerPhoneNumber, workplace?.Phone),
            ComparePhone("EmployerFaxNumber", document.EmployerFaxNumber, workplace?.Fax),
            CompareEmail("EmployerEmail", document.EmployerEmail, workplace?.Email),
            CompareWebsite("EmployerWebsite", document.EmployerWebsite, workplace?.Website),
            CompareNumber("EmployeeCount", document.EmployeeCount, workplace?.EmployeeCount),
            CompareWorkplaceChoice("WeekendWork", document.WeekendWork, workplace?.Weekend),
            CompareWorkplaceChoice("ReceivesPay", document.ReceivesPay, workplace?.Paid)
        };
    }

    // Belgedeki soru metninden E/H seçimini ayırıp formdaki seçimle karşılaştırma
    private static FieldComparisonResult CompareWorkplaceChoice(string field, string? documentValue, string? formValue)
    {
        return CompareValues(field, documentValue, formValue,
            NormalizeYesNo(documentValue), NormalizeYesNo(formValue));
    }

    private static string NormalizeYesNo(string? value)
    {
        MatchCollection choices = Regex.Matches(value ?? "", @"(?<![\p{L}])([EH])(?![\p{L}])",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        return choices.Count == 0 ? NormalizeText(value) : choices[^1].Groups[1].Value.ToUpperInvariant();
    }

    // Hesaplanan staj günlerini belgeden okunan toplamla karşılaştırma
    private static FieldComparisonResult CompareInternshipDays(DocumentReadResult document, StudentProfileForm form)
    {
        InternshipDayCalculator calculator = new InternshipDayCalculator();
        Nullable<int> totalDays = calculator.Calculate(form.InternshipStartDate, form.InternshipEndDate, form.InternshipDays);
        string documentDays = "";
        string calculatedDays = "";

        if (document.InternshipDayCount.HasValue)
        {
            documentDays = document.InternshipDayCount.Value.ToString(CultureInfo.InvariantCulture);
        }

        if (totalDays.HasValue)
        {
            calculatedDays = totalDays.Value.ToString(CultureInfo.InvariantCulture);
        }
        string status;

        if (totalDays == null)
        {
            status = FieldComparisonStatus.CalculationUnavailable;
        }
        else if (document.InternshipDayCount == null)
        {
            status = FieldComparisonStatus.Unreadable;
        }
        else if (document.InternshipDayCount.Value == totalDays.Value)
        {
            status = FieldComparisonStatus.Match;
        }
        else
        {
            status = FieldComparisonStatus.Mismatch;
        }

        return new FieldComparisonResult
        {
            FieldName = "InternshipDayCount",
            DocumentValue = documentDays,
            FormValue = calculatedDays,
            Status = status
        };
    }

    // Belge bilgilerini test veri setindeki kayıtla karşılaştırma
    public List<FieldComparisonResult> CompareWithReference(
        DocumentReadResult document,
        TestStudent reference)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(reference);
        return CompareReferenceFields(ToProfile(document), ToProfile(reference));
    }

    // Öğrenci bilgilerini test veri setindeki kayıtla karşılaştırma
    public List<FieldComparisonResult> CompareStudentWithReference(
        Student student,
        TestStudent reference)
    {
        ArgumentNullException.ThrowIfNull(student);
        ArgumentNullException.ThrowIfNull(reference);
        return CompareReferenceFields(ToProfile(student), ToProfile(reference));
    }

    // Belge ve formdaki ortak alanları karşılaştırma
    private static List<FieldComparisonResult> CompareDocumentFields(
        ComparisonProfile left,
        ComparisonProfile right)
    {
        return new List<FieldComparisonResult>
        {
        CompareText("FullName", left.FullName, right.FullName),
        CompareDigits("IdentityNumber", left.IdentityNumber, right.IdentityNumber),
        CompareNationality("Nationality", left.Nationality, right.Nationality),
        CompareDate("BirthDate", left.BirthDate, right.BirthDate),
        CompareText("StudentNumber", left.StudentNumber, right.StudentNumber),
        CompareText("Department", left.Department, right.Department),
        CompareText("Address", left.Address, right.Address),
        CompareText("AcademicYear", left.AcademicYear, right.AcademicYear),
        CompareNumber("PreviousInternshipDays", left.PreviousInternshipDays, right.PreviousInternshipDays),
        CompareEmail("Email", left.Email, right.Email),
        ComparePhone("PhoneNumber", left.PhoneNumber, right.PhoneNumber),
        CompareNumber("HealthAidStatus", left.HealthAidStatus, right.HealthAidStatus)
        };
    }

    // Ortak alanları referans öğrenci bilgileriyle karşılaştırma
    private static List<FieldComparisonResult> CompareReferenceFields(
        ComparisonProfile left,
        ComparisonProfile right)
    {
        return new List<FieldComparisonResult>
        {
        CompareText("FullName", left.FullName, right.FullName),
        CompareDigits("IdentityNumber", left.IdentityNumber, right.IdentityNumber),
        CompareNationality("Nationality", left.Nationality, right.Nationality),
        CompareDate("BirthDate", left.BirthDate, right.BirthDate),
        CompareText("StudentNumber", left.StudentNumber, right.StudentNumber),
        CompareText("Address", left.Address, right.Address),
        CompareText("Department", left.Department, right.Department),
        CompareText("AcademicYear", left.AcademicYear, right.AcademicYear),
        CompareNumber("PreviousInternshipDays", left.PreviousInternshipDays, right.PreviousInternshipDays),
        CompareEmail("Email", left.Email, right.Email),
        ComparePhone("PhoneNumber", left.PhoneNumber, right.PhoneNumber),
        CompareNumber("HealthAidStatus", left.HealthAidStatus, right.HealthAidStatus)
        };
    }

    // Farklı modellerdeki ortak alanları karşılaştırma için hazırlama
    private static ComparisonProfile ToProfile(DocumentReadResult value)
    {
        return new ComparisonProfile
        {
            FullName = value.FullName,
            IdentityNumber = value.IdentityNumber,
            Nationality = value.Nationality,
            BirthDate = value.BirthDate,
            StudentNumber = value.StudentNumber,
            Address = value.Address,
            Department = value.Department,
            AcademicYear = value.AcademicYear,
            PreviousInternshipDays = value.PreviousInternshipDays,
            Email = value.Email,
            PhoneNumber = value.PhoneNumber,
            HealthAidStatus = value.HealthAidStatus
        };
    }

    private static ComparisonProfile ToProfile(StudentProfileForm value)
    {
        return new ComparisonProfile
        {
            FullName = value.FullName,
            IdentityNumber = value.IdentityNumber,
            Nationality = value.Nationality,
            BirthDate = value.BirthDate,
            StudentNumber = value.StudentNumber,
            Address = value.Address,
            Department = value.Department,
            AcademicYear = value.AcademicYear,
            PreviousInternshipDays = value.PreviousInternshipDays,
            Email = value.Email,
            PhoneNumber = value.PhoneNumber,
            HealthAidStatus = value.HealthAidStatus
        };
    }

    private static ComparisonProfile ToProfile(Student value)
    {
        return new ComparisonProfile
        {
            FullName = $"{value.FirstName} {value.LastName}".Trim(),
            IdentityNumber = value.IdentityNumber,
            Nationality = value.Nationality,
            BirthDate = value.BirthDate,
            StudentNumber = value.StudentNumber,
            Address = value.Address,
            Department = value.Department,
            AcademicYear = value.AcademicYear,
            PreviousInternshipDays = value.PreviousInternshipDays,
            Email = value.Email,
            PhoneNumber = value.PhoneNumber,
            HealthAidStatus = value.HealthAidStatus
        };
    }

    private static ComparisonProfile ToProfile(TestStudent value)
    {
        return new ComparisonProfile
        {
            FullName = value.FullName,
            IdentityNumber = value.IdentityNumber,
            Nationality = value.Nationality,
            BirthDate = value.BirthDate,
            StudentNumber = value.StudentNumber,
            Address = value.Address,
            Department = value.Department,
            AcademicYear = value.AcademicYear,
            PreviousInternshipDays = value.PreviousInternshipDays,
            Email = value.Email,
            PhoneNumber = value.PhoneNumber,
            HealthAidStatus = value.HealthAidStatus
        };
    }

    // Metin değerlerini düzenleyip karşılaştırma
    private static FieldComparisonResult CompareText(string field, string? left, string? right)
    {
        string firstValue = NormalizeText(left);
        string secondValue = NormalizeText(right);
        return CompareValues(field, left, right, firstValue, secondValue);
    }

    // Kimlik numaralarındaki rakamları karşılaştırma
    private static FieldComparisonResult CompareDigits(string field, string? left, string? right)
    {
        string firstValue = NormalizeDigits(left);
        string secondValue = NormalizeDigits(right);
        return CompareValues(field, left, right, firstValue, secondValue);
    }

    // Uyruk bilgilerini ortak biçime getirip karşılaştırma
    private static FieldComparisonResult CompareNationality(string field, string? left, string? right)
    {
        string firstValue = NormalizeNationality(left);
        string secondValue = NormalizeNationality(right);
        return CompareValues(field, left, right, firstValue, secondValue);
    }

    // E-posta adreslerini karşılaştırma
    private static FieldComparisonResult CompareEmail(string field, string? left, string? right)
    {
        string firstValue = NormalizeEmail(left);
        string secondValue = NormalizeEmail(right);
        return CompareValues(field, left, right, firstValue, secondValue);
    }

    // Telefon numaralarını karşılaştırma
    private static FieldComparisonResult ComparePhone(string field, string? left, string? right)
    {
        string firstValue = NormalizePhone(left);
        string secondValue = NormalizePhone(right);
        return CompareValues(field, left, right, firstValue, secondValue);
    }

    // Tarihleri aynı biçime getirip karşılaştırma
    private static FieldComparisonResult CompareDate(
        string field,
        Nullable<DateTime> left,
        Nullable<DateTime> right)
    {
        string? leftText = null;
        string? rightText = null;

        if (left.HasValue)
        {
            leftText = left.Value.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture);
        }

        if (right.HasValue && right.Value != DateTime.MinValue)
        {
            rightText = right.Value.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture);
        }

        return CompareValues(field, leftText, rightText,
            NormalizeText(leftText), NormalizeText(rightText));
    }

    // Sayısal değerleri karşılaştırma
    private static FieldComparisonResult CompareNumber(
        string field,
        Nullable<int> left,
        Nullable<int> right)
    {
        string? leftText = null;
        string? rightText = null;

        if (left.HasValue)
        {
            leftText = left.Value.ToString(CultureInfo.InvariantCulture);
        }

        if (right.HasValue)
        {
            rightText = right.Value.ToString(CultureInfo.InvariantCulture);
        }

        return CompareValues(field, leftText, rightText,
            NormalizeNumber(leftText), NormalizeNumber(rightText));
    }

    // Eksik veya eşleşmeyen alanın sonucunu belirleme
    private static FieldComparisonResult CompareValues(
        string field,
        string? left,
        string? right,
        string normalizedLeft,
        string normalizedRight)
    {
        string status;
        if (string.IsNullOrWhiteSpace(left))
        {
            status = FieldComparisonStatus.Unreadable;
        }
        else if (string.IsNullOrWhiteSpace(right))
        {
            status = FieldComparisonStatus.FormValueMissing;
        }
        else if (normalizedLeft == normalizedRight)
        {
            status = FieldComparisonStatus.Match;
        }
        else
        {
            status = FieldComparisonStatus.Mismatch;
        }

        return new FieldComparisonResult
        {
            FieldName = field,
            DocumentValue = left,
            FormValue = right,
            Status = status
        };
    }

    // Metindeki boşluk ve büyük küçük harf farklarını düzenleme
    private static string NormalizeText(string? value)
    {
        if (value == null)
        {
            value = "";
        }

        // Noktalama çevresindeki boşlukları silme (ör. "Mah.No : 1" → "Mah.No:1")
        string normalized = Regex.Replace(value, @"\s+", " ");
        normalized = Regex.Replace(normalized, @"\s*([.,:;/()\-])\s*", "$1");
        // Değerin sonundaki noktayı silme, "A.Ş." ile "A.Ş" aynı sayılsın diye
        return normalized.Trim().TrimEnd('.').ToUpper(CultureInfo.GetCultureInfo("tr-TR"));
    }

    // Web adresini "https://" kısmına bakmadan karşılaştırma
    private static FieldComparisonResult CompareWebsite(string field, string? left, string? right)
    {
        return CompareValues(field, left, right, NormalizeWebsite(left), NormalizeWebsite(right));
    }

    // Adresin başındaki "http://", "https://", "www." ve sonundaki "/" kısmını atma
    private static string NormalizeWebsite(string? value)
    {
        string website = NormalizeText(value).ToLowerInvariant();
        website = Regex.Replace(website, @"^https?://", "");
        website = Regex.Replace(website, @"^www\.", "");
        return website.TrimEnd('/');
    }

    // Rakam dışındaki karakterleri kaldırma
    private static string NormalizeDigits(string? value)
    {
        if (value == null)
        {
            value = "";
        }

        return Regex.Replace(value, @"\D", "");
    }

    // E-posta adresini karşılaştırmaya hazırlama
    private static string NormalizeEmail(string? value)
    {
        if (value == null)
        {
            value = "";
        }

        // E-posta adresinde OCR'ın araya eklediği bütün boşlukları kaldırma
        return Regex.Replace(value, @"\s+", "").ToUpperInvariant();
    }

    // Aynı uyruk ifadelerini ortak bir değere çevirme
    private static string NormalizeNationality(string? value)
    {
        string compact = Regex.Replace(NormalizeText(value), @"[^\p{L}\p{N}]", "");

        if (compact == "TC" || compact == "TÜRKİYECUMHURİYETİ")
        {
            return "TC";
        }

        if (compact == "FOREIGN" || compact == "FOREİGN" ||
            compact == "YABANCI" || compact == "YABANCIUYRUKLU")
        {
            return "FOREIGN";
        }

        return compact;
    }

    // Telefon numaralarını karşılaştırma için aynı biçime getirme
    private static string NormalizePhone(string? value)
    {
        string digits = NormalizeDigits(value);

        if (digits.Length == 12 && digits.StartsWith("90"))
        {
            return digits[2..];
        }

        if (digits.Length == 11 && digits.StartsWith("0"))
        {
            return digits[1..];
        }

        return digits;
    }

    // Sayıyı karşılaştırmaya hazırlama
    private static string NormalizeNumber(string? value)
    {
        if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int number))
        {
            return number.ToString(CultureInfo.InvariantCulture);
        }

        return "";
    }

    // Karşılaştırılacak ortak öğrenci bilgilerini tutma
    private class ComparisonProfile
    {
        public string? FullName { get; set; }
        public string? IdentityNumber { get; set; }
        public string? Nationality { get; set; }
        public Nullable<DateTime> BirthDate { get; set; }
        public string? StudentNumber { get; set; }
        public string? Address { get; set; }
        public string? Department { get; set; }
        public string? AcademicYear { get; set; }
        public Nullable<int> PreviousInternshipDays { get; set; }
        public string? Email { get; set; }
        public string? PhoneNumber { get; set; }
        public Nullable<int> HealthAidStatus { get; set; }
    }
}
