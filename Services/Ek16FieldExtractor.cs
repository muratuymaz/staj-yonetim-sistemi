using System.Globalization;
using System.Text.RegularExpressions;
using StajYonetimSistemi.Models;

namespace StajYonetimSistemi.Services;

public sealed class Ek16FieldExtractor
{
    // Belge alanlarını ayırmak için kullanılan başlıkları tutma
    private static readonly string[] Labels =
    [
        "T.C. KİMLİK NO / UYRUĞU", "T.C. KİMLİK NO/UYRUĞU", "ADI SOYADI",
        "DOĞUM TARİHİ", "ÖĞRENCİ NUMARASI", "BÖLÜMÜ",
        "DAHA ÖNCE YAPTIĞI STAJ GÜN SAYISI", "ÖĞRETİM YILI",
        "E-POSTA ADRESİ / TELEFON NO", "E-POSTA ADRESİ/TELEFON NO",
        "İKAMETGÂH ADRESİ", "SAĞLIK YARDIM STATÜSÜ",
        "STAJ BAŞLAMA TARİHİ", "STAJ BİTİŞ TARİHİ", "STAJ GÜN SAYISI",
        "STAJ YAPILAN YERİN ADI", "STAJ YAPILAN YERİN", "STAJ YAPILAN YER",
        "İŞVEREN VEYA YETKİLİNİN ADI SOYADI", "İŞVEREN VEYA YETKİLİNİN", "TELEFON NO",
        "FAX NO", "FAKS NO", "E-POSTA ADRESİ", "WEB ADRESİ", "HAFTA SONU",
        "ÇALIŞAN SAYISI", "MÜHENDİS SAYISI", "ÜCRET ALIYOR",
        "YURTDIŞI STAJIMI", "YURT DIŞI STAJI", "HİZMET ALANI",
        "ADRES BİLGİSİ", "GÖREV/UNVANI", "GÖREV UNVANI", "İMZA/KAŞE", "OCR ALAN SINIRI",
        "ÖĞRENCİNİN ONAYI", "STAJ DANIŞMANI ONAYI"
    ];

    // Boş olup olmadığı kontrol edilen alanları ve başlıklarını tanımlama
    private static readonly Dictionary<string, string[]> StudentFields = new Dictionary<string, string[]>
    {
        { "IdentityNumber", new[] { "T.C. KİMLİK NO / UYRUĞU", "T.C. KİMLİK NO/UYRUĞU" } },
        { "FullName", new[] { "ADI SOYADI" } },
        { "BirthDate", new[] { "DOĞUM TARİHİ" } },
        { "StudentNumber", new[] { "ÖĞRENCİ NUMARASI" } },
        { "Department", new[] { "BÖLÜMÜ" } },
        { "PreviousInternshipDays", new[] { "DAHA ÖNCE YAPTIĞI STAJ GÜN SAYISI" } },
        { "AcademicYear", new[] { "ÖĞRETİM YILI" } },
        { "Email", new[] { "E-POSTA ADRESİ / TELEFON NO", "E-POSTA ADRESİ/TELEFON NO" } },
        { "PhoneNumber", new[] { "E-POSTA ADRESİ / TELEFON NO", "E-POSTA ADRESİ/TELEFON NO" } },
        { "Address", new[] { "İKAMETGÂH ADRESİ", "İKAMETGAH ADRESİ" } }
    };

    private static readonly Dictionary<string, string[]> WorkplaceFields = new Dictionary<string, string[]>
    {
        { "WorkplaceName", new[] { "STAJ YAPILAN YERİN ADI", "STAJ YAPILAN YERİN", "STAJ YAPILAN YER" } },
        { "InternshipStartDate", new[] { "STAJ BAŞLAMA TARİHİ" } },
        { "InternshipEndDate", new[] { "STAJ BİTİŞ TARİHİ" } },
        { "InternshipDayCount", new[] { "STAJ GÜN SAYISI" } },
        { "EmployerPhoneNumber", new[] { "TELEFON NO" } },
        { "EmployerFaxNumber", new[] { "FAX NO", "FAKS NO" } },
        { "EmployerEmail", new[] { "E-POSTA ADRESİ" } },
        { "EmployerWebsite", new[] { "WEB ADRESİ" } },
        { "EmployeeCount", new[] { "ÇALIŞAN SAYISI" } },
        { "EngineerCount", new[] { "MÜHENDİS SAYISI" } },
        { "WeekendWork", new[] { "HAFTA SONU" } },
        { "ReceivesPay", new[] { "ÜCRET ALIYOR" } }
    };

    // Şartnameye göre tamamen dolu olması gereken işveren alanlarını tanımlama
    private static readonly Dictionary<string, string[]> EmployerFields = new Dictionary<string, string[]>
    {
        { "EmployerOrAuthorizedPerson", new[] { "ADI SOYADI" } },
        { "EmployerTitle", new[] { "GÖREV/UNVANI", "GÖREV UNVANI" } },
        { "EmployerContactEmail", new[] { "E-POSTA ADRESİ" } },
        { "EmployerContactPhone", new[] { "TELEFON NO" } }
    };

    // Word belgesinde boş ve işaretli kutu olarak yazılabilen karakterleri tanımlama
    private const string EmptyBoxes = "□☐0OoD";
    private const string CheckedBoxes = "☑☒✓✔✗✘XxV";

    // El yazısında rakamla karışan harfleri ve karşılıklarını tanımlama
    private static readonly Dictionary<char, char> DigitLookalikes = new Dictionary<char, char>
    {
        { 'O', '0' }, { 'o', '0' }, { 'D', '0' }, { '○', '0' },
        { 'I', '1' }, { 'l', '1' }, { '|', '1' },
        { 'Z', '2' }, { 'z', '2' },
        { 'S', '5' }, { 's', '5' },
        { 'b', '6' }, { 'T', '7' }, { 'B', '8' },
        { 'g', '9' }, { 'q', '9' }
    };

    // Adrese taşan sağlık seçeneklerini ayırmak için seçenek başlangıcını tanımlama
    private const string HealthAidOptionPattern = @"\d\s*[-–]\s*(?:Sosyal|Genel|Anne|Bağ|Emekli|Herhangi)";

    // Kabul edilen tarih biçimlerini belirleme
    private static readonly string[] DateFormats =
        ["d.M.yyyy", "dd.MM.yyyy", "d/M/yyyy", "dd/MM/yyyy", "yyyy-MM-dd"];
    private static readonly CultureInfo TurkishCulture = CultureInfo.GetCultureInfo("tr-TR");

    // Okuyucunun döndürdüğü metni ve görüntü kontrollerini birlikte işleme
    public DocumentReadResult Extract(DocumentTextResult content, int documentId)
    {
        DocumentReadResult result = Extract(content.Text, documentId, content.PositionedText,
            content.HealthAidStatus, content.HealthAidImageChecked);

        string normalizedText = content.PositionedText == null
            ? NormalizeDocumentText(content.Text)
            : PreparePositionedText(content.PositionedText);
        result.EmptyFields = FindEmptyFields(normalizedText);
        result.UncheckedEmployerFields = FindUncheckedEmployerFields(normalizedText);

        // "BÖLÜMÜ" başlığı okunamadıysa bölümü tek başına duran satırdan alma
        if (string.IsNullOrWhiteSpace(result.Department) && content.PositionedText != null)
        {
            result.Department = FindDepartmentLine(content.Text);
        }

        // Görüntüden yapılan onay ve imza/kaşe kontrollerini sonuca aktarma
        if (content.Approval != null)
        {
            result.StudentApprovalAreaFilled = content.Approval.StudentApprovalFilled;
            result.AdvisorApprovalAreaFilled = content.Approval.AdvisorApprovalFilled;
            result.EmployerSignaturePresent = content.Approval.EmployerSignaturePresent;
            result.EmployerStampPresent = content.Approval.EmployerStampPresent;
        }

        // DOCX'te konum bilgisi yoktur, onay kutularına metin üzerinden bakma
        if (content.PositionedText == null)
        {
            ReadApprovalAreasFromText(normalizedText, result);
        }
        return result;
    }

    // Ek-16 metnindeki bilgileri okuma
    public DocumentReadResult Extract(string text, int documentId, string? positionedText = null, int? visualHealthAidStatus = null, bool healthAidImageChecked = false)
    {
        // OCR çıktısında alanları sayfadaki satır ve sütun sırasına göre okuma
        string normalizedText = positionedText == null
            ? NormalizeDocumentText(text)
            : PreparePositionedText(positionedText);

        var result = new DocumentReadResult
        {
            DocumentId = documentId,
            FullName = ReadValue(normalizedText, "ADI SOYADI"),
            StudentNumber = ReadValue(normalizedText, "ÖĞRENCİ NUMARASI"),
            Department = ReadValue(normalizedText, "BÖLÜMÜ"),
            Address = ReadValue(normalizedText, "İKAMETGÂH ADRESİ", "İKAMETGAH ADRESİ"),
            AcademicYear = ReadValue(normalizedText, "ÖĞRETİM YILI"),
            BirthDate = ReadDate(normalizedText, "DOĞUM TARİHİ"),
            InternshipStartDate = ReadDate(normalizedText, "STAJ BAŞLAMA TARİHİ"),
            InternshipEndDate = ReadDate(normalizedText, "STAJ BİTİŞ TARİHİ"),
            EngineerCount = ReadInteger(normalizedText, "MÜHENDİS SAYISI"),
            WorkplaceName = ReadWorkplaceValue(normalizedText, "STAJ YAPILAN YERİN ADI", "STAJ YAPILAN YERİN", "STAJ YAPILAN YER"),
            EmployerOrAuthorizedPerson = ReadWorkplaceValue(normalizedText, "İŞVEREN VEYA YETKİLİNİN ADI SOYADI", "İŞVEREN VEYA YETKİLİNİN"),
            EmployerPhoneNumber = ReadWorkplaceValue(normalizedText, "TELEFON NO"),
            EmployerFaxNumber = ReadWorkplaceValue(normalizedText, "FAX NO", "FAKS NO"),
            EmployerEmail = ReadWorkplaceValue(normalizedText, "E-POSTA ADRESİ"),
            EmployerWebsite = ReadWorkplaceValue(normalizedText, "WEB ADRESİ"),
            EmployeeCount = ReadWorkplaceInteger(normalizedText, "ÇALIŞAN SAYISI"),
            WeekendWork = ReadWorkplaceChoice(normalizedText, "HAFTA SONU"),
            ReceivesPay = ReadWorkplaceChoice(normalizedText, "ÜCRET ALIYOR")
        };

        ReadIdentityAndNationality(normalizedText, result);
        ReadInternshipCounts(normalizedText, result);
        ReadContactDetails(normalizedText, result);
        ReadHealthAidStatus(normalizedText, result);

        // Görüntüden okunan sağlık kutusu sonucunu metinden okunan sonucun yerine kullanma
        if (healthAidImageChecked)
        {
            result.HealthAidStatus = visualHealthAidStatus;
        }

        // Görüntüden okunan belgede komşu satıra kayan bilgileri düzeltme
        if (positionedText != null)
        {
            result.Address = RemoveHealthAidText(result.Address);
            ReadMisalignedFields(positionedText, result);
        }
        return result;
    }

    // Tek başına satırda duran ve "Mühendisliği" ile biten bölüm adını bulma
    private static string FindDepartmentLine(string text)
    {
        foreach (string line in text.Split('\n'))
        {
            Match match = Regex.Match(line.Trim(), @"^[\p{L}]+(\s[\p{L}]+)*\s+Mühendisliği$", RegexOptions.IgnoreCase);
            if (match.Success)
            {
                return match.Value;
            }
        }
        return "";
    }

    // Değeri boş alanları listeleme, başlığı bulunamayanı okunamadı sayma
    private static List<string> FindEmptyFields(string text)
    {
        List<string> emptyFields = new List<string>();
        string studentText = StudentSection(text);
        string workplaceText = SectionAfter(text, "STAJ YAPILAN YER");
        string employerText = SectionAfter(text, "İŞVEREN VEYA YETKİLİNİN");

        AddEmptyFields(studentText, StudentFields, emptyFields);
        AddEmptyFields(workplaceText, WorkplaceFields, emptyFields);
        if (employerText.Length > 0)
        {
            AddEmptyFields(employerText, EmployerFields, emptyFields);
        }
        return emptyFields;
    }

    // Başlığı bulunamayan işveren alanlarını boş veya dolu saymadan listeleme
    private static List<string> FindUncheckedEmployerFields(string text)
    {
        List<string> uncheckedFields = new List<string>();
        string employerText = SectionAfter(text, "İŞVEREN VEYA YETKİLİNİN");

        foreach (KeyValuePair<string, string[]> field in EmployerFields)
        {
            if (employerText.Length == 0 || FindLabel(employerText, field.Value) == null)
            {
                uncheckedFields.Add(field.Key);
            }
        }
        return uncheckedFields;
    }

    private static void AddEmptyFields(string text, Dictionary<string, string[]> fields, List<string> emptyFields)
    {
        foreach (KeyValuePair<string, string[]> field in fields)
        {
            if (FindLabel(text, field.Value) != null && ReadRawValue(text, field.Value).Length == 0)
            {
                emptyFields.Add(field.Key);
            }
        }
    }

    // Başlıktan itibaren metnin geri kalanını alma, başlık yoksa boş döndürme
    private static string SectionAfter(string text, string label)
    {
        int start = FindSectionStart(text, label);
        return start >= 0 ? text.Substring(start) : "";
    }

    // Öğrenci bölümünü işyeri başlığına kadar alma
    private static string StudentSection(string text)
    {
        int workplaceStart = FindSectionStart(text, "STAJ YAPILAN YER");
        return workplaceStart >= 0 ? text.Substring(0, workplaceStart) : text;
    }

    // Aynı başlıklar karışmasın diye işyeri bölümünü ayrı alma
    private static string WorkplaceSection(string text)
    {
        int workplaceStart = FindSectionStart(text, "STAJ YAPILAN YER");
        return workplaceStart >= 0 ? text.Substring(workplaceStart) : text;
    }

    // Bölüm başlığının metindeki yerini bulma, bulunamazsa -1 döndürme
    private static int FindSectionStart(string text, string label)
    {
        Match match = Regex.Match(text, LabelPattern(label),
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        return match.Success ? match.Index : -1;
    }

    // DOCX'te öğrenci ve danışman onay kutularında etiketler dışında yazı olup olmadığını bulma
    private static void ReadApprovalAreasFromText(string text, DocumentReadResult result)
    {
        Match studentStart = Regex.Match(text, @"arz\s+ederim", RegexOptions.IgnoreCase);
        Match note = Regex.Match(text, @"ÖNEMLİ\s+NOT", RegexOptions.IgnoreCase);
        if (!studentStart.Success || !note.Success || note.Index < studentStart.Index)
            return;

        // Öğrenci ve danışman kutularındaki basılı yazıları tanımlama
        int boxesStart = studentStart.Index + studentStart.Length;
        string boxes = text.Substring(boxesStart, note.Index - boxesStart);
        Match advisorStart = Regex.Match(boxes, @"(?<![\p{L}])Adı\s*:");
        if (!advisorStart.Success)
            return;

        result.StudentApprovalAreaFilled = HasTextBesideLabels(boxes.Substring(0, advisorStart.Index));
        result.AdvisorApprovalAreaFilled = HasTextBesideLabels(boxes.Substring(advisorStart.Index));
    }

    private static bool HasTextBesideLabels(string text)
    {
        string rest = Regex.Replace(text, @"(?<![\p{L}])(Tarih|[İi]mza|Adı|Soyadı)(?![\p{L}])", "");
        return Regex.IsMatch(rest, @"[\p{L}\p{N}]");
    }

    // Komşu satırlara kayan öğrenci bilgilerini yalnızca öğrenci bölümünde arayıp düzeltme
    private static void ReadMisalignedFields(string positionedText, DocumentReadResult result)
    {
        string[] lines = positionedText.Split('\n');
        int workplaceLine = FindLine(lines, @"STAJ\s+YAPILAN\s+YER");

        // Öğrenci bölümünü işyeri başlığına kadar olan satırlardan alma
        List<string> studentLines = new List<string>();
        for (int index = 0; index < lines.Length; index++)
        {
            if (workplaceLine >= 0 && index >= workplaceLine)
            {
                break;
            }
            studentLines.Add(lines[index]);
        }
        string studentText = string.Join("\n", studentLines);

        FixIdentityNumber(studentText, result);
        FixDepartmentAndAcademicYear(result);
        FixContactDetails(lines, workplaceLine, result);
        FixSplitAddress(lines, result);
    }

    // Başlığı verilen kalıba uyan ilk satırın sırasını bulma, yoksa -1 döndürme
    private static int FindLine(string[] lines, string pattern)
    {
        for (int index = 0; index < lines.Length; index++)
        {
            if (Regex.IsMatch(lines[index], pattern, RegexOptions.IgnoreCase))
            {
                return index;
            }
        }
        return -1;
    }

    // Kimlik numarası okunamadıysa "T.C. KİMLİK NO/12345678901" biçimindeki satırdan okuma
    private static void FixIdentityNumber(string studentText, DocumentReadResult result)
    {
        if (!string.IsNullOrWhiteSpace(result.IdentityNumber))
        {
            return;
        }

        Match identity = Regex.Match(JoinSpacedDigits(studentText),
            @"T\s*\.?\s*C\s*\.?\s+KİMLİK\s+NO\s*/\s*(\d{11})(?!\d)\s*(Foreign|Yabancı|TC)?", RegexOptions.IgnoreCase);
        if (!identity.Success)
        {
            return;
        }

        // 99 ile başlayan numarayı yabancı uyruklu sayma
        string number = identity.Groups[1].Value;
        string nationality = number.StartsWith("99") ? "Foreign" : "TC";
        if (IdentityNumberValidator.IsValid(number, nationality))
        {
            result.IdentityNumber = number;
            result.Nationality = nationality;
        }
    }

    // Bölüm değerine karışan "UYRUĞU" kelimesini ve öğretim yılından sonraki fazlalıkları silme
    private static void FixDepartmentAndAcademicYear(DocumentReadResult result)
    {
        if (!string.IsNullOrEmpty(result.Department))
        {
            result.Department = Regex.Replace(result.Department, @"\s+UYRUĞU\s*$", "", RegexOptions.IgnoreCase).Trim();
        }

        if (!string.IsNullOrEmpty(result.AcademicYear))
        {
            // Yalnızca "2025-2026 Bahar" kısmını alma
            Match academicYear = Regex.Match(result.AcademicYear, @"^\d{4}\s*-\s*\d{4}\s+(Güz|Bahar|Yaz)\b", RegexOptions.IgnoreCase);
            if (academicYear.Success)
            {
                result.AcademicYear = academicYear.Value;
            }
        }
    }

    // Öğrencinin iletişim satırının bir üstü ve bir altı dahil e-posta ve telefonu arama
    private static void FixContactDetails(string[] lines, int workplaceLine, DocumentReadResult result)
    {
        int contactLine = FindLine(lines, @"E\s*-\s*POSTA\s+ADRESİ\s*/\s*TELEFON\s+NO");
        if (contactLine < 0 || (workplaceLine >= 0 && contactLine >= workplaceLine))
        {
            return;
        }

        // İletişim satırının bir üstünden başlayarak üç satır alma
        List<string> nearbyLines = new List<string>();
        int firstLine = Math.Max(0, contactLine - 1);
        for (int index = firstLine; index < firstLine + 3 && index < lines.Length; index++)
        {
            nearbyLines.Add(lines[index]);
        }
        string nearby = string.Join(" ", nearbyLines);

        // Tek e-posta veya telefon bulunursa öğrenciye ait olduğundan emin olma
        MatchCollection emails = Regex.Matches(JoinSpacedEmail(nearby), @"[\w.+-]+@[\w.-]+\.[A-Za-z]{2,}");
        MatchCollection phones = Regex.Matches(nearby, @"(?<!\d)(?:\+?90\s*)?0?5\d[\d\s()/-]{8,15}(?!\d)");
        if (emails.Count == 1)
        {
            result.Email = emails[0].Value;
        }
        if (phones.Count == 1)
        {
            result.PhoneNumber = phones[0].Value.Trim();
        }
    }

    // Adres başlığı adresin ortasına düşerse üst ve alt parçaları birleştirme
    private static void FixSplitAddress(string[] lines, DocumentReadResult result)
    {
        int addressLine = FindLine(lines, @"İKAMETG[ÂA]H\s+ADRESİ");
        bool addressIsHealthAidText = Regex.IsMatch(result.Address ?? "", "^" + HealthAidOptionPattern, RegexOptions.IgnoreCase);
        if (addressLine <= 0 || addressLine + 1 >= lines.Length || !addressIsHealthAidText)
        {
            return;
        }

        string before = lines[addressLine - 1].Split("OCR ALAN SINIRI")[0].Trim();
        string after = lines[addressLine + 1].Split("OCR ALAN SINIRI")[0].Trim();

        // Üst parçanın rakam, alt parçanın il/ilçe gibi tek kelime olduğuna bakma
        bool beforeLooksLikeAddress = Regex.IsMatch(before, @"\d") && !Regex.IsMatch(before, @"^\d\s*[-–]");
        bool afterLooksLikeCity = Regex.IsMatch(after, @"^[\p{L}]+$") && after.Length > 2;
        if (beforeLooksLikeAddress && afterLooksLikeCity)
        {
            result.Address = before + " " + after;
        }
        else
        {
            result.Address = "";
        }
    }

    // Adresin sonuna taşan sağlık yardımı seçenek metnini (ör. "2- Anne-Baba ...") kesme
    private static string RemoveHealthAidText(string? address)
    {
        string[] parts = Regex.Split(address ?? "", @"\s+" + HealthAidOptionPattern, RegexOptions.IgnoreCase);
        return parts[0].Trim();
    }

    // OCR'ın aralıklı okuduğu rakamları birleştirme (ör. "123 456 789 50" → "12345678950")
    private static string JoinSpacedDigits(string value)
    {
        return Regex.Replace(value, @"(?<=\d) +(?=\d)", "");
    }

    // OCR'ın e-postada "@" ve nokta çevresine eklediği boşlukları silme
    private static string JoinSpacedEmail(string value)
    {
        return Regex.Replace(value, @"\s*([@.])\s*", "$1");
    }

    // Kimlik numarasını ve uyruk bilgisini okuma
    private static void ReadIdentityAndNationality(string text, DocumentReadResult result)
    {
        string value = ReadValue(text, "T.C. KİMLİK NO / UYRUĞU", "T.C. KİMLİK NO/UYRUĞU");
        Match identity = Regex.Match(JoinSpacedDigits(value), @"(?<!\d)\d{11}(?!\d)");

        if (value.Contains("yabancı", StringComparison.OrdinalIgnoreCase) ||
            identity.Success && identity.Value.StartsWith("99"))
        {
            result.Nationality = "Foreign";
        }
        // Numara geçersiz olsa da "T.C." veya "/TC" yazılmışsa uyruğu okuma
        else if (value.Contains("T.C.", StringComparison.OrdinalIgnoreCase) || identity.Success ||
                 Regex.IsMatch(value, @"(^|[/\s])TC($|\s)", RegexOptions.IgnoreCase))
        {
            result.Nationality = "TC";
        }

        if (identity.Success &&
            IdentityNumberValidator.IsValid(identity.Value, result.Nationality))
        {
            result.IdentityNumber = identity.Value;
        }
    }

    // Önceki ve bu staja ait gün sayılarını ayrı okuma
    private static void ReadInternshipCounts(string text, DocumentReadResult result)
    {
        string previousDays = FixHandwrittenDigits(ReadValue(text, "DAHA ÖNCE YAPTIĞI STAJ GÜN SAYISI"));
        if (int.TryParse(previousDays, NumberStyles.Integer, TurkishCulture, out int parsedPreviousDays))
        {
            result.PreviousInternshipDays = parsedPreviousDays;
        }

        string totalDays = FixHandwrittenDigits(ReadValue(text, "STAJ GÜN SAYISI"));
        if (int.TryParse(totalDays, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsedTotalDays))
        {
            result.InternshipDayCount = parsedTotalDays;
        }
    }

    // E-posta ve telefon bilgilerini okuma
    private static void ReadContactDetails(string text, DocumentReadResult result)
    {
        string value = ReadValue(text, "E-POSTA ADRESİ / TELEFON NO", "E-POSTA ADRESİ/TELEFON NO");
        Match email = Regex.Match(JoinSpacedEmail(value), @"[\w.+-]+@[\w.-]+\.[A-Za-z]{2,}");
        Match phone = Regex.Match(value, @"(?:\+?90\s*)?0?\d[\d\s()/-]{8,15}");

        if (email.Success)
        {
            result.Email = email.Value;
        }
        if (phone.Success)
        {
            result.PhoneNumber = Regex.Replace(phone.Value, @"\s+", " ").Trim(' ', '/', '-');
        }
    }

    // İşaretlenen sağlık yardımı seçeneğini okuma
    private static void ReadHealthAidStatus(string text, DocumentReadResult result)
    {
        result.HealthAidStatus = DetectHealthAidFromText(ReadValue(text, "SAĞLIK YARDIM STATÜSÜ"));
    }

    // Tarih bilgisini bilinen biçimlerden biriyle okuma
    private static DateTime? ReadDate(string text, params string[] labels)
    {
        if (DateTime.TryParseExact(
            ReadValue(text, labels), DateFormats, TurkishCulture, DateTimeStyles.None, out DateTime date))
        {
            return date;
        }

        return null;
    }

    // Etiketin ardından gelen mühendis sayısını okuma
    private static int? ReadInteger(string text, params string[] labels)
    {
        string value = FixHandwrittenDigits(ReadValue(text, labels));
        Match match = Regex.Match(value, @"^\s*(\d+)\b");

        return match.Success &&
               int.TryParse(match.Groups[1].Value, NumberStyles.Integer,
                   CultureInfo.InvariantCulture, out int result)
            ? result
            : null;
    }

    // Boş bırakılabilen alanı okuma
    private static string? ReadOptionalValue(string text, params string[] labels)
    {
        string value = ReadValue(text, labels);
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }

    // Aynı başlıkların öğrenci ve işveren bölümlerinde karışmasını önleme
    private static string? ReadWorkplaceValue(string text, params string[] labels)
    {
        return ReadOptionalValue(WorkplaceSection(text), labels);
    }

    // Sayı alanında harf sanılan tek karakterli rakamı düzeltme (ör. "b" → 6)
    private static string FixHandwrittenDigits(string value)
    {
        string trimmed = value.Trim();
        int space = trimmed.IndexOf(' ');
        string firstWord = space < 0 ? trimmed : trimmed.Substring(0, space);
        string rest = space < 0 ? "" : trimmed.Substring(space);
        if (firstWord.Length == 0)
            return value;

        bool hasDigit = false;
        foreach (char letter in firstWord)
        {
            if (char.IsDigit(letter))
                hasDigit = true;
            else if (!DigitLookalikes.ContainsKey(letter))
                return value;
        }
        if (!hasDigit && firstWord.Length > 1)
            return value;

        string digits = "";
        foreach (char letter in firstWord)
        {
            digits += char.IsDigit(letter) ? letter : DigitLookalikes[letter];
        }
        return digits + rest;
    }

    // İşyeri bölümündeki sayıyı okuma
    private static int? ReadWorkplaceInteger(string text, params string[] labels)
    {
        return ReadInteger(WorkplaceSection(text), labels);
    }

    // E/H sorularındaki açıklama metninden seçilen cevabı ayırma
    private static string? ReadWorkplaceChoice(string text, params string[] labels)
    {
        string? value = ReadWorkplaceValue(text, labels);
        MatchCollection choices = Regex.Matches(value ?? "", @"(?<![\p{L}])([EH])(?![\p{L}])",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        return choices.Count == 0 ? null : choices[choices.Count - 1].Groups[1].Value.ToUpperInvariant();
    }

    // Belge metnindeki başlık ve boşluk farklılıklarını düzenleme
    private static string NormalizeDocumentText(string text)
    {
        string normalized = Regex.Replace(text, @"\s*/\s*", "/");
        normalized = Regex.Replace(normalized, @"\s+", " ").Trim();
        return Regex.Replace(normalized, @"TARİH\s+İ\b", "TARİHİ", RegexOptions.IgnoreCase);
    }

    // Konumlu OCR metninde başlık ile değeri arasındaki "OCR ALAN SINIRI" işaretini kaldırma
    private static string PreparePositionedText(string text)
    {
        string normalized = NormalizeDocumentText(text);
        normalized = Regex.Replace(normalized, @"\bE\s*-\s*POSTA\b", "E-POSTA", RegexOptions.IgnoreCase);

        // Kısa başlık uzun başlığın parçası olarak eşleşmesin diye uzunları önce işleme
        foreach (string label in Labels.OrderByDescending(item => item.Length))
        {
            if (label == "OCR ALAN SINIRI")
            {
                continue;
            }

            // Başlık ile değer arasındaki OCR alan sınırını silme
            string pattern = $@"(?<![\p{{L}}])({LabelPattern(label)})(?![\p{{L}}])\s*(\(\s*\*\s*\))?\s*OCR ALAN SINIRI\s*";
            normalized = Regex.Replace(normalized, pattern, "$1 $2 ", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        }
        return normalized;
    }

    // Başlıklar arasındaki değeri bulma, okunamayan yazı işaretini boş döndürme
    private static string ReadValue(string text, params string[] labels)
    {
        string value = ReadRawValue(text, labels);
        if (value == Ek16TableReader.UnreadableInkMarker)
        {
            return "";
        }
        return value;
    }

    // Başlıklar arasındaki değeri işaretlere dokunmadan bulma
    private static string ReadRawValue(string text, params string[] labels)
    {
        Match? selected = FindLabel(text, labels);
        if (selected is null)
        {
            return "";
        }

        int valueStart = selected.Index + selected.Length;
        int valueEnd = text.Length;
        foreach (string label in Labels)
        {
            Match next = Regex.Match(
                text.Substring(valueStart),
                $@"(?<![\p{{L}}]){LabelPattern(label)}(?![\p{{L}}])",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

            if (next.Success)
            {
                valueEnd = Math.Min(valueEnd, valueStart + next.Index);
            }
        }

        return text.Substring(valueStart, valueEnd - valueStart).Trim(' ', ':', '-', '–', '—', '.', '\t');
    }

    // Verilen başlıklardan metinde ilk geçenini bulma, hiçbiri yoksa null döndürme
    private static Match? FindLabel(string text, params string[] labels)
    {
        Match? selected = null;
        foreach (string label in labels)
        {
            string prefix = "";
            if (label == "STAJ GÜN SAYISI")
            {
                prefix = @"(?<!DAHA ÖNCE YAPTIĞI )";
            }
            Match match = Regex.Match(
                text,
                $@"{prefix}(?<![\p{{L}}]){LabelPattern(label)}(?![\p{{L}}])\s*[:：-]?\s*",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

            if (match.Success && (selected is null || match.Index < selected.Index ||
                (match.Index == selected.Index && match.Length > selected.Length)))
            {
                selected = match;
            }
        }

        return selected;
    }

    // Başlıkları arama için uygun biçime getirme
    private static string LabelPattern(string label)
    {
        return Regex.Escape(label.Replace(" / ", "/"))
            .Replace("İ", "[İi]")
            .Replace("I", "[Iı]");
    }

    // OCR metnindeki "1-☐ 2-☑ 3-☐ ..." gibi kutu sembollerinden işaretli seçeneği bulma
    private static int? DetectHealthAidFromText(string text)
    {
        Dictionary<int, bool> boxes = new Dictionary<int, bool>();
        foreach (Match match in Regex.Matches(text ?? "", @"(?<!\d)([1-6])\s*[-–.]\s*(\S)(?=\s|$)"))
        {
            int number = int.Parse(match.Groups[1].Value);
            char box = match.Groups[2].Value[0];

            bool isChecked;
            if (CheckedBoxes.Contains(box))
            {
                isChecked = true;
            }
            else if (EmptyBoxes.Contains(box))
            {
                isChecked = false;
            }
            else
            {
                // "1-Genel Sağlık..." gibi açıklama satırlarını atlama
                continue;
            }

            // Aynı numara iki kez kutu olarak okunduysa sonuca güvenmeme
            if (boxes.ContainsKey(number))
            {
                return null;
            }
            boxes[number] = isChecked;
        }

        // OCR bir kutuyu atlayabildiği için en az 5 kutu okunmadan karar vermeme
        if (boxes.Count < 5)
        {
            return null;
        }

        int? marked = null;
        foreach (KeyValuePair<int, bool> box in boxes)
        {
            if (!box.Value)
            {
                continue;
            }
            // Birden fazla işaretli kutu varsa seçimi belirsiz sayma
            if (marked != null)
            {
                return null;
            }
            marked = box.Key;
        }
        return marked;
    }
}
