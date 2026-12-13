using System.Globalization;
using StajYonetimSistemi.Models;

namespace StajYonetimSistemi.Services;

// Ek-16'dan okunan değerleri test formunun HTTP alanlarına hazırlama
public class GoogleFormSubmissionService
{
    private const string TestFormPath = "/forms/d/e/1FAIpQLScQHTCKKu5Vnz3mYPhPZ2HjqGAsqiU3M0Y71qDNJzZwzFwXHA/viewform";

    // Yalnızca soruları bilinen test formu için gönderim adresi oluşturma
    public bool TryCreateRequest(string formUrl, DocumentReadResult document,
        out HttpRequestMessage? request, out string message)
    {
        request = null;

        if (!Uri.TryCreate(formUrl, UriKind.Absolute, out Uri? uri) ||
            uri.Scheme != Uri.UriSchemeHttps || uri.Host != "docs.google.com" ||
            uri.Port != 443 || uri.UserInfo != "" || uri.AbsolutePath != TestFormPath)
        {
            message = "Yalnızca eşleştirilmiş test formunun bağlantısı kullanılabilir.";
            return false;
        }

        // Eksik alanlar tamamlanana kadar kısmi bilgileri gerçek forma göndermeme
        if (string.IsNullOrWhiteSpace(document.FullName) ||
            string.IsNullOrWhiteSpace(document.IdentityNumber) ||
            string.IsNullOrWhiteSpace(document.StudentNumber) ||
            document.BirthDate == null || document.InternshipStartDate == null ||
            document.InternshipEndDate == null || document.InternshipDayCount == null)
        {
            message = "Belgeden okunması gereken temel bilgiler eksik; gönderim hazırlanmadı.";
            return false;
        }

        // Bu istek yalnızca hazırlanır; eksik alanlar tamamlanmadan gönderilmez.
        string submitUrl = "https://docs.google.com" + TestFormPath.Replace("/viewform", "/formResponse");
        request = new HttpRequestMessage(HttpMethod.Post, submitUrl);
        request.Content = new FormUrlEncodedContent(CreateFields(document));
        message = "İstek hazırlandı; işyeri ve yetkili alanları henüz eksik.";
        return true;
    }

    // Desteklenen alanları formdaki soru kimlikleriyle eşleştirme
    public Dictionary<string, string> CreateFields(DocumentReadResult document)
    {
        Dictionary<string, string> fields = new Dictionary<string, string>();
        fields.Add("entry.938730423", document.FullName);
        fields.Add("entry.944463162", document.StudentNumber);
        fields.Add("entry.1853753161", document.Department);
        fields.Add("entry.393590196", document.IdentityNumber);
        fields.Add("entry.452734116", document.Nationality);
        fields.Add("entry.990995573", FormatDate(document.BirthDate));
        fields.Add("entry.265056440", document.Address);
        fields.Add("entry.238028935", document.PhoneNumber);
        fields.Add("entry.167750806", document.Email);
        fields.Add("entry.1409192640", document.AcademicYear);
        fields.Add("entry.1978817506", FormatNumber(document.PreviousInternshipDays));
        fields.Add("entry.1439932035", FormatNumber(document.HealthAidStatus));
        fields.Add("entry.512176478", FormatDate(document.InternshipStartDate));
        fields.Add("entry.241120399", FormatDate(document.InternshipEndDate));
        fields.Add("entry.2118393914", FormatNumber(document.InternshipDayCount));
        fields.Add("entry.1746429014", FormatNumber(document.EngineerCount));
        return fields;
    }

    private static string FormatDate(DateTime? date)
    {
        if (date == null) return "";
        return date.Value.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture);
    }

    private static string FormatNumber(int? number)
    {
        if (number == null) return "";
        return number.Value.ToString(CultureInfo.InvariantCulture);
    }
}
