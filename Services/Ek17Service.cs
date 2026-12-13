using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using Microsoft.EntityFrameworkCore;
using System.Globalization;
using StajYonetimSistemi.Data;
using StajYonetimSistemi.Models;

namespace StajYonetimSistemi.Services;

// Ek-17 Excel şablonundan belge hazırlama
public class Ek17Service
{
    private readonly IWebHostEnvironment environment;
    private readonly StajDbContext database;

    public Ek17Service(IWebHostEnvironment environment, StajDbContext database)
    {
        this.environment = environment;
        this.database = database;
    }

    // Şablonun bir kopyasını bellek üzerinde oluşturma
    public async Task<byte[]> CreateAsync(CancellationToken cancellationToken = default)
    {
        string templatePath = Path.Combine(environment.ContentRootPath, "Templates", "Ek17.xlsx");

        if (File.Exists(templatePath) == false)
        {
            throw new FileNotFoundException("Ek-17 Excel şablonu bulunamadı.", templatePath);
        }

        byte[] templateBytes = await File.ReadAllBytesAsync(templatePath, cancellationToken);

        // Şablonun Excel dosyası olarak açılabildiğini kontrol etme
        using (MemoryStream templateStream = new MemoryStream(templateBytes))
        using (SpreadsheetDocument document = SpreadsheetDocument.Open(templateStream, false))
        {
            if (document.WorkbookPart?.Workbook == null)
            {
                throw new InvalidDataException("Ek-17 Excel şablonu geçersiz.");
            }
        }

        return templateBytes;
    }

    // Seçilen tamamlanmış belgelerin bilgileriyle Ek-17 listesini hazırlama
    public async Task<byte[]> CreateAsync(
        IReadOnlyCollection<int> documentIds,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(documentIds);
        // Seçimdeki boş veya tekrarlanan belge kimliklerini kontrol etme
        int[] selectedIds = documentIds.Distinct().ToArray();
        if (selectedIds.Length == 0 || selectedIds.Length != documentIds.Count)
            throw new ArgumentException("En az bir belge seçin ve aynı belgeyi tekrar seçmeyin.", nameof(documentIds));

        // Şablondaki öğrenci satırları 6 ile 22 arasındadır
        if (selectedIds.Length > 17)
            throw new ArgumentException("Bir Ek-17 dosyası için en fazla 17 belge seçilebilir.", nameof(documentIds));

        // Seçilen belgeleri okuyup tamamlanma durumlarını kontrol etme
        List<Document> documents = await database.Documents.AsNoTracking()
            .Where(document => selectedIds.Contains(document.Id))
            .ToListAsync(cancellationToken);
        if (documents.Count != selectedIds.Length || documents.Any(document => document.Status != DocumentStatus.Completed))
            throw new InvalidOperationException("Yalnızca mevcut ve tamamlanmış belgeler için Ek-17 oluşturulabilir.");

        int[] studentIds = documents.Select(document => document.StudentId).ToArray();
        if (studentIds.Distinct().Count() != studentIds.Length)
            throw new InvalidOperationException("Her öğrenci için yalnızca bir belge seçilebilir.");

        // Aynı öğrenciye ait belgeleri tarihe ve kimliğe göre sıralayıp son kaydı belirleme
        List<Document> studentDocuments = await database.Documents.AsNoTracking()
            .Where(document => studentIds.Contains(document.StudentId))
            .OrderByDescending(document => document.UploadedAt)
            .ThenByDescending(document => document.Id)
            .ToListAsync(cancellationToken);
        if (documents.Any(document => studentDocuments.First(item => item.StudentId == document.StudentId).Id != document.Id))
            throw new InvalidOperationException("Yalnızca öğrencinin son belgesi için Ek-17 oluşturulabilir.");

        List<Student> students = await database.Students.AsNoTracking()
            .Where(student => studentIds.Contains(student.Id))
            .ToListAsync(cancellationToken);
        if (students.Count != studentIds.Length)
            throw new InvalidOperationException("Seçilen belgelere ait öğrenci bilgileri bulunamadı.");

        InternshipDayCalculator dayCalculator = new();
        // Şablonu değiştirmeden düzenlenebilir bir kopyasını bellek üzerinde hazırlama
        byte[] templateBytes = await CreateAsync(cancellationToken);
        using MemoryStream output = new MemoryStream();
        await output.WriteAsync(templateBytes, cancellationToken);
        output.Position = 0;

        // Excel kopyasını düzenlemek için açma ve işlem sonunda kapatma
        using (SpreadsheetDocument workbook = SpreadsheetDocument.Open(output, true))
        {
            WorkbookPart workbookPart = workbook.WorkbookPart
                ?? throw new InvalidDataException("Ek-17 çalışma kitabı bulunamadı.");
            Sheet firstSheet = workbookPart.Workbook?.Sheets?.Elements<Sheet>().FirstOrDefault()
                ?? throw new InvalidDataException("Ek-17 çalışma sayfası bulunamadı.");
            string sheetId = firstSheet.Id?.Value
                ?? throw new InvalidDataException("Ek-17 çalışma sayfası bağlantısı bulunamadı.");
            WorksheetPart worksheetPart = (WorksheetPart)workbookPart.GetPartById(sheetId);
            SheetData sheetData = worksheetPart.Worksheet?.GetFirstChild<SheetData>()
                ?? throw new InvalidDataException("Ek-17 tablosu bulunamadı.");

            // Belgeleri seçim sırasına göre Excel satırlarıyla eşleştirme
            for (int index = 0; index < selectedIds.Length; index++)
            {
                Document document = documents.Single(item => item.Id == selectedIds[index]);
                Student student = students.Single(item => item.Id == document.StudentId);
                int row = index + 6;
                StudentProfileForm profile = StudentProfileService.CreateSavedForm(student, document);
                StudentProfileService.LoadWorkplaceInformation(profile, document);

                // Kimlik ve yabancı uyruk bilgisini şablondaki ortak sütuna yazma
                string identity = student.IdentityNumber;
                if (string.Equals(student.Nationality, "Foreign", StringComparison.OrdinalIgnoreCase))
                    identity += " / Yabancı uyruklu";
                SetCellText(sheetData, $"C{row}", student.FirstName ?? "");
                SetCellText(sheetData, $"D{row}", student.LastName ?? "");
                SetCellText(sheetData, $"E{row}", identity);
                SetCellText(sheetData, $"F{row}", FormatDate(student.BirthDate));
                SetCellText(sheetData, $"G{row}", student.HealthAidStatus is >= 1 and <= 6
                    ? student.HealthAidStatus.ToString(CultureInfo.InvariantCulture) : "");
                SetCellText(sheetData, $"H{row}", FormatDate(document.InternshipStartDate));
                SetCellText(sheetData, $"I{row}", FormatDate(document.InternshipEndDate));
                int? internshipDays = document.InternshipStartDate.HasValue &&
                    document.InternshipEndDate.HasValue
                    ? dayCalculator.Calculate(
                        document.InternshipStartDate.Value,
                        document.InternshipEndDate.Value,
                        document.WeeklyWorkDays.Split(',', StringSplitOptions.RemoveEmptyEntries).ToList())
                    : null;
                if (internshipDays == null)
                    throw new InvalidOperationException($"{student.FirstName} {student.LastName} için staj günü hesaplanamadı.");

                SetCellText(sheetData, $"J{row}", internshipDays.Value.ToString(CultureInfo.InvariantCulture));
                SetCellText(sheetData, $"K{row}", "");
                SetCellText(sheetData, $"L{row}", profile.Workplace?.Abroad?.Trim() ?? "");

                string workplace = string.Join(", ", new[]
                    { profile.Workplace?.Name?.Trim(), profile.Workplace?.Address?.Trim() }
                    .Where(value => !string.IsNullOrWhiteSpace(value)));
                SetCellText(sheetData, $"M{row}", workplace);
            }

            worksheetPart.Worksheet!.Save();
        }

        return output.ToArray();
    }

    // Tarihleri Excel şablonunda gün ay yıl biçiminde gösterme
    private static string FormatDate(DateTime? value)
    {
        return value.HasValue && value.Value != DateTime.MinValue
            ? value.Value.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture)
            : "";
    }

    // Şablondaki hücrenin biçimini koruyarak metin değerini değiştirme
    private static void SetCellText(SheetData sheetData, string reference, string value)
    {
        Cell? cell = sheetData.Descendants<Cell>()
            .FirstOrDefault(item => item.CellReference?.Value == reference);
        if (cell == null)
            throw new InvalidDataException($"Ek-17 şablonunda {reference} hücresi bulunamadı.");

        cell.CellFormula = null;
        cell.CellValue = null;
        cell.InlineString = new InlineString(new Text(value));
        cell.DataType = CellValues.InlineString;
    }
}
