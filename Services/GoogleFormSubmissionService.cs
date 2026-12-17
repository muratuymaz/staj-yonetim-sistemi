using System.Globalization;
using StajYonetimSistemi.Models;

namespace StajYonetimSistemi.Services;

// Tamamlanan belge bilgilerini eşleştirilmiş Google Form'a gönderme
public class GoogleFormSubmissionService
{
    private const string FormPath = "/forms/d/e/1FAIpQLScQHTCKKu5Vnz3mYPhPZ2HjqGAsqiU3M0Y71qDNJzZwzFwXHA/viewform";
    private IHttpClientFactory httpClientFactory;

    public GoogleFormSubmissionService(IHttpClientFactory httpClientFactory)
    {
        this.httpClientFactory = httpClientFactory;
    }

    public async Task SendAsync(Student student, Document document, CancellationToken cancellationToken)
    {
        // Soruları yalnızca kendi formumuzla eşleştirdiğimiz için bağlantıyı doğrulama
        if (Uri.TryCreate(document.GoogleFormUrl, UriKind.Absolute, out Uri? uri) == false ||
            uri.Scheme != Uri.UriSchemeHttps || uri.Host != "docs.google.com" ||
            uri.Port != 443 || uri.UserInfo != "" || uri.AbsolutePath != FormPath)
        {
            throw new InvalidOperationException("Öğrenciye ait Google Form bağlantısı eşleştirilen form değil.");
        }

        StudentProfileForm profile = StudentProfileService.CreateSavedForm(student, document);
        if (string.IsNullOrWhiteSpace(student.FirstName) || string.IsNullOrWhiteSpace(student.LastName) ||
            string.IsNullOrWhiteSpace(student.IdentityNumber) || string.IsNullOrWhiteSpace(student.StudentNumber) ||
            string.IsNullOrWhiteSpace(student.Email) || string.IsNullOrWhiteSpace(student.PhoneNumber) ||
            student.BirthDate == default || document.InternshipStartDate == null || document.InternshipEndDate == null ||
            profile.Workplace == null ||
            string.IsNullOrWhiteSpace(profile.Workplace.Name) || string.IsNullOrWhiteSpace(profile.Workplace.Address) ||
            string.IsNullOrWhiteSpace(profile.Workplace.Abroad))
        {
            throw new InvalidOperationException("Google Form için gerekli öğrenci, staj veya işyeri bilgileri eksik.");
        }

        InternshipDayCalculator calculator = new InternshipDayCalculator();
        List<string> workDays = document.WeeklyWorkDays.Split(',', StringSplitOptions.RemoveEmptyEntries).ToList();
        int? dayCount = calculator.Calculate(document.InternshipStartDate.Value, document.InternshipEndDate.Value, workDays);
        if (dayCount == null)
        {
            throw new InvalidOperationException("Staj günü hesaplanamadığı için Google Form gönderimi hazırlanamadı.");
        }

        // Formdaki her soruyu karşılık gelen kayıt bilgisiyle eşleştirme, tarihler Ek-17 ile aynı biçimde yazılır
        Dictionary<string, string> fields = new Dictionary<string, string>();
        fields.Add("entry.1878770545", student.FirstName);
        fields.Add("entry.1542391826", student.LastName);
        fields.Add("entry.393590196", student.IdentityNumber);
        fields.Add("entry.452734116", student.Nationality);
        fields.Add("entry.990995573", Ek17Service.FormatDate(student.BirthDate));
        fields.Add("entry.944463162", student.StudentNumber);
        fields.Add("entry.1853753161", student.Department);
        fields.Add("entry.167750806", student.Email);
        fields.Add("entry.238028935", student.PhoneNumber);
        fields.Add("entry.1409192640", student.AcademicYear);
        fields.Add("entry.1439932035", student.HealthAidStatus.ToString(CultureInfo.InvariantCulture));
        fields.Add("entry.512176478", Ek17Service.FormatDate(document.InternshipStartDate.Value));
        fields.Add("entry.241120399", Ek17Service.FormatDate(document.InternshipEndDate.Value));
        fields.Add("entry.2118393914", dayCount.Value.ToString(CultureInfo.InvariantCulture));
        fields.Add("entry.2100604837", string.IsNullOrWhiteSpace(document.AbsentDays) ? "Yok" : document.AbsentDays);
        fields.Add("entry.128464702", profile.Workplace.Abroad);
        fields.Add("entry.1086908780", profile.Workplace.Name);
        fields.Add("entry.1327242059", profile.Workplace.Address);

        using HttpClient client = httpClientFactory.CreateClient();
        using FormUrlEncodedContent content = new FormUrlEncodedContent(fields);
        using HttpResponseMessage response = await client.PostAsync(
            "https://docs.google.com" + FormPath.Replace("/viewform", "/formResponse"), content, cancellationToken);
        response.EnsureSuccessStatusCode();
        string result = await response.Content.ReadAsStringAsync(cancellationToken);
        if (!result.Contains("Yanıtınız kaydedildi", StringComparison.OrdinalIgnoreCase) &&
            !result.Contains("Your response has been recorded", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Google Form gönderim onayı doğrulanamadı. Yanıtlar bölümünü kontrol edin.");
        }
    }
}
