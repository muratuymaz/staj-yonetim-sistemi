using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Text.Json;
using StajYonetimSistemi.Data;
using StajYonetimSistemi.Filters;
using StajYonetimSistemi.Models;
using StajYonetimSistemi.Services;

namespace StajYonetimSistemi.Controllers
{
    [SessionAuthorize("Student")]
    public class StudentController : Controller
    {
        private readonly StajDbContext database;
        private readonly IWebHostEnvironment environment;
        private readonly DocumentFileValidator fileValidator;
        private readonly DocumentReaderService documentReaderService;
        private readonly Ek16FieldExtractor ek16FieldExtractor;
        private readonly DocumentFieldComparisonService documentFieldComparisonService;
        private readonly ILogger<StudentController> logger;

        //Yüklenmesine izin verilen en büyük dosya boyutu
        private const long MaxFileSize = 10 * 1024 * 1024;
        private const int DocumentSubmissionLeadDays = 30;
        private static readonly TimeZoneInfo TurkeyTimeZone = TimeZoneInfo.FindSystemTimeZoneById(
            OperatingSystem.IsWindows() ? "Turkey Standard Time" : "Europe/Istanbul");

        // Controller'ın veritabanı, dosya ve belge işlemlerindeki gerekli servisler
        public StudentController(
            StajDbContext database,
            IWebHostEnvironment environment,
            DocumentFileValidator fileValidator,
            DocumentReaderService documentReaderService,
            Ek16FieldExtractor ek16FieldExtractor,
            DocumentFieldComparisonService documentFieldComparisonService,
            ILogger<StudentController> logger)
        {
            // Enjekte edilen bağımlılıkları controller içinde kullanmak için saklama
            this.database = database;
            this.environment = environment;
            this.fileValidator = fileValidator;
            this.documentReaderService = documentReaderService;
            this.ek16FieldExtractor = ek16FieldExtractor;
            this.documentFieldComparisonService = documentFieldComparisonService;
            this.logger = logger;
        }

        public IActionResult Index()
        {
            return View();
        }

        // Giriş yapan öğrencinin bilgilerini getirme
        [HttpGet]
        public IActionResult Profile()
        {
            int userId = Convert.ToInt32(HttpContext.Session.GetInt32("UserId"));
            var student = database.Students.Find(userId);

            if (student == null)
            {
                return NotFound("Öğrenci bilgileri henüz kaydedilmedi.");
            }

            // Hesap şifresi ve rolü yerine yalnızca profil bilgilerini gönderme
            StudentProfileForm profile = new StudentProfileForm();
            profile.Email = student.Email;
            profile.StudentNumber = student.StudentNumber;
            profile.FullName = string.IsNullOrWhiteSpace(student.FullName)
                ? student.UserName
                : student.FullName;
            profile.IdentityNumber = student.IdentityNumber;
            profile.Nationality = student.Nationality;
            profile.BirthDate = student.BirthDate;
            profile.Address = student.Address;
            profile.PhoneNumber = student.PhoneNumber;
            profile.FaxNumber = student.FaxNumber;
            profile.Department = student.Department;
            profile.AcademicYear = student.AcademicYear;
            profile.PreviousInternshipDays = student.PreviousInternshipDays;
            profile.HealthAidStatus = student.HealthAidStatus;

            Document? savedForm = database.Documents
                .Where(document => document.StudentId == userId)
                .OrderByDescending(document => document.UploadedAt)
                .ThenByDescending(document => document.Id)
                .FirstOrDefault();

            profile.GoogleFormUrl = savedForm?.GoogleFormUrl ?? "";

            // Öğrencinin kaydettiği mühendis bilgilerini forma aktarma
            if (!string.IsNullOrWhiteSpace(savedForm?.EngineerGraduationDepartment))
            {
                try
                {
                    EngineerInformation? information = JsonSerializer.Deserialize<EngineerInformation>(
                        savedForm.EngineerGraduationDepartment);
                    profile.EngineerCount = information?.Count;
                    profile.EngineerDepartments = information?.Departments ?? new();
                    profile.Workplace = information?.Workplace;
                }
                catch (JsonException)
                {
                    profile.EngineerDepartments = new List<string> { savedForm.EngineerGraduationDepartment };
                }
            }

            profile.InternshipStartDate = savedForm?.InternshipStartDate ?? DateTime.MinValue;
            profile.InternshipEndDate = savedForm?.InternshipEndDate ?? DateTime.MinValue;
            profile.InternshipDays = (savedForm?.WeeklyWorkDays ?? "")
                .Split(',', StringSplitOptions.RemoveEmptyEntries)
                .ToList();

            string? documentDeadline = GetDocumentDeadline(profile.InternshipStartDate)
                ?.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture);

            return Json(new { profile, profileStatus = GetProfileStatus(savedForm), documentDeadline });
        }

        // Öğrenci bilgi formunu belgeden ayrı kaydetme
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SaveProfile(
            [FromForm] StudentProfileForm form,
            CancellationToken cancellationToken)
        {
            // Google Form bağlantısının adres biçimini kontrol etme
            string googleFormUrl = (form.GoogleFormUrl ?? "").Trim();
            if (googleFormUrl != "")
            {
                bool isValidUrl = Uri.TryCreate(googleFormUrl, UriKind.Absolute, out Uri? formUri);
                if (isValidUrl == false || formUri == null || formUri.Scheme != Uri.UriSchemeHttps ||
                    !((formUri.Host == "docs.google.com" && formUri.AbsolutePath.StartsWith("/forms/")) ||
                      (formUri.Host == "forms.gle" && formUri.AbsolutePath.Length > 1)))
                {
                    return BadRequest("Geçerli bir Google Form bağlantısı girin.");
                }
            }

            if (!ModelState.IsValid || form.BirthDate == DateTime.MinValue ||
                form.BirthDate > DateTime.Today || form.HealthAidStatus is < 1 or > 6)
                return BadRequest("Öğrenci bilgilerini kontrol edin.");

            form.FullName = form.FullName.Trim();
            form.StudentNumber = form.StudentNumber.Trim();
            form.IdentityNumber = form.IdentityNumber.Trim();
            form.Nationality = form.Nationality.Trim();
            form.Address = form.Address.Trim();
            form.Department = form.Department.Trim();
            form.AcademicYear = form.AcademicYear.Trim();
            form.Email = form.Email.Trim();
            form.PhoneNumber = form.PhoneNumber.Trim();

            if (!IdentityNumberValidator.IsValid(form.IdentityNumber, form.Nationality))
                return BadRequest("Kimlik numarasını uyruk seçimine göre kontrol edin.");

            if (new EmailAddressAttribute().IsValid(form.Email) == false ||
                form.PreviousInternshipDays < 0 ||
                new[] { form.FullName, form.StudentNumber, form.IdentityNumber, form.Nationality,
                    form.Address, form.Department, form.AcademicYear, form.Email, form.PhoneNumber }
                    .Any(string.IsNullOrWhiteSpace))
                return BadRequest("Zorunlu alanları ve e-posta adresini kontrol edin.");

            if (form.InternshipStartDate == DateTime.MinValue ||
                form.InternshipEndDate == DateTime.MinValue ||
                form.InternshipEndDate < form.InternshipStartDate)
                return BadRequest("Staj başlangıç ve bitiş tarihlerini kontrol edin.");

            if (!AcademicYearValidator.IsValid(
                form.AcademicYear, form.InternshipStartDate, form.InternshipEndDate))
                return BadRequest("Öğretim yılı ve staj tarihlerini kontrol edin.");

            string[] allowedDays = ["monday", "tuesday", "wednesday", "thursday", "friday"];
            if (form.InternshipDays == null || form.InternshipDays.Count == 0 ||
                form.InternshipDays.Any(day => !allowedDays.Contains(day)))
                return BadRequest("En az bir geçerli staj günü seçin.");

            // Girilen mühendis sayısına göre bölüm bilgilerini kontrol etme
            if (form.EngineerCount.HasValue && (form.EngineerCount < 1 ||
                (form.EngineerCount < 5 && (form.EngineerDepartments.Count != form.EngineerCount ||
                    form.EngineerDepartments.Any(string.IsNullOrWhiteSpace)))))
                return BadRequest("Mühendis sayısını ve mezuniyet bölümlerini kontrol edin.");

            int userId = Convert.ToInt32(HttpContext.Session.GetInt32("UserId"));
            Student? student = await database.Students.FindAsync(
                new object[] { userId }, cancellationToken);
            if (student == null)
                return NotFound("Öğrenci hesabı bulunamadı.");

            bool hasCompletedDocument = await database.Documents.AnyAsync(item =>
                item.StudentId == userId && item.Status == DocumentStatus.Completed,
                cancellationToken);
            if (hasCompletedDocument)
                return Conflict("Tamamlanan başvurunun bilgileri öğrenci tarafından değiştirilemez.");

            bool duplicateStudent = await database.Students.AnyAsync(item =>
                item.Id != userId &&
                (item.StudentNumber == form.StudentNumber || item.IdentityNumber == form.IdentityNumber),
                cancellationToken);
            bool duplicateEmail = await database.Users.AnyAsync(item =>
                item.Id != userId && item.Email == form.Email, cancellationToken);
            if (duplicateStudent || duplicateEmail)
                return Conflict("Öğrenci no, kimlik no veya e-posta başka bir hesaba ait.");

            student.FullName = form.FullName;
            student.StudentNumber = form.StudentNumber;
            student.IdentityNumber = form.IdentityNumber;
            student.Nationality = form.Nationality;
            student.BirthDate = form.BirthDate;
            student.Address = form.Address;
            student.PhoneNumber = form.PhoneNumber;
            student.FaxNumber = string.IsNullOrWhiteSpace(form.FaxNumber) ? null : form.FaxNumber.Trim();
            student.Department = form.Department;
            student.AcademicYear = form.AcademicYear;
            student.PreviousInternshipDays = form.PreviousInternshipDays;
            student.HealthAidStatus = form.HealthAidStatus;
            student.Email = form.Email;

            Document? savedForm = await database.Documents
                .Where(document => document.StudentId == userId)
                .OrderByDescending(document => document.UploadedAt)
                .ThenByDescending(document => document.Id)
                .FirstOrDefaultAsync(cancellationToken);
            if (savedForm == null)
            {
                savedForm = new Document();
                savedForm.StudentId = userId;
                database.Documents.Add(savedForm);
            }

            savedForm.InternshipStartDate = form.InternshipStartDate;
            savedForm.InternshipEndDate = form.InternshipEndDate;
            savedForm.WeeklyWorkDays = string.Join(",", allowedDays.Where(form.InternshipDays.Contains));
            savedForm.GoogleFormUrl = googleFormUrl;
            savedForm.EngineerGraduationDepartment = JsonSerializer.Serialize(new EngineerInformation
                {
                    Count = form.EngineerCount,
                    Departments = form.EngineerCount.HasValue && form.EngineerCount < 5
                        ? form.EngineerDepartments.Select(department => department.Trim()).ToList()
                        : new List<string>(),
                    Workplace = form.Workplace
                });
            savedForm.Status = DocumentStatus.ProfileReviewing;

            await database.SaveChangesAsync(cancellationToken);
            DeletePendingUpload(userId);
            return Ok(new { message = "Bilgi formu kaydedildi ve admin incelemesine gönderildi." });
        }

        // Son Ek-16 belgesinin durumunu ve alan karşılaştırmasını öğrenciye gösterme
        [HttpGet]
        public async Task<IActionResult> Report(CancellationToken cancellationToken)
        {
            int userId = Convert.ToInt32(HttpContext.Session.GetInt32("UserId"));
            Student? student = await database.Students.FindAsync(new object[] { userId }, cancellationToken);
            Document? document = await database.Documents
                .Where(item => item.StudentId == userId)
                .OrderByDescending(item => item.UploadedAt)
                .ThenByDescending(item => item.Id)
                .FirstOrDefaultAsync(cancellationToken);

            if (student == null || document == null || string.IsNullOrWhiteSpace(document.FilePath) ||
                document.Status is DocumentStatus.ProfileReviewing or DocumentStatus.ProfileApproved)
                return Json(new { hasDocument = false });

            DocumentReadResult? readResult = await database.DocumentReadResults
                .AsNoTracking()
                .FirstOrDefaultAsync(item => item.DocumentId == document.Id, cancellationToken);

            //Belgeden çıkarılan öğrenci numarasını doğrulama ve veritabanında arama
            string? extractedStudentNumber = string.IsNullOrWhiteSpace(readResult?.StudentNumber)
                ? null
                : readResult.StudentNumber.Trim();

            TestStudent? referenceStudent = null;
            string referenceLookupStatus;

            if (extractedStudentNumber is null)
            {
                referenceLookupStatus = "studentNumberUnreadable";
            }
            else
            {
                referenceStudent = await database.TestStudents
                    .AsNoTracking()
                    .SingleOrDefaultAsync(
                        item => item.StudentNumber == extractedStudentNumber,
                        cancellationToken);

                referenceLookupStatus = referenceStudent is null
                    ? "notFound"
                    : "found";
            }

            List<FieldComparisonResult>? comparisons = null;
            if (readResult != null)
            {
                StudentProfileForm savedForm = CreateSavedForm(student, document);
                comparisons = documentFieldComparisonService.Compare(readResult, savedForm);
            }

            // Belge ve referans öğrenci mevcutsa alanlarını birbirleriyle karşılaştırma
            List<FieldComparisonResult>? referenceComparisons = null;
            if (readResult != null && referenceStudent != null)
            {
                referenceComparisons = documentFieldComparisonService.CompareWithReference(
                    readResult,
                    referenceStudent);
            }

            // Belge bilgilerini ve iki karşılaştırmanın sonuçlarını istemciye JSON olarak döndürme
            return Json(new
            {
                hasDocument = true,
                document.OriginalFileName,
                document.UploadedAt,
                document.Status,
                fieldComparisons = comparisons,
                referenceLookupStatus,
                referenceStudentNumber = referenceStudent?.StudentNumber,
                referenceFieldComparisons = referenceComparisons
            });
        }

        // Ek-16 dosyasını geçici alanda tutarak form bilgileriyle karşılaştırma
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Upload(IFormFile? file, CancellationToken cancellationToken)
        {
            int userId = Convert.ToInt32(HttpContext.Session.GetInt32("UserId"));
            Student? student = await database.Students.FindAsync(new object[] { userId }, cancellationToken);
            if (student == null) return NotFound("Öğrenci hesabı bulunamadı.");

            Document? document = await LatestStudentDocument(userId, cancellationToken);
            if (await IsCompleted(userId, cancellationToken))
                return Conflict("Tamamlanan Ek-16 belgesi öğrenci tarafından değiştirilemez.");
            if (CanUploadDocument(document) == false)
                return Conflict("Bilgi formu admin tarafından onaylanmadan Ek-16 yüklenemez.");
            if (file == null || file.Length == 0)
                return BadRequest("Lütfen Ek-16 dosyası seçin.");
            if (file.Length > MaxFileSize)
                return BadRequest("Dosya boyutu en fazla 10 MB olabilir.");

            StudentProfileForm form = CreateSavedForm(student, document);
            if (form.HealthAidStatus is < 1 or > 6 ||
                form.InternshipEndDate < form.InternshipStartDate || form.InternshipDays.Count == 0)
                return Conflict("Kaydedilmiş bilgi formu eksik. Önce formu güncelleyin.");

            if (!AcademicYearValidator.IsValid(
                form.AcademicYear, form.InternshipStartDate, form.InternshipEndDate))
                return Conflict("Öğretim yılı ile staj tarihleri uyumlu değil. Bilgi formunu kontrol edin.");

            string? deadlineError = GetDocumentDeadlineError(form.InternshipStartDate, DateTime.UtcNow);
            if (deadlineError != null)
                return Conflict(deadlineError);

            string? validationError = await fileValidator.ValidateAsync(file, cancellationToken);
            if (validationError != null) return BadRequest(validationError);
            string extension = Path.GetExtension(file.FileName).ToLowerInvariant();
            if (extension is not (".docx" or ".pdf" or ".jpg" or ".jpeg" or ".png"))
                return BadRequest("Yalnızca DOCX, PDF, JPG, JPEG ve PNG dosyaları yükleyebilirsiniz.");

            DeletePendingUpload(userId);
            string token = Guid.NewGuid().ToString("N");
            string pendingPath = Path.Combine(GetPendingDirectory(), $"{userId}_{token}{extension}");
            try
            {
                Directory.CreateDirectory(GetPendingDirectory());
                await using (FileStream output = new(
                    pendingPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    await file.CopyToAsync(output, cancellationToken);
                }
                // Belge türüne uygun yerel okuyucuyu veya gerektiğinde OCR'ı asenkron çalıştırır.
                string text = await documentReaderService.ReadTextAsync(
                    pendingPath,
                    cancellationToken);
                if (string.IsNullOrWhiteSpace(text))
                    throw new InvalidDataException("Belgeden okunabilir metin alınamadı.");

                DocumentReadResult extracted = ek16FieldExtractor.Extract(text, document?.Id ?? 0);
                List<FieldComparisonResult> comparisons = documentFieldComparisonService.Compare(extracted, form);
                DocumentRuleResult engineerCountRule = documentFieldComparisonService.ValidateEngineerCount(extracted);
                bool matches = comparisons.Count > 0 && comparisons.All(item => item.Status == FieldComparisonStatus.Match);
                if (!matches)
                {
                    TryDeleteUploadFile(pendingPath);
                    return Ok(new
                    {
                        message = "Belgedeki bilgiler form ile eşleşmedi. Ek-16'yı düzeltip yeniden yükleyin.",
                        fieldComparisons = comparisons,
                        engineerCountRule,
                        awaitingStudentApproval = false
                    });
                }

                if (engineerCountRule.BlocksApproval)
                {
                    TryDeleteUploadFile(pendingPath);
                    return Ok(new
                    {
                        message = engineerCountRule.Message,
                        fieldComparisons = comparisons,
                        engineerCountRule,
                        awaitingStudentApproval = false
                    });
                }

                HttpContext.Session.SetString("PendingDocumentToken", token);
                HttpContext.Session.SetString("PendingDocumentExtension", extension);
                HttpContext.Session.SetString("PendingDocumentFileName", Path.GetFileName(file.FileName));
                return Ok(new
                {
                    message = engineerCountRule.Status == DocumentRuleStatus.Warning
                        ? $"Belgedeki bilgiler form ile eşleşti. {engineerCountRule.Message} Admine göndermek için onaylayın."
                        : "Belgedeki bilgiler form ile eşleşti. Admine göndermek için onaylayın.",
                    fieldComparisons = comparisons,
                    engineerCountRule,
                    awaitingStudentApproval = true
                });
            }
            catch (OperationCanceledException)
            {
                TryDeleteUploadFile(pendingPath);
                throw;
            }
            catch (Exception exception)
            {
                TryDeleteUploadFile(pendingPath);
                logger.LogWarning(exception, "Ek-16 geçici alana yazılamadı veya okunamadı.");
                return BadRequest(exception is InvalidDataException
                    ? exception.Message
                    : "Belge okunamadı. Dosyayı kontrol edip yeniden yükleyin.");
            }
        }

        // Öğrenci onayından sonra belgeyi kaydetme ve admin incelemesine gönderme
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ConfirmDocumentUpload(CancellationToken cancellationToken)
        {
            int userId = Convert.ToInt32(HttpContext.Session.GetInt32("UserId"));
            string? pendingPath = GetPendingUploadPath(userId);
            if (pendingPath == null || System.IO.File.Exists(pendingPath) == false)
            {
                DeletePendingUpload(userId);
                return Conflict("Geçici belge bulunamadı veya süresi doldu. Belgeyi yeniden yükleyin.");
            }
            if (System.IO.File.GetLastWriteTimeUtc(pendingPath) < DateTime.UtcNow.AddMinutes(-30))
            {
                DeletePendingUpload(userId);
                return Conflict("Geçici belgenin süresi doldu. Belgeyi yeniden yükleyin.");
            }

            Student? student = await database.Students.FindAsync(new object[] { userId }, cancellationToken);
            Document? document = await LatestStudentDocument(userId, cancellationToken);
            if (student == null) return NotFound("Öğrenci hesabı bulunamadı.");
            if (CanUploadDocument(document) == false || await IsCompleted(userId, cancellationToken))
            {
                DeletePendingUpload(userId);
                return Conflict("Bilgi formu artık onaylı değil veya başvuru tamamlandı.");
            }

            StudentProfileForm form = CreateSavedForm(student, document);

            if (!AcademicYearValidator.IsValid(
                form.AcademicYear, form.InternshipStartDate, form.InternshipEndDate))
            {
                DeletePendingUpload(userId);
                return Conflict(new
                {
                    message = "Öğretim yılı ile staj tarihleri uyumlu değil. Bilgi formunu kontrol edin.",
                    pendingUploadRemoved = true
                });
            }

            // Onay anını teslim zamanı olarak alıp son teslim gününü tekrar kontrol etme
            DateTime submittedAtUtc = DateTime.UtcNow;
            string? deadlineError = GetDocumentDeadlineError(form.InternshipStartDate, submittedAtUtc);
            if (deadlineError != null)
            {
                DeletePendingUpload(userId);
                return Conflict(new { message = deadlineError, pendingUploadRemoved = true });
            }

            DocumentReadResult extracted;
            List<FieldComparisonResult> comparisons;
            DocumentRuleResult engineerCountRule;
            try
            {
                // Onay sırasında dosyayı aynı ortak okuma akışından yeniden geçirir.
                string text = await documentReaderService.ReadTextAsync(
                    pendingPath,
                    cancellationToken);
                extracted = ek16FieldExtractor.Extract(text, document?.Id ?? 0);
                comparisons = documentFieldComparisonService.Compare(extracted, form);
                engineerCountRule = documentFieldComparisonService.ValidateEngineerCount(extracted);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                DeletePendingUpload(userId);
                logger.LogWarning(exception, "Onaylanacak geçici Ek-16 tekrar okunamadı.");
                return BadRequest("Belge tekrar okunamadı. Lütfen dosyayı yeniden yükleyin.");
            }
            if (comparisons.Count == 0 || comparisons.Any(item => item.Status != FieldComparisonStatus.Match))
            {
                DeletePendingUpload(userId);
                return Conflict(new { message = "Form bilgileri değişti. Belgeyi yeniden yükleyin.", fieldComparisons = comparisons });
            }

            if (engineerCountRule.BlocksApproval)
            {
                DeletePendingUpload(userId);
                return Conflict(new
                {
                    message = engineerCountRule.Message,
                    fieldComparisons = comparisons,
                    engineerCountRule,
                    pendingUploadRemoved = true
                });
            }

            string? previousFilePath = document?.FilePath;
            if (document == null)
            {
                document = new Document { StudentId = userId };
                database.Documents.Add(document);
                await database.SaveChangesAsync(cancellationToken);
            }

            string fileName = $"{Guid.NewGuid():N}{Path.GetExtension(pendingPath)}";
            string directory = Path.Combine(environment.ContentRootPath, "Uploads", "Documents");
            string finalPath = Path.Combine(directory, fileName);
            try
            {
                Directory.CreateDirectory(directory);
                System.IO.File.Copy(pendingPath, finalPath);
                await using Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction transaction =
                    await database.Database.BeginTransactionAsync(cancellationToken);
                document.OriginalFileName = Path.GetFileName(
                    HttpContext.Session.GetString("PendingDocumentFileName") ?? fileName);
                document.FilePath = $"Uploads/Documents/{fileName}";
                document.UploadedAt = submittedAtUtc;
                document.Status = DocumentStatus.Approved;
                document.InternshipStartDate = form.InternshipStartDate;
                document.InternshipEndDate = form.InternshipEndDate;
                document.WeeklyWorkDays = string.Join(",", form.InternshipDays);
                extracted.DocumentId = document.Id;

                DocumentReadResult? previousResult = await database.DocumentReadResults
                    .FirstOrDefaultAsync(item => item.DocumentId == document.Id, cancellationToken);
                if (previousResult != null) database.DocumentReadResults.Remove(previousResult);
                database.DocumentReadResults.Add(extracted);
                await database.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                TryDeleteUploadFile(finalPath);
                logger.LogError(exception, "Öğrenci onayından sonra Ek-16 kaydedilemedi.");
                return StatusCode(500, "Belge kaydedilemedi. Geçici dosya korunmuştur; tekrar deneyin.");
            }
            catch (OperationCanceledException)
            {
                TryDeleteUploadFile(finalPath);
                throw;
            }

            DeletePendingUpload(userId);
            DeleteStoredDocument(previousFilePath, finalPath);
            string confirmationMessage = engineerCountRule.Status == DocumentRuleStatus.Warning
                ? $"Ek-16 onaylandı ve admin incelemesine gönderildi. {engineerCountRule.Message}"
                : "Ek-16 onaylandı ve admin incelemesine gönderildi.";
            return Ok(new { message = confirmationMessage, engineerCountRule });
        }

        // Öğrenci onayını iptal ettiğinde geçici belgeyi silme
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult CancelDocumentUpload()
        {
            DeletePendingUpload(Convert.ToInt32(HttpContext.Session.GetInt32("UserId")));
            return Ok(new { message = "Bekleyen belge silindi." });
        }

        // Öğrenciye ait son belgeyi getirme
        private async Task<Document?> LatestStudentDocument(int userId, CancellationToken cancellationToken)
        {
            return await database.Documents.Where(item => item.StudentId == userId)
                .OrderByDescending(item => item.UploadedAt).ThenByDescending(item => item.Id)
                .FirstOrDefaultAsync(cancellationToken);
        }

        // Öğrencinin tamamlanmış belgesi olup olmadığını kontrol etme
        private Task<bool> IsCompleted(int userId, CancellationToken cancellationToken)
        {
            return database.Documents.AnyAsync(item =>
                item.StudentId == userId && item.Status == DocumentStatus.Completed, cancellationToken);
        }

        // Staj başlangıcından son teslim tarihini hesaplama
        private static DateTime? GetDocumentDeadline(DateTime internshipStartDate)
        {
            DateTime startDate = internshipStartDate.Date;
            return startDate >= DateTime.MinValue.AddDays(DocumentSubmissionLeadDays)
                ? startDate.AddDays(-DocumentSubmissionLeadDays)
                : null;
        }

        // Yükleme ve onay işlemlerinde Türkiye saatine göre teslim gününü kontrol etme
        private static string? GetDocumentDeadlineError(DateTime internshipStartDate, DateTime attemptedAtUtc)
        {
            DateTime? deadline = GetDocumentDeadline(internshipStartDate);
            if (deadline == null)
                return "Kaydedilmiş staj başlangıç tarihi geçersiz. Önce bilgi formunu güncelleyin.";

            DateTime attemptedDay = TimeZoneInfo.ConvertTimeFromUtc(attemptedAtUtc, TurkeyTimeZone).Date;
            if (attemptedDay <= deadline.Value)
                return null;

            string deadlineText = deadline.Value.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture);
            return $"Ek-16, staj başlangıcından en az {DocumentSubmissionLeadDays} gün önce teslim edilmelidir. Son teslim tarihi: {deadlineText}.";
        }

        private static StudentProfileForm CreateSavedForm(Student student, Document? document)
        {
            return new StudentProfileForm
            {
                Email = student.Email,
                StudentNumber = student.StudentNumber,
                FullName = string.IsNullOrWhiteSpace(student.FullName) ? student.UserName : student.FullName,
                IdentityNumber = student.IdentityNumber,
                Nationality = student.Nationality,
                BirthDate = student.BirthDate,
                Address = student.Address,
                PhoneNumber = student.PhoneNumber,
                Department = student.Department,
                AcademicYear = student.AcademicYear,
                PreviousInternshipDays = student.PreviousInternshipDays,
                HealthAidStatus = student.HealthAidStatus,
                InternshipStartDate = document?.InternshipStartDate ?? DateTime.MinValue,
                InternshipEndDate = document?.InternshipEndDate ?? DateTime.MinValue,
                InternshipDays = document?.WeeklyWorkDays
                    .Split(',', StringSplitOptions.RemoveEmptyEntries).ToList() ?? []
            };
        }

        private static string GetProfileStatus(Document? document)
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
        private static bool CanUploadDocument(Document? document)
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

        private string GetPendingDirectory()
        {
            return Path.Combine(environment.ContentRootPath, "Uploads", "PendingDocuments");
        }

        // Oturum anahtarıyla öğrencinin geçici dosya yolunu bulma
        private string? GetPendingUploadPath(int userId)
        {
            string? token = HttpContext.Session.GetString("PendingDocumentToken");
            string? extension = HttpContext.Session.GetString("PendingDocumentExtension");
            if (!Guid.TryParseExact(token, "N", out _) ||
                extension is not (".docx" or ".pdf" or ".jpg" or ".jpeg" or ".png"))
                return null;

            return Path.Combine(GetPendingDirectory(), $"{userId}_{token}{extension}");
        }

        // Öğrencinin geçici dosyasını ve oturum bilgilerini temizleme
        private void DeletePendingUpload(int userId)
        {
            string? path = GetPendingUploadPath(userId);
            if (path != null)
                TryDeleteUploadFile(path);

            HttpContext.Session.Remove("PendingDocumentToken");
            HttpContext.Session.Remove("PendingDocumentExtension");
            HttpContext.Session.Remove("PendingDocumentFileName");
        }

        // Önceki belge dosyasını güvenli konumdan silme
        private void DeleteStoredDocument(string? relativePath, string currentPath)
        {
            if (string.IsNullOrWhiteSpace(relativePath))
                return;

            try
            {
                string directory = Path.GetFullPath(Path.Combine(
                    environment.ContentRootPath, "Uploads", "Documents"));
                string previousPath = Path.GetFullPath(Path.Combine(
                    environment.ContentRootPath,
                    relativePath.Replace('/', Path.DirectorySeparatorChar)));
                if (string.Equals(Path.GetDirectoryName(previousPath), directory,
                        StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(previousPath, currentPath, StringComparison.OrdinalIgnoreCase))
                    TryDeleteUploadFile(previousPath);
            }
            catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
            {
                logger.LogWarning(exception, "Önceki Ek-16 dosyasının yolu okunamadı.");
            }
        }

        //Yükleme artığını silmeyi deneme ve silme hatasını kaydetme
        private void TryDeleteUploadFile(string path)
        {
            try
            {
                if (System.IO.File.Exists(path))
                    System.IO.File.Delete(path);
            }
            catch (Exception exception)
            {
                // Temizlik hatası da loglanır; dosya yolu/istisna kullanıcıya gösterilmez.
                logger.LogError(exception, "Yükleme artığı silinemedi: {Path}", path);
            }
        }
    }
}
