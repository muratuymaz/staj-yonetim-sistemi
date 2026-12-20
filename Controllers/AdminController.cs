using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.ComponentModel.DataAnnotations;
using StajYonetimSistemi.Data;
using StajYonetimSistemi.Filters;
using StajYonetimSistemi.Models;
using StajYonetimSistemi.Services;

namespace StajYonetimSistemi.Controllers
{
    [SessionAuthorize("Admin")]
    public class AdminController : Controller
    {
        private readonly StajDbContext database;
        private readonly StudentDatasetImportService datasetImportService;
        private readonly DocumentFieldComparisonService comparisonService;
        private readonly Ek17Service ek17Service;
        private readonly GoogleFormSubmissionService googleFormService;
        private readonly IWebHostEnvironment environment;
        private readonly ILogger<AdminController> logger;

        public AdminController(
            StajDbContext database,
            StudentDatasetImportService datasetImportService,
            DocumentFieldComparisonService comparisonService,
            Ek17Service ek17Service,
            GoogleFormSubmissionService googleFormService,
            IWebHostEnvironment environment,
            ILogger<AdminController> logger)
        {
            this.database = database;
            this.datasetImportService = datasetImportService;
            this.comparisonService = comparisonService;
            this.ek17Service = ek17Service;
            this.googleFormService = googleFormService;
            this.environment = environment;
            this.logger = logger;
        }

        public async Task<IActionResult> Index(CancellationToken cancellationToken)
        {
            List<Student> students = await database.Students
                .AsNoTracking()
                .OrderBy(student => student.LastName)
                .ThenBy(student => student.FirstName)
                .ToListAsync(cancellationToken);

            Dictionary<int, Document> latestDocuments = (await database.Documents
                    .AsNoTracking()
                    .OrderByDescending(document => document.UploadedAt)
                    .ThenByDescending(document => document.Id)
                    .ToListAsync(cancellationToken))
                .GroupBy(document => document.StudentId)
                .ToDictionary(group => group.Key, group => group.First());

            // CSV referansları ile kendi hesabını oluşturan öğrencileri ayrı gösterme
            AdminDashboardViewModel model = new AdminDashboardViewModel();
            model.TestStudents = await database.TestStudents
                .AsNoTracking()
                .OrderBy(student => student.FullName)
                .ThenBy(student => student.StudentNumber)
                .ToListAsync(cancellationToken);
            model.Students = students
                .Select(student => CreateStudentRow(student, latestDocuments))
                .ToList();

            return View(model);
        }

        // Seçilen tamamlanan belgelerle Ek-17 dosyasını indirme
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateEk17(List<int> documentIds, CancellationToken cancellationToken)
        {
            try
            {
                byte[] file = await ek17Service.CreateAsync(documentIds, cancellationToken);
                return File(file, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "Ek-17.xlsx");
            }
            catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or IOException)
            {
                logger.LogWarning(exception, "Ek-17 oluşturulamadı.");
                TempData["Ek17Error"] = exception is IOException
                    ? "Ek-17 şablonu okunamadı."
                    : exception.Message;
                return RedirectToAction(nameof(Index));
            }
        }

        // Admin tarafından test veri setini referans tablosuna aktarma
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ImportDataset(
            IFormFile? datasetFile,
            CancellationToken cancellationToken)
        {
            StudentDatasetImportResult result = await datasetImportService.ImportAsync(
                datasetFile,
                cancellationToken);

            if (result.IsSuccess)
            {
                TempData["DatasetMessage"] =
                    $"CSV referans verisi kaydedildi. Yeni: {result.AddedCount}, güncellenen referans: {result.UpdatedCount}.";
                TempData["DatasetMessageType"] = "success";
            }
            else
            {
                string fileName = Path.GetFileName(datasetFile?.FileName ?? "CSV");
                TempData["DatasetMessage"] = $"{fileName}: {string.Join(" ", result.Errors.Take(5))}";
                TempData["DatasetMessageType"] = "error";
            }

            return RedirectToAction(nameof(Index));
        }

        // Seçilen öğrencinin kayıt, referans ve belge karşılaştırmasını getirme
        [HttpGet]
        public async Task<IActionResult> StudentDetails(int studentId, CancellationToken cancellationToken)
        {
            Student? student = await database.Students
                .AsNoTracking()
                .FirstOrDefaultAsync(item => item.Id == studentId, cancellationToken);
            if (student == null)
                return NotFound();

            Document? document = await LatestDocument(studentId, cancellationToken);
            DocumentReadResult? readResult = document == null ? null : await database.DocumentReadResults
                .AsNoTracking()
                .FirstOrDefaultAsync(item => item.DocumentId == document.Id, cancellationToken);
            TestStudent? reference = await database.TestStudents
                .AsNoTracking()
                .FirstOrDefaultAsync(item => item.StudentNumber == student.StudentNumber, cancellationToken);

            StudentProfileForm profile = CreateSavedForm(student, document);
            List<FieldComparisonResult>? referenceComparisons = reference == null
                ? null
                : comparisonService.CompareStudentWithReference(student, reference);
            bool profileIsReviewing = document?.Status == DocumentStatus.ProfileReviewing;
            bool referenceMatches = AllFieldsMatch(referenceComparisons);
            bool hasReviewableDocument = document != null &&
                !string.IsNullOrWhiteSpace(document.FilePath) &&
                document.Status is not (DocumentStatus.ProfileReviewing or DocumentStatus.ProfileApproved);
            List<FieldComparisonResult>? documentComparisons = readResult == null || !hasReviewableDocument
                ? null
                : comparisonService.Compare(readResult, profile);
            DocumentRuleResult? engineerCountRule = readResult == null || !hasReviewableDocument
                ? null
                : comparisonService.ValidateEngineerCount(readResult);
            List<DocumentRuleResult>? documentRules = readResult == null || !hasReviewableDocument
                ? null
                : comparisonService.ValidateApprovalAreas(readResult);
            bool canComplete = document?.Status == DocumentStatus.Approved &&
                AllFieldsMatch(referenceComparisons) && AllFieldsMatch(documentComparisons) &&
                engineerCountRule is { BlocksApproval: false } &&
                documentRules != null && !documentRules.Any(rule => rule.BlocksApproval);

            string statusText = GetDocumentStatusText(document);
            return Json(new
            {
                studentId,
                student.UserName,
                profile,
                documentId = hasReviewableDocument ? document?.Id : null,
                documentName = hasReviewableDocument ? document?.OriginalFileName : null,
                documentStatus = statusText,
                profileStatusText = GetProfileStatusText(document, reference != null, referenceMatches),
                referenceComparisons,
                documentComparisons,
                engineerCountRule,
                documentRules,
                canApproveProfile = profileIsReviewing && referenceMatches,
                canRequestCorrection = profileIsReviewing,
                canComplete,
                googleFormSubmitted = document?.GoogleFormSubmitted ?? false,
                absentDays = document?.AbsentDays ?? ""
            });
        }

        // CSV ile eşleşen öğrenci formunu admin tarafından onaylama
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ApproveProfile(int studentId, CancellationToken cancellationToken)
        {
            ProfileReview review = await LoadProfileReview(studentId, cancellationToken);
            if (review.Student == null)
                return NotFound("Öğrenci bulunamadı.");

            if (review.FormRecord?.Status != DocumentStatus.ProfileReviewing)
                return Conflict("Admin incelemesinde olan bir bilgi formu bulunamadı.");

            // Bilgilerin doğruluğu CSV ile sağlandığı için eşleşmeden onaylamama (şartname 4.3)
            if (review.Reference == null)
                return Conflict("Bu öğrencinin CSV kaydı bulunamadı. Önce Test Veri Seti'nden ekleyin veya öğrenciden düzeltme isteyin.");
            if (!AllFieldsMatch(review.Comparisons))
                return Conflict("Bilgi formu CSV kaydıyla uyuşmuyor. Öğrenciden düzeltme isteyin.");

            review.FormRecord.Status = DocumentStatus.ProfileApproved;
            await database.SaveChangesAsync(cancellationToken);
            return Ok(new { message = "Öğrenci bilgi formu onaylandı." });
        }

        // CSV verilmezse veya uyuşmazsa akış kilitlenmesin diye her durumda düzeltme isteme
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RequestProfileCorrection(
            int studentId,
            CancellationToken cancellationToken)
        {
            ProfileReview review = await LoadProfileReview(studentId, cancellationToken);
            if (review.Student == null)
                return NotFound("Öğrenci bulunamadı.");

            if (review.FormRecord?.Status != DocumentStatus.ProfileReviewing)
                return Conflict("Admin incelemesinde olan bir bilgi formu bulunamadı.");

            review.FormRecord.Status = DocumentStatus.ProfileNeedsCorrection;
            await database.SaveChangesAsync(cancellationToken);
            return Ok(new { message = "Form düzeltme için öğrenciye geri gönderildi." });
        }

        // Öğrenci profilini ve son belgedeki staj bilgilerini admin olarak güncelleme
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SaveStudent(
            int studentId,
            [FromForm] StudentProfileForm form,
            CancellationToken cancellationToken)
        {
            Student? student = await database.Students.FindAsync(new object[] { studentId }, cancellationToken);
            if (student == null)
                return NotFound("Öğrenci bulunamadı.");

            if (!ModelState.IsValid || form.BirthDate == DateTime.MinValue ||
                form.BirthDate > DateTime.Today || form.HealthAidStatus is < 1 or > 6)
                return BadRequest("Öğrenci bilgilerini kontrol edin.");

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
                return BadRequest("Kimlik numarasını uyruk seçimine göre kontrol edin.");

            // Telefon ve adres biçimini kontrol etme (şartname 6.1)
            string? formatError = StudentProfileValidator.ValidatePhoneAndAddress(form);
            if (formatError != null)
                return BadRequest(formatError);

            if (!AcademicYearValidator.IsValid(form.AcademicYear))
                return BadRequest("Öğretim yılı ve yarıyıl bilgisini kontrol edin.");

            if (new EmailAddressAttribute().IsValid(form.Email) == false ||
                new[] { form.FullName, form.StudentNumber, form.IdentityNumber, form.Nationality,
                    form.Address, form.Department, form.AcademicYear, form.Email, form.PhoneNumber }
                    .Any(string.IsNullOrWhiteSpace))
                return BadRequest("Zorunlu alanları eksiksiz doldurun.");

            bool duplicateStudent = await database.Students.AnyAsync(item =>
                item.Id != studentId &&
                (item.StudentNumber == form.StudentNumber || item.IdentityNumber == form.IdentityNumber),
                cancellationToken);
            bool duplicateEmail = await database.Users.AnyAsync(item =>
                item.Id != studentId && item.Email == form.Email, cancellationToken);
            if (duplicateStudent || duplicateEmail)
                return Conflict("Öğrenci no, kimlik no veya e-posta başka bir hesaba ait.");

            Document? document = await LatestDocument(studentId, cancellationToken);
            {
                if (form.InternshipStartDate == DateTime.MinValue ||
                    form.InternshipEndDate < form.InternshipStartDate)
                    return BadRequest("Staj tarihlerini kontrol edin.");

                if (!AcademicYearValidator.IsValid(
                    form.AcademicYear, form.InternshipStartDate, form.InternshipEndDate))
                    return BadRequest("Öğretim yılı ve staj tarihlerini kontrol edin.");

                string? daysError = StudentProfileValidator.ValidateInternshipDays(form);
                if (daysError != null) return BadRequest(daysError);

                if (document == null)
                {
                    document = new Document { StudentId = studentId, Status = DocumentStatus.ProfileReviewing };
                    database.Documents.Add(document);
                }

                document.InternshipStartDate = form.InternshipStartDate;
                document.InternshipEndDate = form.InternshipEndDate;
                document.WeeklyWorkDays = string.Join(",", StudentProfileValidator.AllowedDaysFor(form).Where(form.InternshipDays.Contains));
                // Admin formunda olmayan işyeri ve mühendis bilgilerini kayıtlı belgeden koruma
                string? weekend = form.Workplace?.Weekend;
                StudentProfileService.LoadWorkplaceInformation(form, document);
                form.Workplace ??= new WorkplaceInformation();
                form.Workplace.Weekend = weekend;
                document.EngineerGraduationDepartment = StudentProfileService.PrepareWorkplaceInformation(form);
            }

            student.FirstName = form.FirstName;
            student.LastName = form.LastName;
            student.StudentNumber = form.StudentNumber;
            student.IdentityNumber = form.IdentityNumber;
            student.Nationality = form.Nationality;
            student.BirthDate = form.BirthDate;
            student.Address = form.Address;
            student.Department = form.Department;
            student.AcademicYear = form.AcademicYear;
            student.PreviousInternshipDays = form.PreviousInternshipDays;
            student.Email = form.Email;
            student.PhoneNumber = form.PhoneNumber;
            student.HealthAidStatus = form.HealthAidStatus;
            // Güncellemeden sonra belgenin eski onayına güvenmeme
            if (document != null)
            {
                DocumentReadResult? readResult = await database.DocumentReadResults
                    .AsNoTracking()
                    .FirstOrDefaultAsync(item => item.DocumentId == document.Id, cancellationToken);
                TestStudent? reference = await database.TestStudents
                    .AsNoTracking()
                    .FirstOrDefaultAsync(item => item.StudentNumber == student.StudentNumber, cancellationToken);
                bool documentMatches = readResult != null &&
                    AllFieldsMatch(comparisonService.Compare(readResult, form));
                bool referenceMatches = reference != null &&
                    AllFieldsMatch(comparisonService.CompareStudentWithReference(student, reference));

                document.Status = !documentMatches
                    ? (readResult == null
                        ? (string.IsNullOrWhiteSpace(document.FilePath)
                            ? DocumentStatus.ProfileReviewing
                            : DocumentStatus.Reviewing)
                        : DocumentStatus.Incomplete)
                    : document.Status == DocumentStatus.Completed && referenceMatches
                        ? DocumentStatus.Completed
                        : document.Status == DocumentStatus.Approved && referenceMatches
                            ? DocumentStatus.Approved
                            : DocumentStatus.AwaitingStudentApproval;
            }

            try
            {
                await database.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException)
            {
                return Conflict("Öğrenci bilgileri kaydedilemedi. Tekrarlanan alanları kontrol edin.");
            }

            return Ok(new { message = "Öğrenci bilgileri kaydedildi." });
        }

        // Seçilen Ek-16 belgesini ve ona bağlı okuma sonucunu silme
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteDocument(int documentId, CancellationToken cancellationToken)
        {
            Document? document = await database.Documents.FindAsync(
                new object[] { documentId }, cancellationToken);
            if (document == null)
                return NotFound("Belge bulunamadı.");

            // Panelde gösterilen son belge dışında bir belgeyi bu işlemle silmeme
            Document? latestDocument = await LatestDocument(document.StudentId, cancellationToken);
            if (latestDocument?.Id != documentId)
                return BadRequest("Yalnızca öğrencinin son yüklediği belge silinebilir.");

            DocumentReadResult? readResult = await database.DocumentReadResults
                .FirstOrDefaultAsync(item => item.DocumentId == documentId, cancellationToken);
            if (readResult != null)
                database.DocumentReadResults.Remove(readResult);

            database.Documents.Remove(document);
            await database.SaveChangesAsync(cancellationToken);

            // Veritabanı kaydı silindikten sonra yüklenen dosyayı da temizleme
            string documentsDirectory = Path.GetFullPath(Path.Combine(
                environment.ContentRootPath, "Uploads", "Documents"));
            string filePath = Path.GetFullPath(Path.Combine(environment.ContentRootPath,
                document.FilePath.Replace('/', Path.DirectorySeparatorChar)));
            if (string.Equals(Path.GetDirectoryName(filePath), documentsDirectory,
                StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    System.IO.File.Delete(filePath);
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    logger.LogWarning(exception, "Silinen belge dosyası temizlenemedi: {Path}", filePath);
                }
            }

            return Ok(new { message = "Ek-16 belgesi silindi." });
        }

        // Ek-16 dosyasını admin için açma, DOCX dosyasını indirme
        [HttpGet]
        public async Task<IActionResult> DocumentFile(int documentId, CancellationToken cancellationToken)
        {
            Document? document = await database.Documents.FindAsync(new object[] { documentId }, cancellationToken);
            if (document == null || string.IsNullOrWhiteSpace(document.FilePath))
                return NotFound("Belge dosyası bulunamadı.");

            // Yalnızca belge klasöründeki dosyaları açma
            string directory = Path.GetFullPath(Path.Combine(environment.ContentRootPath, "Uploads", "Documents"));
            string filePath = Path.GetFullPath(Path.Combine(environment.ContentRootPath,
                document.FilePath.Replace('/', Path.DirectorySeparatorChar)));
            if (!string.Equals(Path.GetDirectoryName(filePath), directory, StringComparison.OrdinalIgnoreCase) ||
                !System.IO.File.Exists(filePath))
                return NotFound("Belge dosyası bulunamadı.");

            string extension = Path.GetExtension(filePath).ToLowerInvariant();
            string contentType;
            if (extension == ".pdf")
                contentType = "application/pdf";
            else if (extension == ".png")
                contentType = "image/png";
            else if (extension == ".jpg" || extension == ".jpeg")
                contentType = "image/jpeg";
            else
                contentType = "application/vnd.openxmlformats-officedocument.wordprocessingml.document";

            if (extension == ".docx")
                return PhysicalFile(filePath, contentType, document.OriginalFileName ?? "ek16.docx");
            return PhysicalFile(filePath, contentType);
        }

        // Onaylanan son belgeyi admin tarafından tamamlandı durumuna geçirme
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CompleteDocument(int documentId, string? absentDays, CancellationToken cancellationToken)
        {
            Document? document = await database.Documents.FindAsync(
                new object[] { documentId }, cancellationToken);
            if (document == null)
                return NotFound();

            bool hasNewerDocument = await database.Documents.AnyAsync(item =>
                item.StudentId == document.StudentId && item.Id != document.Id &&
                (item.UploadedAt > document.UploadedAt ||
                 (item.UploadedAt == document.UploadedAt && item.Id > document.Id)), cancellationToken);

            if (hasNewerDocument || document.Status != DocumentStatus.Approved)
                return BadRequest("Yalnızca öğrencinin son onaylanan belgesi tamamlanabilir.");

            Student? student = await database.Students.FindAsync(
                new object[] { document.StudentId }, cancellationToken);
            TestStudent? reference = student == null ? null : await database.TestStudents
                .AsNoTracking()
                .FirstOrDefaultAsync(item => item.StudentNumber == student.StudentNumber, cancellationToken);
            DocumentReadResult? readResult = await database.DocumentReadResults
                .AsNoTracking()
                .FirstOrDefaultAsync(item => item.DocumentId == document.Id, cancellationToken);

            if (student == null || reference == null || readResult == null ||
                !AcademicYearValidator.IsValid(
                    student.AcademicYear,
                    document.InternshipStartDate ?? DateTime.MinValue,
                    document.InternshipEndDate ?? DateTime.MinValue) ||
                comparisonService.ValidateEngineerCount(readResult).BlocksApproval ||
                comparisonService.ValidateApprovalAreas(readResult).Any(rule => rule.BlocksApproval) ||
                !AllFieldsMatch(comparisonService.CompareStudentWithReference(student, reference)) ||
                !AllFieldsMatch(comparisonService.Compare(readResult, CreateSavedForm(student, document))))
                return BadRequest("Belge, öğrenci formu ve CSV referansı eşleşmeden tamamlanamaz.");

            absentDays = string.IsNullOrWhiteSpace(absentDays) ? "Yok" : absentDays.Trim();
            if (absentDays.Length > 200)
                return BadRequest("Devam edilmeyen gün bilgisi en fazla 200 karakter olabilir.");

            document.AbsentDays = absentDays;
            document.Status = DocumentStatus.Completed;
            await database.SaveChangesAsync(cancellationToken);
            return await SendCompletedDocument(document, student, cancellationToken);
        }

        // Başarısız veya eksik gönderimi yönetici isteğiyle tekrar deneme
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RetryGoogleForm(int documentId, CancellationToken cancellationToken)
        {
            Document? document = await database.Documents.FindAsync(new object[] { documentId }, cancellationToken);
            if (document == null || document.Status != DocumentStatus.Completed)
                return BadRequest("Yalnızca tamamlanan belgeler gönderilebilir.");
            if (document.GoogleFormSubmitted)
                return BadRequest("Bu belge için gönderim zaten kaydedilmiş.");
            Student? student = await database.Students.FindAsync(new object[] { document.StudentId }, cancellationToken);
            if (student == null) return NotFound();
            return await SendCompletedDocument(document, student, cancellationToken);
        }

        private async Task<IActionResult> SendCompletedDocument(Document document, Student student, CancellationToken cancellationToken)
        {
            try
            {
                await googleFormService.SendAsync(student, document, cancellationToken);
                document.GoogleFormSubmitted = true;
                await database.SaveChangesAsync(cancellationToken);
                return Ok(new { message = "Belge tamamlandı ve Google Form'a gönderildi.", sent = true });
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                logger.LogWarning(exception, "Google Form gönderimi doğrulanamadı. Belge: {DocumentId}", document.Id);
                return Ok(new { message = "Belge tamamlandı; Google Form gönderimi doğrulanamadı. Tekrar denemeden önce form yanıtlarını kontrol edin.", sent = false });
            }
        }

        private Task<Document?> LatestDocument(int studentId, CancellationToken cancellationToken)
        {
            return database.Documents
                .Where(item => item.StudentId == studentId)
                .OrderByDescending(item => item.UploadedAt)
                .ThenByDescending(item => item.Id)
                .FirstOrDefaultAsync(cancellationToken);
        }

        private static bool AllFieldsMatch(List<FieldComparisonResult>? comparisons)
        {
            return comparisons != null && comparisons.All(item => item.Status == FieldComparisonStatus.Match);
        }

        private static StudentProfileForm CreateSavedForm(Student student, Document? document)
        {
            StudentProfileForm profile = new StudentProfileForm
            {
                FirstName = student.FirstName ?? "",
                LastName = student.LastName ?? "",
                StudentNumber = student.StudentNumber,
                IdentityNumber = student.IdentityNumber,
                Nationality = student.Nationality,
                BirthDate = student.BirthDate,
                Address = student.Address,
                Department = student.Department,
                AcademicYear = student.AcademicYear,
                PreviousInternshipDays = student.PreviousInternshipDays,
                Email = student.Email,
                PhoneNumber = student.PhoneNumber,
                HealthAidStatus = student.HealthAidStatus,
                InternshipStartDate = document?.InternshipStartDate ?? DateTime.MinValue,
                InternshipEndDate = document?.InternshipEndDate ?? DateTime.MinValue,
            InternshipDays = document?.WeeklyWorkDays
                    .Split(',', StringSplitOptions.RemoveEmptyEntries).ToList() ?? []
            };
            StudentProfileService.LoadWorkplaceInformation(profile, document);
            return profile;
        }

        private static AdminStudentViewModel CreateStudentRow(
            Student student,
            Dictionary<int, Document> latestDocuments)
        {
            latestDocuments.TryGetValue(student.Id, out Document? document);
            string statusKey = GetDocumentStatusKey(document);
            string statusText = GetDocumentStatusText(document);

            return new AdminStudentViewModel
            {
                Id = student.Id,
                UserName = student.UserName,
                Email = student.Email,
                StudentNumber = student.StudentNumber,
                FullName = string.IsNullOrWhiteSpace($"{student.FirstName} {student.LastName}".Trim())
                    ? student.UserName
                    : $"{student.FirstName} {student.LastName}".Trim(),
                Nationality = student.Nationality,
                Department = student.Department,
                PhoneNumber = student.PhoneNumber,
                DocumentStatus = statusText,
                DocumentStatusKey = statusKey,
                DocumentId = document?.Id
            };
        }

        // Belge durumunu listede renk ve filtre için kullanılan anahtara çevirme
        private static string GetDocumentStatusKey(Document? document)
        {
            if (document == null)
                return "not-uploaded";

            string status = document.Status.Trim().ToLowerInvariant();
            if (status == "profileapproved" || status == "approved")
                return "approved";
            if (status == "profileneedscorrection" || status == "missing" || status == "incomplete")
                return "missing";
            if (status == "completed")
                return "completed";
            return "reviewing";
        }

        // Belge durumunu listede gösterilecek Türkçe metne çevirme
        private static string GetDocumentStatusText(Document? document)
        {
            if (document == null)
                return "Yüklenmedi";

            string status = document.Status.Trim().ToLowerInvariant();
            if (status == "uploaded" || status == "reviewing")
                return "İnceleniyor";
            if (status == "profilereviewing")
                return "Form incelemede";
            if (status == "profileapproved")
                return "Form onaylandı";
            if (status == "profileneedscorrection")
                return "Form düzeltmesi bekleniyor";
            if (status == "missing" || status == "incomplete")
                return "Hatalı / Eksik";
            if (status == "awaitingstudentapproval")
                return "Öğrenci onayı bekleniyor";
            if (status == "approved")
                return "Onaylandı";
            if (status == "completed")
                return "Tamamlandı";
            return document.Status;
        }

        // İncelenecek öğrenci formunu ve CSV karşılaştırmasını hazırlama
        private async Task<ProfileReview> LoadProfileReview(
                int studentId,
                CancellationToken cancellationToken)
        {
            Student? student = await database.Students.FindAsync(
                new object[] { studentId }, cancellationToken);
            if (student == null)
                return new ProfileReview();

            Document? formRecord = await LatestDocument(studentId, cancellationToken);
            TestStudent? reference = await database.TestStudents
                .AsNoTracking()
                .FirstOrDefaultAsync(item => item.StudentNumber == student.StudentNumber, cancellationToken);
            List<FieldComparisonResult>? comparisons = reference == null
                ? null
                : comparisonService.CompareStudentWithReference(student, reference);

            return new ProfileReview
            {
                Student = student,
                FormRecord = formRecord,
                Reference = reference,
                Comparisons = comparisons
            };
        }

        private static string GetProfileStatusText(Document? document, bool referenceFound, bool referenceMatches)
        {
            if (document?.Status == DocumentStatus.ProfileReviewing && !referenceFound)
                return "CSV'de bu öğrencinin kaydı bulunamadı. Önce Test Veri Seti'nden ekleyin veya öğrenciden düzeltme isteyin.";
            if (document?.Status == DocumentStatus.ProfileReviewing && !referenceMatches)
                return "Bilgi formu CSV kaydıyla uyuşmuyor. Uyuşmayan alanları kontrol edip öğrenciden düzeltme isteyin.";

            return document?.Status switch
            {
                DocumentStatus.ProfileReviewing => "Bilgi formu CSV referansıyla karşılaştırılıyor.",
                DocumentStatus.ProfileApproved => "Form onaylandı. Öğrenci Ek-16 yükleyebilir.",
                DocumentStatus.ProfileNeedsCorrection => "Form düzeltme için öğrenciye gönderildi.",
                _ => GetDocumentStatusText(document)
            };
        }
    }

    // Admin onayında incelenen öğrenciyi, formunu, CSV kaydını ve karşılaştırmayı tutma
    public class ProfileReview
    {
        public Student? Student { get; set; }
        public Document? FormRecord { get; set; }
        public TestStudent? Reference { get; set; }
        public List<FieldComparisonResult>? Comparisons { get; set; }
    }
}
