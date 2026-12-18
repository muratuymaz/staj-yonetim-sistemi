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
        private readonly StudentDocumentFileService documentFiles;

        //Yüklenmesine izin verilen en büyük dosya boyutu
        private const long MaxFileSize = 10 * 1024 * 1024;

        // Controller'ın veritabanı, dosya ve belge işlemlerindeki gerekli servisler
        public StudentController(
            StajDbContext database,
            IWebHostEnvironment environment,
            DocumentFileValidator fileValidator,
            DocumentReaderService documentReaderService,
            Ek16FieldExtractor ek16FieldExtractor,
            DocumentFieldComparisonService documentFieldComparisonService,
            ILogger<StudentController> logger,
            StudentDocumentFileService documentFiles)
        {
            // Enjekte edilen bağımlılıkları controller içinde kullanmak için saklama
            this.database = database;
            this.environment = environment;
            this.fileValidator = fileValidator;
            this.documentReaderService = documentReaderService;
            this.ek16FieldExtractor = ek16FieldExtractor;
            this.documentFieldComparisonService = documentFieldComparisonService;
            this.logger = logger;
            this.documentFiles = documentFiles;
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
                return ErrorResponse(404, "Öğrenci bilgileri henüz kaydedilmedi.");
            }

            // Hesap şifresi ve rolü yerine yalnızca profil bilgilerini gönderme
            Document? savedForm = database.Documents
                .Where(document => document.StudentId == userId)
                .OrderByDescending(document => document.UploadedAt)
                .ThenByDescending(document => document.Id)
                .FirstOrDefault();

            StudentProfileForm profile = StudentProfileService.CreateSavedForm(student, savedForm);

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

            string? documentDeadline = StudentProfileService.GetDocumentDeadline(profile.InternshipStartDate)
                ?.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture);

            return Json(new { profile, profileStatus = StudentProfileService.GetProfileStatus(savedForm), documentDeadline });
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
                    return ErrorResponse(400, "Geçerli bir Google Form bağlantısı girin.");
                }
            }

            if (!ModelState.IsValid || form.BirthDate == DateTime.MinValue ||
                form.BirthDate > DateTime.Today || form.HealthAidStatus is < 1 or > 6)
                return ErrorResponse(400, "Öğrenci bilgilerini kontrol edin.");

            form.FirstName = form.FirstName.Trim();
            form.LastName = form.LastName.Trim();
            form.StudentNumber = form.StudentNumber.Trim();
            form.IdentityNumber = form.IdentityNumber.Trim();
            form.Nationality = form.Nationality.Trim();
            form.Address = form.Address.Trim();
            form.Department = form.Department.Trim();
            form.AcademicYear = form.AcademicYear.Trim();
            form.Email = form.Email.Trim();
            form.PhoneNumber = form.PhoneNumber.Trim();

            if (!IdentityNumberValidator.IsValid(form.IdentityNumber, form.Nationality))
                return ErrorResponse(400, "Kimlik numarasını uyruk seçimine göre kontrol edin.");

            // Telefon "+90 xxx xxx xx xx" ve adres sırası kontrolü (şartname 6.1)
            string? formatError = StudentProfileValidator.ValidatePhoneAndAddress(form);
            if (formatError != null)
                return ErrorResponse(400, formatError);

            if (new EmailAddressAttribute().IsValid(form.Email) == false ||
                form.PreviousInternshipDays < 0 ||
                new[] { form.FullName, form.StudentNumber, form.IdentityNumber, form.Nationality,
                    form.Address, form.Department, form.AcademicYear, form.Email, form.PhoneNumber }
                    .Any(string.IsNullOrWhiteSpace))
                return ErrorResponse(400, "Zorunlu alanları ve e-posta adresini kontrol edin.");

            if (form.InternshipStartDate == DateTime.MinValue ||
                form.InternshipEndDate == DateTime.MinValue ||
                form.InternshipEndDate < form.InternshipStartDate)
                return ErrorResponse(400, "Staj başlangıç ve bitiş tarihlerini kontrol edin.");

            if (!AcademicYearValidator.IsValid(
                form.AcademicYear, form.InternshipStartDate, form.InternshipEndDate))
                return ErrorResponse(400, "Öğretim yılı ve staj tarihlerini kontrol edin.");

            string? daysError = StudentProfileValidator.ValidateInternshipDays(form);
            if (daysError != null) return ErrorResponse(400, daysError);

            // Girilen mühendis sayısına göre bölüm bilgilerini kontrol etme
            if (form.EngineerCount.HasValue && (form.EngineerCount < 1 ||
                (form.EngineerCount < 5 && (form.EngineerDepartments.Count != form.EngineerCount ||
                    form.EngineerDepartments.Any(string.IsNullOrWhiteSpace)))))
                return ErrorResponse(400, "Mühendis sayısını ve mezuniyet bölümlerini kontrol edin.");

            int userId = Convert.ToInt32(HttpContext.Session.GetInt32("UserId"));
            Student? student = await database.Students.FindAsync(
                new object[] { userId }, cancellationToken);
            if (student == null)
                return ErrorResponse(404, "Öğrenci hesabı bulunamadı.");

            bool hasCompletedDocument = await database.Documents.AnyAsync(item =>
                item.StudentId == userId && item.Status == DocumentStatus.Completed,
                cancellationToken);
            if (hasCompletedDocument)
                return ErrorResponse(409, "Tamamlanan başvurunun bilgileri öğrenci tarafından değiştirilemez.");

            bool duplicateStudent = await database.Students.AnyAsync(item =>
                item.Id != userId &&
                (item.StudentNumber == form.StudentNumber || item.IdentityNumber == form.IdentityNumber),
                cancellationToken);
            bool duplicateEmail = await database.Users.AnyAsync(item =>
                item.Id != userId && item.Email == form.Email, cancellationToken);
            if (duplicateStudent || duplicateEmail)
                return ErrorResponse(409, "Öğrenci no, kimlik no veya e-posta başka bir hesaba ait.");

            student.FirstName = form.FirstName;
            student.LastName = form.LastName;
            student.StudentNumber = form.StudentNumber;
            student.IdentityNumber = form.IdentityNumber;
            student.Nationality = form.Nationality;
            student.BirthDate = form.BirthDate;
            student.Address = form.Address;
            student.PhoneNumber = form.PhoneNumber;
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
            savedForm.WeeklyWorkDays = string.Join(",", StudentProfileValidator.AllowedDaysFor(form).Where(form.InternshipDays.Contains));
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
            documentFiles.DeletePendingUpload(userId);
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
                StudentProfileForm savedForm = StudentProfileService.CreateSavedForm(student, document);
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
                // Onay kutuları ve imza/kaşe kontrolünün kayıtlı sonucu
                documentRules = readResult == null ? null : documentFieldComparisonService.ValidateApprovalAreas(readResult),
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
            if (student == null) return ErrorResponse(404, "Öğrenci hesabı bulunamadı.");

            Document? document = await LatestStudentDocument(userId, cancellationToken);
            if (await IsCompleted(userId, cancellationToken))
                return ErrorResponse(409, "Tamamlanan Ek-16 belgesi öğrenci tarafından değiştirilemez.");
            if (StudentProfileService.CanUploadDocument(document) == false)
                return ErrorResponse(409, "Bilgi formu admin tarafından onaylanmadan Ek-16 yüklenemez.");
            if (file == null || file.Length == 0)
                return ErrorResponse(400, "Lütfen Ek-16 dosyası seçin.");
            if (file.Length > MaxFileSize)
                return ErrorResponse(400, "Dosya boyutu en fazla 10 MB olabilir.");

            StudentProfileForm form = StudentProfileService.CreateSavedForm(student, document);
            if (form.HealthAidStatus is < 1 or > 6 ||
                form.InternshipEndDate < form.InternshipStartDate || form.InternshipDays.Count == 0)
                return ErrorResponse(409, "Kaydedilmiş bilgi formu eksik. Önce formu güncelleyin.");

            // Öğretim yılı ve 30 gün kuralı belgeyi okumadan reddetmez, okuma sonrası rapora "Hatalı" olarak eklenir

            string? validationError = await fileValidator.ValidateAsync(file, cancellationToken);
            if (validationError != null) return ErrorResponse(400, validationError);
            string extension = Path.GetExtension(file.FileName).ToLowerInvariant();

            // Eski Word (.doc) dosyası geçerli bir belgedir ama içeriği okunamaz, öğrenciye ne yapacağını söyleme
            if (extension == ".doc")
                return ErrorResponse(400, "Eski Word (.doc) dosyalarının içeriği okunamıyor. " +
                    "Belgeyi Word'de \"Farklı Kaydet\" ile .docx olarak kaydedip yükleyin veya PDF olarak yükleyin.");

            if (extension is not (".docx" or ".pdf" or ".jpg" or ".jpeg" or ".png"))
                return ErrorResponse(400, "Yalnızca DOCX, PDF, JPG, JPEG ve PNG dosyaları yükleyebilirsiniz.");

            documentFiles.DeletePendingUpload(userId);
            string token = Guid.NewGuid().ToString("N");
            string pendingPath = Path.Combine(documentFiles.GetPendingDirectory(), $"{userId}_{token}{extension}");
            try
            {
                Directory.CreateDirectory(documentFiles.GetPendingDirectory());
                await using (FileStream output = new(
                    pendingPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    await file.CopyToAsync(output, cancellationToken);
                }
                byte[] fileHash = await StudentDocumentFileService.GetFileHashAsync(pendingPath, cancellationToken);
                // Belge türüne uygun yerel okuyucuyu veya gerektiğinde OCR'ı asenkron çalıştırır.
                DocumentTextResult content = await documentReaderService.ReadAsync(
                    pendingPath,
                    cancellationToken);
                if (string.IsNullOrWhiteSpace(content.Text))
                    throw new InvalidDataException("Belgeden okunabilir metin alınamadı.");

                DocumentReadResult extracted = ek16FieldExtractor.Extract(content, document?.Id ?? 0);
                List<FieldComparisonResult> comparisons = documentFieldComparisonService.Compare(extracted, form);
                DocumentRuleResult engineerCountRule = documentFieldComparisonService.ValidateEngineerCount(extracted);
                // Madde 6.3 ve 6.4: tarih ve dönem kontrolü, onay kutuları, işveren alanları ve imza/kaşe kontrolü
                List<DocumentRuleResult> documentRules = documentFieldComparisonService.ValidateDates(extracted, form, DateTime.UtcNow);
                documentRules.AddRange(documentFieldComparisonService.ValidateApprovalAreas(extracted));
                bool matches = comparisons.Count > 0 && comparisons.All(item => item.Status == FieldComparisonStatus.Match);
                if (!matches)
                {
                    documentFiles.TryDeleteUploadFile(pendingPath);
                    return Ok(new
                    {
                        message = "Belgedeki bilgiler form ile eşleşmedi. Ek-16'yı düzeltip yeniden yükleyin.",
                        fieldComparisons = comparisons,
                        engineerCountRule,
                        documentRules,
                        awaitingStudentApproval = false
                    });
                }

                if (engineerCountRule.BlocksApproval)
                {
                    documentFiles.TryDeleteUploadFile(pendingPath);
                    return Ok(new
                    {
                        message = engineerCountRule.Message,
                        fieldComparisons = comparisons,
                        engineerCountRule,
                        documentRules,
                        awaitingStudentApproval = false
                    });
                }

                List<DocumentRuleResult> blockingRules = documentRules.Where(rule => rule.BlocksApproval).ToList();
                if (blockingRules.Count > 0)
                {
                    documentFiles.TryDeleteUploadFile(pendingPath);
                    return Ok(new
                    {
                        message = string.Join(" ", blockingRules.Select(rule => rule.Message)),
                        fieldComparisons = comparisons,
                        engineerCountRule,
                        documentRules,
                        awaitingStudentApproval = false
                    });
                }

                documentFiles.SavePendingResult(pendingPath, fileHash, extracted);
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
                    documentRules,
                    uploadToken = token,
                    awaitingStudentApproval = true
                });
            }
            catch (OperationCanceledException)
            {
                documentFiles.TryDeleteUploadFile(pendingPath);
                throw;
            }
            catch (Exception exception)
            {
                documentFiles.TryDeleteUploadFile(pendingPath);
                logger.LogWarning(exception, "Ek-16 geçici alana yazılamadı veya okunamadı.");
                return ErrorResponse(400, exception is InvalidDataException
                    ? exception.Message
                    : "Belge okunamadı. Dosyayı kontrol edip yeniden yükleyin.");
            }
        }

        // Öğrenci onayından sonra belgeyi kaydetme ve admin incelemesine gönderme
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ConfirmDocumentUpload(string? uploadToken, CancellationToken cancellationToken)
        {
            if (!IsCurrentUpload(uploadToken))
                return Conflict(new { message = "Bu yükleme artık geçerli değil. Son yüklediğiniz belgeyi kontrol edin.", pendingUploadRemoved = true });

            int userId = Convert.ToInt32(HttpContext.Session.GetInt32("UserId"));
            string? pendingPath = documentFiles.GetPendingUploadPath(userId);
            if (pendingPath == null || System.IO.File.Exists(pendingPath) == false)
            {
                documentFiles.DeletePendingUpload(userId);
                return ErrorResponse(409, "Geçici belge bulunamadı veya süresi doldu. Belgeyi yeniden yükleyin.");
            }
            if (System.IO.File.GetLastWriteTimeUtc(pendingPath) < DateTime.UtcNow.AddMinutes(-30))
            {
                documentFiles.DeletePendingUpload(userId);
                return ErrorResponse(409, "Geçici belgenin süresi doldu. Belgeyi yeniden yükleyin.");
            }

            Student? student = await database.Students.FindAsync(new object[] { userId }, cancellationToken);
            Document? document = await LatestStudentDocument(userId, cancellationToken);
            if (student == null) return ErrorResponse(404, "Öğrenci hesabı bulunamadı.");
            if (StudentProfileService.CanUploadDocument(document) == false || await IsCompleted(userId, cancellationToken))
            {
                documentFiles.DeletePendingUpload(userId);
                return ErrorResponse(409, "Bilgi formu artık onaylı değil veya başvuru tamamlandı.");
            }

            StudentProfileForm form = StudentProfileService.CreateSavedForm(student, document);

            if (!AcademicYearValidator.IsValid(
                form.AcademicYear, form.InternshipStartDate, form.InternshipEndDate))
            {
                documentFiles.DeletePendingUpload(userId);
                return Conflict(new
                {
                    message = "Öğretim yılı ile staj tarihleri uyumlu değil. Bilgi formunu kontrol edin.",
                    pendingUploadRemoved = true
                });
            }

            // Onay anını teslim zamanı olarak alıp son teslim gününü tekrar kontrol etme
            DateTime submittedAtUtc = DateTime.UtcNow;
            string? deadlineError = StudentProfileService.GetDocumentDeadlineError(form.InternshipStartDate, submittedAtUtc);
            if (deadlineError != null)
            {
                documentFiles.DeletePendingUpload(userId);
                return Conflict(new { message = deadlineError, pendingUploadRemoved = true });
            }

            // OCR sonucunu oturumdan alıp güncel form bilgileriyle yeniden karşılaştırma
            DocumentReadResult? extracted = documentFiles.GetPendingResult(pendingPath);
            if (extracted == null || extracted.DocumentId != document?.Id)
            {
                documentFiles.DeletePendingUpload(userId);
                return Conflict(new { message = "Belge okuma sonucu geçersiz. Ek-16 dosyasını yeniden yükleyin.", pendingUploadRemoved = true });
            }

            List<FieldComparisonResult> comparisons = documentFieldComparisonService.Compare(extracted, form);
            DocumentRuleResult engineerCountRule = documentFieldComparisonService.ValidateEngineerCount(extracted);
            List<DocumentRuleResult> documentRules = documentFieldComparisonService.ValidateApprovalAreas(extracted);
            if (comparisons.Count == 0 || comparisons.Any(item => item.Status != FieldComparisonStatus.Match))
            {
                documentFiles.DeletePendingUpload(userId);
                return Conflict(new { message = "Form bilgileri değişti. Belgeyi yeniden yükleyin.", fieldComparisons = comparisons });
            }

            if (engineerCountRule.BlocksApproval)
            {
                documentFiles.DeletePendingUpload(userId);
                return Conflict(new
                {
                    message = engineerCountRule.Message,
                    fieldComparisons = comparisons,
                    engineerCountRule,
                    pendingUploadRemoved = true
                });
            }

            List<DocumentRuleResult> blockingRules = documentRules.Where(rule => rule.BlocksApproval).ToList();
            if (blockingRules.Count > 0)
            {
                documentFiles.DeletePendingUpload(userId);
                return Conflict(new
                {
                    message = string.Join(" ", blockingRules.Select(rule => rule.Message)),
                    fieldComparisons = comparisons,
                    documentRules,
                    pendingUploadRemoved = true
                });
            }

            if (document == null)
            {
                document = new Document { StudentId = userId };
                database.Documents.Add(document);
                await database.SaveChangesAsync(cancellationToken);
            }

            try
            {
                await documentFiles.SaveApprovedDocumentAsync(document, pendingPath, form, extracted,
                    submittedAtUtc, HttpContext.Session.GetString("PendingDocumentFileName"), cancellationToken);
            }
            catch (InvalidDataException exception)
            {
                documentFiles.DeletePendingUpload(userId);
                return Conflict(new { message = exception.Message, pendingUploadRemoved = true });
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                logger.LogError(exception, "Öğrenci onayından sonra Ek-16 kaydedilemedi.");
                return ErrorResponse(500, "Belge kaydedilemedi. Geçici dosya korunmuştur; tekrar deneyin.");
            }

            documentFiles.DeletePendingUpload(userId);
            string confirmationMessage = engineerCountRule.Status == DocumentRuleStatus.Warning
                ? $"Ek-16 onaylandı ve admin incelemesine gönderildi. {engineerCountRule.Message}"
                : "Ek-16 onaylandı ve admin incelemesine gönderildi.";
            return Ok(new { message = confirmationMessage, engineerCountRule });
        }

        // Eski sekmeden yeni belgeyi onaylamayı veya silmeyi engelleme
        private bool IsCurrentUpload(string? uploadToken)
        {
            return !string.IsNullOrEmpty(uploadToken) &&
                uploadToken == HttpContext.Session.GetString("PendingDocumentToken");
        }

        // Öğrenci onayını iptal ettiğinde geçici belgeyi silme
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult CancelDocumentUpload(string? uploadToken)
        {
            if (!IsCurrentUpload(uploadToken))
                return ErrorResponse(409, "Bu yükleme artık geçerli değil.");

            documentFiles.DeletePendingUpload(Convert.ToInt32(HttpContext.Session.GetInt32("UserId")));
            return Ok(new { message = "Bekleyen belge silindi." });
        }

        // Hata mesajını durum koduyla birlikte gönderme
        private ObjectResult ErrorResponse(int statusCode, string message)
        {
            return StatusCode(statusCode, new { message });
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


    }
}
