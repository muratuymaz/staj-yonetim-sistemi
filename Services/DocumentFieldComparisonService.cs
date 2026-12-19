using System.Globalization;
using System.Text.RegularExpressions;
using StajYonetimSistemi.Models;

namespace StajYonetimSistemi.Services;

public sealed class DocumentFieldComparisonService
{
    // Boş bırakılabilen işyeri alanlarını tanımlama
    private static readonly string[] OptionalFields = { "EmployerFaxNumber", "EmployerWebsite" };

    // Ek-16 mühendis sayısı kuralını profil karşılaştırmasından ayrı denetleme
    public DocumentRuleResult ValidateEngineerCount(DocumentReadResult document)
    {
        ArgumentNullException.ThrowIfNull(document);

        int? count = document.EngineerCount;
        if (!count.HasValue)
        {
            return new DocumentRuleResult
            {
                FieldName = "EngineerCount",
                Status = DocumentRuleStatus.Unreadable,
                Message = "Mühendis sayısı belgeden okunamadı; bilgi kontrol edilmeli.",
                BlocksApproval = true
            };
        }

        if (count.Value < 1)
        {
            return new DocumentRuleResult
            {
                FieldName = "EngineerCount",
                DocumentValue = count.Value,
                Status = DocumentRuleStatus.Error,
                Message = "Mühendis sayısı en az 1 olmalıdır.",
                BlocksApproval = true
            };
        }

        if (count.Value < 5)
        {
            return new DocumentRuleResult
            {
                FieldName = "EngineerCount",
                DocumentValue = count.Value,
                Status = DocumentRuleStatus.Warning,
                Message = "Mühendis sayısı 5'in altında. Mezun olunan mühendislik bölümü sorulup doğrulanmalı.",
                BlocksApproval = false
            };
        }

        return new DocumentRuleResult
        {
            FieldName = "EngineerCount",
            DocumentValue = count.Value,
            Status = DocumentRuleStatus.Valid,
            Message = "Mühendis sayısı kuralı uygun.",
            BlocksApproval = false
        };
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
        ArgumentNullException.ThrowIfNull(document);

        List<DocumentRuleResult> rules = new List<DocumentRuleResult>();
        rules.Add(CheckMustBeEmpty("StudentApproval", "Öğrenci onay kısmı", document.StudentApprovalAreaFilled));
        rules.Add(CheckMustBeEmpty("AdvisorApproval", "Staj danışmanı onay kısmı", document.AdvisorApprovalAreaFilled));
        rules.Add(CheckEmployerFields(document));
        rules.Add(CheckEmployerSignature(document.EmployerSignaturePresent));
        rules.Add(CheckEmployerStamp(document.EmployerStampPresent));
        return rules;
    }

    // Madde 6.3: dönem ve staj tarihlerini, 30 gün önce teslim kuralını kontrol etme
    public List<DocumentRuleResult> ValidateDates(DocumentReadResult document, StudentProfileForm form, DateTime submittedAtUtc)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(form);

        string academicYear = form.AcademicYear;
        if (!string.IsNullOrWhiteSpace(document.AcademicYear))
        {
            academicYear = document.AcademicYear;
        }

        DateTime startDate = form.InternshipStartDate;
        if (document.InternshipStartDate != null)
        {
            startDate = document.InternshipStartDate.Value;
        }

        DateTime endDate = form.InternshipEndDate;
        if (document.InternshipEndDate != null)
        {
            endDate = document.InternshipEndDate.Value;
        }

        List<DocumentRuleResult> rules = new List<DocumentRuleResult>();

        if (AcademicYearValidator.IsValid(academicYear, startDate, endDate))
        {
            rules.Add(new DocumentRuleResult
            {
                FieldName = "AcademicYearPeriod",
                Status = DocumentRuleStatus.Valid,
                Message = $"Öğretim yılı ({academicYear}) staj tarihleriyle uyumlu.",
                BlocksApproval = false
            });
        }
        else
        {
            rules.Add(new DocumentRuleResult
            {
                FieldName = "AcademicYearPeriod",
                Status = DocumentRuleStatus.Error,
                Message = $"Öğretim yılı ({academicYear}) ile staj tarihleri uyumlu değil. " +
                          "Yıllar ardışık olmalı (örn. 2025-2026 Bahar) ve staj seçilen dönemin içinde kalmalı.",
                BlocksApproval = true
            });
        }

        string? deadlineError = StudentProfileService.GetDocumentDeadlineError(startDate, submittedAtUtc);
        if (deadlineError == null)
        {
            rules.Add(new DocumentRuleResult
            {
                FieldName = "SubmissionDeadline",
                Status = DocumentRuleStatus.Valid,
                Message = "Belge staj başlangıcından en az 30 gün önce teslim ediliyor.",
                BlocksApproval = false
            });
        }
        else
        {
            rules.Add(new DocumentRuleResult
            {
                FieldName = "SubmissionDeadline",
                Status = DocumentRuleStatus.Error,
                Message = deadlineError,
                BlocksApproval = true
            });
        }

        return rules;
    }

    // Öğrenci ve danışman onay kutularının boş olduğunu kontrol etme
    private static DocumentRuleResult CheckMustBeEmpty(string field, string name, bool? filled)
    {
        if (filled == null)
        {
            return new DocumentRuleResult
            {
                FieldName = field,
                Status = DocumentRuleStatus.Unreadable,
                Message = $"{name} belgede bulunamadı; admin tarafından kontrol edilmeli.",
                BlocksApproval = false
            };
        }

        if (filled == true)
        {
            return new DocumentRuleResult
            {
                FieldName = field,
                Status = DocumentRuleStatus.Error,
                Message = $"{name} boş olmalı, ancak belgede doldurulmuş.",
                BlocksApproval = true
            };
        }

        return new DocumentRuleResult
        {
            FieldName = field,
            Status = DocumentRuleStatus.Valid,
            Message = $"{name} boş.",
            BlocksApproval = false
        };
    }

    // İşveren veya yetkilinin adı, unvanı, e-postası ve telefonunun dolu olduğuna bakma
    private static DocumentRuleResult CheckEmployerFields(DocumentReadResult document)
    {
        Dictionary<string, string> names = new Dictionary<string, string>
        {
            { "EmployerOrAuthorizedPerson", "adı soyadı" },
            { "EmployerTitle", "görev/unvanı" },
            { "EmployerContactEmail", "e-posta adresi" },
            { "EmployerContactPhone", "telefon numarası" }
        };

        List<string> emptyNames = new List<string>();
        foreach (var item in names)
        {
            if (document.EmptyFields.Contains(item.Key))
            {
                emptyNames.Add(item.Value);
            }
        }

        if (emptyNames.Count > 0)
        {
            return new DocumentRuleResult
            {
                FieldName = "EmployerSection",
                Status = DocumentRuleStatus.Error,
                Message = "İşveren kısmında boş alan var: " + string.Join(", ", emptyNames) + ".",
                BlocksApproval = true
            };
        }

        // Başlığı okunamayan alanı dolu saymadan admine kontrol ettirme
        List<string> uncheckedNames = new List<string>();
        foreach (var item in names)
        {
            if (document.UncheckedEmployerFields.Contains(item.Key))
            {
                uncheckedNames.Add(item.Value);
            }
        }

        if (uncheckedNames.Count > 0)
        {
            return new DocumentRuleResult
            {
                FieldName = "EmployerSection",
                Status = DocumentRuleStatus.Warning,
                Message = "İşveren kısmında kontrol edilemeyen alan var: " + string.Join(", ", uncheckedNames) +
                    "; admin belge üzerinde kontrol etmeli.",
                BlocksApproval = false
            };
        }

        return new DocumentRuleResult
        {
            FieldName = "EmployerSection",
            Status = DocumentRuleStatus.Valid,
            Message = "İşveren kısmındaki alanlarda boş bulunmadı.",
            BlocksApproval = false
        };
    }

    private static DocumentRuleResult CheckEmployerSignature(bool? present)
    {
        if (present == null)
        {
            return new DocumentRuleResult
            {
                FieldName = "EmployerSignature",
                Status = DocumentRuleStatus.Unreadable,
                Message = "İşveren imza alanı bulunamadı; admin tarafından kontrol edilmeli.",
                BlocksApproval = false
            };
        }

        if (present == false)
        {
            return new DocumentRuleResult
            {
                FieldName = "EmployerSignature",
                Status = DocumentRuleStatus.Error,
                Message = "İşveren imza/kaşe alanı boş. Belge işyerine imzalatılmalı.",
                BlocksApproval = true
            };
        }

        return new DocumentRuleResult
        {
            FieldName = "EmployerSignature",
            Status = DocumentRuleStatus.Valid,
            Message = "İşveren imza alanı dolu.",
            BlocksApproval = false
        };
    }

    // Kaşe imzadan güvenilir şekilde ayrılamadığı için yalnızca uyarı olarak raporlama
    private static DocumentRuleResult CheckEmployerStamp(bool? present)
    {
        if (present == true)
        {
            return new DocumentRuleResult
            {
                FieldName = "EmployerStamp",
                Status = DocumentRuleStatus.Valid,
                Message = "İmza alanında kaşe bulundu.",
                BlocksApproval = false
            };
        }

        return new DocumentRuleResult
        {
            FieldName = "EmployerStamp",
            Status = present == null ? DocumentRuleStatus.Unreadable : DocumentRuleStatus.Warning,
            Message = "Kaşe tespit edilemedi; admin belge üzerinde kontrol etmeli.",
            BlocksApproval = false
        };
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
