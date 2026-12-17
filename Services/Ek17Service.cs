using System.Globalization;
using System.Text.RegularExpressions;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using Microsoft.EntityFrameworkCore;
using StajYonetimSistemi.Data;
using StajYonetimSistemi.Models;

namespace StajYonetimSistemi.Services;

// Tamamlanan başvurulardan Ek-17 staj başvuru listesini Excel olarak hazırlama
public class Ek17Service
{
    // Şablonda öğrenci satırları 6. satırdan başlar ve 17 satır yer vardır
    private const int FirstStudentRow = 6;
    private const int MaxStudentCount = 17;

    private static readonly CultureInfo TurkishCulture = CultureInfo.GetCultureInfo("tr-TR");

    private readonly IWebHostEnvironment environment;
    private readonly StajDbContext database;

    public Ek17Service(IWebHostEnvironment environment, StajDbContext database)
    {
        this.environment = environment;
        this.database = database;
    }

    // Seçilen tamamlanmış belgelerle Ek-17 dosyasını oluşturma
    public async Task<byte[]> CreateAsync(List<int> documentIds, CancellationToken cancellationToken = default)
    {
        CheckSelection(documentIds);

        List<Document> documents = await LoadCompletedDocumentsAsync(documentIds, cancellationToken);
        await CheckLatestDocumentsAsync(documents, cancellationToken);
        List<Student> students = await LoadStudentsAsync(documents, cancellationToken);

        // Şablonun kopyasını bellekte açıp üzerine yazma, şablon dosyası değişmez
        byte[] templateBytes = await ReadTemplateAsync(cancellationToken);
        using MemoryStream output = new MemoryStream();
        output.Write(templateBytes, 0, templateBytes.Length);
        output.Position = 0;

        using (SpreadsheetDocument workbook = SpreadsheetDocument.Open(output, true))
        {
            WorksheetPart worksheetPart = GetFirstWorksheet(workbook);
            SheetData sheetData = GetSheetData(worksheetPart);

            // Belgeleri admin'in seçtiği sırayla satırlara yazma
            for (int index = 0; index < documentIds.Count; index++)
            {
                Document document = FindDocument(documents, documentIds[index]);
                Student student = FindStudent(students, document.StudentId);
                WriteStudentRow(sheetData, FirstStudentRow + index, student, document);
            }

            WriteHeader(sheetData, students);
            worksheetPart.Worksheet!.Save();
        }

        return output.ToArray();
    }

    // Seçimin boş olmadığını, tekrar etmediğini ve şablona sığdığını kontrol etme
    private static void CheckSelection(List<int> documentIds)
    {
        if (documentIds == null || documentIds.Count == 0)
            throw new ArgumentException("En az bir belge seçin.");

        if (documentIds.Distinct().Count() != documentIds.Count)
            throw new ArgumentException("Aynı belgeyi birden fazla seçmeyin.");

        if (documentIds.Count > MaxStudentCount)
            throw new ArgumentException($"Bir Ek-17 dosyası için en fazla {MaxStudentCount} belge seçilebilir.");
    }

    // Seçilen belgeleri okuma ve hepsinin tamamlanmış olduğunu kontrol etme
    private async Task<List<Document>> LoadCompletedDocumentsAsync(List<int> documentIds, CancellationToken cancellationToken)
    {
        List<Document> documents = await database.Documents.AsNoTracking()
            .Where(document => documentIds.Contains(document.Id))
            .ToListAsync(cancellationToken);

        if (documents.Count != documentIds.Count)
            throw new InvalidOperationException("Seçilen belgelerden bazıları bulunamadı.");

        foreach (Document document in documents)
        {
            if (document.Status != DocumentStatus.Completed)
                throw new InvalidOperationException("Yalnızca tamamlanmış belgeler için Ek-17 oluşturulabilir.");
        }

        return documents;
    }

    // Her öğrenciden yalnızca bir belge seçildiğini ve bunun öğrencinin son belgesi olduğunu kontrol etme
    private async Task CheckLatestDocumentsAsync(List<Document> documents, CancellationToken cancellationToken)
    {
        List<int> studentIds = new List<int>();
        foreach (Document document in documents)
        {
            if (studentIds.Contains(document.StudentId))
                throw new InvalidOperationException("Her öğrenci için yalnızca bir belge seçilebilir.");
            studentIds.Add(document.StudentId);
        }

        foreach (Document document in documents)
        {
            Document? latestDocument = await database.Documents.AsNoTracking()
                .Where(item => item.StudentId == document.StudentId)
                .OrderByDescending(item => item.UploadedAt)
                .ThenByDescending(item => item.Id)
                .FirstOrDefaultAsync(cancellationToken);

            if (latestDocument == null || latestDocument.Id != document.Id)
                throw new InvalidOperationException("Yalnızca öğrencinin son belgesi için Ek-17 oluşturulabilir.");
        }
    }

    // Belgelerin sahibi olan öğrencileri okuma
    private async Task<List<Student>> LoadStudentsAsync(List<Document> documents, CancellationToken cancellationToken)
    {
        List<int> studentIds = new List<int>();
        foreach (Document document in documents)
        {
            studentIds.Add(document.StudentId);
        }

        List<Student> students = await database.Students.AsNoTracking()
            .Where(student => studentIds.Contains(student.Id))
            .ToListAsync(cancellationToken);

        if (students.Count != studentIds.Count)
            throw new InvalidOperationException("Seçilen belgelere ait öğrenci bilgileri bulunamadı.");

        return students;
    }

    // Templates klasöründeki Ek-17 şablonunu okuma
    private async Task<byte[]> ReadTemplateAsync(CancellationToken cancellationToken)
    {
        string templatePath = Path.Combine(environment.ContentRootPath, "Templates", "Ek17.xlsx");
        if (!File.Exists(templatePath))
            throw new FileNotFoundException("Ek-17 Excel şablonu bulunamadı.", templatePath);

        return await File.ReadAllBytesAsync(templatePath, cancellationToken);
    }

    // Çalışma kitabının ilk sayfasını bulma
    private static WorksheetPart GetFirstWorksheet(SpreadsheetDocument workbook)
    {
        WorkbookPart? workbookPart = workbook.WorkbookPart;
        Sheet? firstSheet = workbookPart?.Workbook?.Sheets?.Elements<Sheet>().FirstOrDefault();
        if (workbookPart == null || firstSheet == null || firstSheet.Id?.Value == null)
            throw new InvalidOperationException("Ek-17 şablonunda çalışma sayfası bulunamadı.");

        return (WorksheetPart)workbookPart.GetPartById(firstSheet.Id.Value);
    }

    // Sayfadaki hücrelerin bulunduğu tabloyu alma
    private static SheetData GetSheetData(WorksheetPart worksheetPart)
    {
        SheetData? sheetData = worksheetPart.Worksheet?.GetFirstChild<SheetData>();
        if (sheetData == null)
            throw new InvalidOperationException("Ek-17 şablonunda tablo bulunamadı.");

        return sheetData;
    }

    // Seçim listesindeki kimliğe ait belgeyi bulma
    private static Document FindDocument(List<Document> documents, int documentId)
    {
        foreach (Document document in documents)
        {
            if (document.Id == documentId)
                return document;
        }
        throw new InvalidOperationException("Seçilen belge bulunamadı.");
    }

    // Belgenin sahibi olan öğrenciyi bulma
    private static Student FindStudent(List<Student> students, int studentId)
    {
        foreach (Student student in students)
        {
            if (student.Id == studentId)
                return student;
        }
        throw new InvalidOperationException("Belgenin öğrencisi bulunamadı.");
    }

    // Bir öğrencinin bilgilerini Ek-17'deki satırına yazma (C-M sütunları)
    private static void WriteStudentRow(SheetData sheetData, int row, Student student, Document document)
    {
        StudentProfileForm profile = StudentProfileService.CreateSavedForm(student, document);
        StudentProfileService.LoadWorkplaceInformation(profile, document);

        // Yabancı uyruklu öğrencide kimlik numarasının yanına uyruk bilgisini ekleme
        string identity = student.IdentityNumber;
        if (student.Nationality == "Foreign")
        {
            identity += " / Yabancı uyruklu";
        }

        string healthAid = "";
        if (student.HealthAidStatus >= 1 && student.HealthAidStatus <= 6)
        {
            healthAid = student.HealthAidStatus.ToString(CultureInfo.InvariantCulture);
        }

        // Stajda devam edilmeyen gün girilmediyse "Yok" yazma
        string absentDays = document.AbsentDays;
        if (string.IsNullOrWhiteSpace(absentDays))
        {
            absentDays = "Yok";
        }

        SetCellText(sheetData, $"C{row}", student.FirstName ?? "");
        SetCellText(sheetData, $"D{row}", student.LastName ?? "");
        SetCellText(sheetData, $"E{row}", identity);
        SetCellText(sheetData, $"F{row}", FormatDate(student.BirthDate));
        SetCellText(sheetData, $"G{row}", healthAid);
        SetCellText(sheetData, $"H{row}", FormatDate(document.InternshipStartDate));
        SetCellText(sheetData, $"I{row}", FormatDate(document.InternshipEndDate));
        SetCellText(sheetData, $"J{row}", CalculateInternshipDays(student, document).ToString(CultureInfo.InvariantCulture));
        SetCellText(sheetData, $"K{row}", absentDays);
        SetCellText(sheetData, $"L{row}", (profile.Workplace?.Abroad ?? "").Trim());
        SetCellText(sheetData, $"M{row}", JoinWorkplaceNameAndAddress(profile.Workplace));
    }

    // Seçilen haftalık günlere göre tatiller hariç staj gün sayısını hesaplama
    private static int CalculateInternshipDays(Student student, Document document)
    {
        int? days = null;
        if (document.InternshipStartDate != null && document.InternshipEndDate != null)
        {
            List<string> workDays = document.WeeklyWorkDays.Split(',', StringSplitOptions.RemoveEmptyEntries).ToList();
            InternshipDayCalculator calculator = new InternshipDayCalculator();
            days = calculator.Calculate(document.InternshipStartDate.Value, document.InternshipEndDate.Value, workDays);
        }

        if (days == null)
            throw new InvalidOperationException($"{student.FirstName} {student.LastName} için staj günü hesaplanamadı.");

        return days.Value;
    }

    // İşletme adını ve adresini "Ad, Adres" biçiminde birleştirme
    private static string JoinWorkplaceNameAndAddress(WorkplaceInformation? workplace)
    {
        if (workplace == null)
            return "";

        List<string> parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(workplace.Name))
            parts.Add(workplace.Name.Trim());
        if (!string.IsNullOrWhiteSpace(workplace.Address))
            parts.Add(workplace.Address.Trim());

        return string.Join(", ", parts);
    }

    // Başlıktaki noktalı yerlere bölüm adını ve öğretim dönemini yazma
    // Seçilen öğrenciler farklı bölüm veya dönemdeyse o kısmı şablondaki gibi boş bırakma
    private static void WriteHeader(SheetData sheetData, List<Student> students)
    {
        List<string> departments = new List<string>();
        List<string> academicYears = new List<string>();
        foreach (Student student in students)
        {
            string department = (student.Department ?? "").Trim().ToUpper(TurkishCulture);
            string academicYear = (student.AcademicYear ?? "").Trim().ToUpper(TurkishCulture);
            if (!departments.Contains(department))
                departments.Add(department);
            if (!academicYears.Contains(academicYear))
                academicYears.Add(academicYear);
        }

        // Şablonda "MÜHENDİSLİĞİ BÖLÜMÜ" yazılı olduğu için bölüm adının sonundaki "MÜHENDİSLİĞİ"ni atma
        if (departments.Count == 1 && departments[0] != "")
        {
            string departmentName = Regex.Replace(departments[0], @"\s*MÜHENDİSLİĞİ\s*$", "");
            SetCellText(sheetData, "B2", $"KOCAELİ ÜNİVERSİTESİ {departmentName} MÜHENDİSLİĞİ BÖLÜMÜ");
        }

        if (academicYears.Count == 1 && academicYears[0] != "")
        {
            SetCellText(sheetData, "B3", $"{academicYears[0]} EĞİTİM ÖĞRETİM DÖNEMİ STAJ BAŞVURU LİSTESİ");
        }
    }

    // Tarihi gün.ay.yıl biçiminde yazma (Google Form da aynı biçimi kullanır)
    public static string FormatDate(DateTime? value)
    {
        if (value == null || value.Value == DateTime.MinValue)
            return "";

        return value.Value.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture);
    }

    // Hücrenin biçimini koruyarak içine metin yazma
    private static void SetCellText(SheetData sheetData, string reference, string value)
    {
        Cell? cell = sheetData.Descendants<Cell>().FirstOrDefault(item => item.CellReference?.Value == reference);
        if (cell == null)
            throw new InvalidOperationException($"Ek-17 şablonunda {reference} hücresi bulunamadı.");

        cell.CellFormula = null;
        cell.CellValue = null;
        cell.InlineString = new InlineString(new Text(value));
        cell.DataType = CellValues.InlineString;
    }
}
