using System.ComponentModel.DataAnnotations.Schema;
namespace StajYonetimSistemi.Models;

// Ek-16'dan okunan bilgileri form bilgilerinden ayrı tutma
public class DocumentReadResult
{
    private int id;
    private int documentId;
    private DateTime processedAt = DateTime.UtcNow;
    private string fullName = "";
    private string identityNumber = "";
    private string nationality = "";
    private string studentNumber = "";
    private Nullable<DateTime> birthDate;
    private string address = "";
    private string department = "";
    private string academicYear = "";
    private Nullable<int> previousInternshipDays;
    private string email = "";
    private string phoneNumber = "";
    private Nullable<int> healthAidStatus;
    private Nullable<DateTime> internshipStartDate;
    private Nullable<DateTime> internshipEndDate;
    private Nullable<int> internshipDayCount;
    private Nullable<int> engineerCount;

    // Kayıt kimliğini tutma
    public int Id
    {
        get
        {
            return id;
        }

        set
        {
            id = value;
        }
    }

    // İlgili belgenin kimliğini tutma
    public int DocumentId
    {
        get
        {
            return documentId;
        }

        set
        {
            documentId = value;
        }
    }

    // Belgenin okunma zamanını tutma
    public DateTime ProcessedAt
    {
        get
        {
            return processedAt;
        }

        set
        {
            processedAt = value;
        }
    }

    // Ad soyad bilgisini tutma
    public string FullName
    {
        get
        {
            return fullName;
        }

        set
        {
            fullName = value;
        }
    }

    // Kimlik numarasını tutma
    public string IdentityNumber
    {
        get
        {
            return identityNumber;
        }

        set
        {
            identityNumber = value;
        }
    }

    // Uyruk bilgisini tutma
    public string Nationality
    {
        get
        {
            return nationality;
        }

        set
        {
            nationality = value;
        }
    }

    // Öğrenci numarasını tutma
    public string StudentNumber
    {
        get
        {
            return studentNumber;
        }

        set
        {
            studentNumber = value;
        }
    }

    // Doğum tarihini tutma
    public Nullable<DateTime> BirthDate
    {
        get
        {
            return birthDate;
        }

        set
        {
            birthDate = value;
        }
    }

    // Açık adresi tutma
    public string Address
    {
        get
        {
            return address;
        }

        set
        {
            address = value;
        }
    }

    // Bölüm bilgisini tutma
    public string Department
    {
        get
        {
            return department;
        }

        set
        {
            department = value;
        }
    }

    // Öğretim yılı ve yarıyıl bilgisini tutma
    public string AcademicYear
    {
        get
        {
            return academicYear;
        }

        set
        {
            academicYear = value;
        }
    }

    // Önceden yapılan staj gün sayısını tutma
    public Nullable<int> PreviousInternshipDays
    {
        get
        {
            return previousInternshipDays;
        }

        set
        {
            previousInternshipDays = value;
        }
    }

    // E-posta adresini tutma
    public string Email
    {
        get
        {
            return email;
        }

        set
        {
            email = value;
        }
    }

    // Telefon numarasını tutma
    public string PhoneNumber
    {
        get
        {
            return phoneNumber;
        }

        set
        {
            phoneNumber = value;
        }
    }

    // Sağlık yardımı seçimini tutma
    public Nullable<int> HealthAidStatus
    {
        get
        {
            return healthAidStatus;
        }

        set
        {
            healthAidStatus = value;
        }
    }

    // Staj başlangıç tarihini tutma
    public Nullable<DateTime> InternshipStartDate
    {
        get
        {
            return internshipStartDate;
        }

        set
        {
            internshipStartDate = value;
        }
    }

    // Staj bitiş tarihini tutma
    public Nullable<DateTime> InternshipEndDate
    {
        get
        {
            return internshipEndDate;
        }

        set
        {
            internshipEndDate = value;
        }
    }

    // Belgedeki toplam staj gün sayısını tutma
    public Nullable<int> InternshipDayCount
    {
        get
        {
            return internshipDayCount;
        }

        set
        {
            internshipDayCount = value;
        }
    }

    // Ek-16 üzerindeki mühendis sayısını tutma
    public Nullable<int> EngineerCount
    {
        get
        {
            return engineerCount;
        }

        set
        {
            engineerCount = value;
        }
    }

    // Ek-16'nın işveren bölümünden okunan bilgileri tutma
    public string? WorkplaceName { get; set; }
    public string? EmployerOrAuthorizedPerson { get; set; }
    public string? EmployerPhoneNumber { get; set; }
    public string? EmployerFaxNumber { get; set; }
    public string? EmployerEmail { get; set; }
    public string? EmployerWebsite { get; set; }
    public int? EmployeeCount { get; set; }
    public string? WeekendWork { get; set; }
    public string? ReceivesPay { get; set; }

    // Henüz kontrol edilmeyen alanları null bırakma
    public bool? StudentApprovalAreaFilled { get; set; }
    public bool? AdvisorApprovalAreaFilled { get; set; }
    public bool? EmployerSignaturePresent { get; set; }
    public bool? EmployerStampPresent { get; set; }

    // Belgede boş bırakılan alanların adlarını veritabanında virgülle ayrılmış olarak tutma
    public string EmptyFieldNames { get; set; } = "";

    // Başlığı okunamadığı için kontrol edilemeyen işveren alanlarının adlarını tutma
    public string UncheckedEmployerFieldNames { get; set; } = "";

    // Boş bırakılan alanları liste olarak kullanma
    [NotMapped]
    public List<string> EmptyFields
    {
        get { return SplitNames(EmptyFieldNames); }
        set { EmptyFieldNames = string.Join(",", value); }
    }

    // Kontrol edilemeyen işveren alanlarını liste olarak kullanma
    [NotMapped]
    public List<string> UncheckedEmployerFields
    {
        get { return SplitNames(UncheckedEmployerFieldNames); }
        set { UncheckedEmployerFieldNames = string.Join(",", value); }
    }

    // Virgülle ayrılmış alan adlarını listeye çevirme
    private static List<string> SplitNames(string names)
    {
        return names.Split(',', StringSplitOptions.RemoveEmptyEntries).ToList();
    }

}
