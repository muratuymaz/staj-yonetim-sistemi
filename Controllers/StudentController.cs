using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.ComponentModel.DataAnnotations;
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
            profile.FullName = student.FullName;
            profile.IdentityNumber = student.IdentityNumber;
            profile.Nationality = student.Nationality;
            profile.BirthDate = student.BirthDate;
            profile.Address = student.Address;
            profile.PhoneNumber = student.PhoneNumber;
            profile.Department = student.Department;
            profile.AcademicYear = student.AcademicYear;
            profile.PreviousInternshipDays = student.PreviousInternshipDays;
            profile.HealthAidStatus = student.HealthAidStatus;

            Document? savedForm = database.Documents
                .Where(document => document.StudentId == userId)
                .OrderByDescending(document => document.UploadedAt)
                .ThenByDescending(document => document.Id)
                .FirstOrDefault();

            profile.InternshipStartDate = savedForm?.InternshipStartDate ?? DateTime.MinValue;
            profile.InternshipEndDate = savedForm?.InternshipEndDate ?? DateTime.MinValue;
            profile.InternshipDays = (savedForm?.WeeklyWorkDays ?? "")
                .Split(',', StringSplitOptions.RemoveEmptyEntries)
                .ToList();

            return Json(new { profile, profileStatus = GetProfileStatus(savedForm) });
        }

        // Öğrenci bilgi formunu belgeden ayrı kaydetme
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SaveProfile(
            [FromForm] StudentProfileForm form,
            CancellationToken cancellationToken)
        {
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

            string[] allowedDays = ["monday", "tuesday", "wednesday", "thursday", "friday"];
            if (form.InternshipDays == null || form.InternshipDays.Count == 0 ||
                form.InternshipDays.Any(day => !allowedDays.Contains(day)))
                return BadRequest("En az bir geçerli staj günü seçin.");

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
            savedForm.Status = DocumentStatus.ProfileReviewing;

            await database.SaveChangesAsync(cancellationToken);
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

        // Öğrencinin onaylanmış formundan ayrı olarak Ek-16 dosyasını kaydetme
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Upload(
            IFormFile? file,
            CancellationToken cancellationToken)
        {
            int userId = Convert.ToInt32(HttpContext.Session.GetInt32("UserId"));
            Student? student = await database.Students.FindAsync(
                new object[] { userId }, cancellationToken);
            if (student == null)
                return NotFound("Öğrenci hesabı bulunamadı.");

            Document? document = await database.Documents
                .Where(item => item.StudentId == userId)
                .OrderByDescending(item => item.UploadedAt)
                .ThenByDescending(item => item.Id)
                .FirstOrDefaultAsync(cancellationToken);
            if (document == null ||
                document.Status is not (DocumentStatus.ProfileApproved or
                    DocumentStatus.AwaitingStudentApproval or DocumentStatus.Approved or
                    DocumentStatus.Incomplete or DocumentStatus.Reviewing))
                return Conflict("Bilgi formu admin tarafından onaylanmadan Ek-16 yüklenemez.");

            bool hasCompletedDocument = await database.Documents.AnyAsync(item =>
                item.StudentId == userId && item.Status == DocumentStatus.Completed,
                cancellationToken);
            if (hasCompletedDocument)
                return Conflict("Tamamlanan Ek-16 belgesi öğrenci tarafından değiştirilemez.");

            if (file == null || file.Length == 0)
                return BadRequest("Lütfen Ek-16 dosyası seçin.");

            if (file.Length > MaxFileSize)
                return BadRequest("Dosya boyutu en fazla 10 MB olabilir.");

            string? validationError = await fileValidator.ValidateAsync(file, cancellationToken);
            if (validationError != null)
                return BadRequest(validationError);

            StudentProfileForm form = CreateSavedForm(student, document);
            if (form.HealthAidStatus is < 1 or > 6 ||
                form.InternshipStartDate == DateTime.MinValue ||
                form.InternshipEndDate == DateTime.MinValue ||
                form.InternshipEndDate < form.InternshipStartDate ||
                form.InternshipDays.Count == 0)
                return Conflict("Kaydedilmiş bilgi formu eksik. Önce formu güncelleyin.");

            // Önceki yükleme varsa aynı belge kaydını güncelleme
            string? previousFilePath = document?.FilePath;

            // Kullanıcının dosya adını fiziksel yolda kullanmıyor, GUID ile çakışmayı önlüyoruz.
            string extension = Path.GetExtension(file.FileName).ToLowerInvariant();
            string storedFileName = $"{Guid.NewGuid():N}{extension}";
            string documentsDirectory = Path.Combine(
                environment.ContentRootPath, "Uploads", "Documents");
            string temporaryPath = Path.Combine(
                documentsDirectory, $".{Guid.NewGuid():N}.uploading");
            string finalPath = Path.Combine(documentsDirectory, storedFileName);

            // Veritabanında Windows/Mac'e özgü mutlak yol yerine taşınabilir yol tutma
            string relativePath = $"Uploads/Documents/{storedFileName}";

            try
            {
                Directory.CreateDirectory(documentsDirectory);

                // Önce geçici dosyaya tam yaz, yarım yükleme nihai dosya adıyla görünmesin.
                await using (FileStream output = new(
                    temporaryPath,
                    FileMode.CreateNew,
                    FileAccess.Write,
                    FileShare.None))
                {
                    await file.CopyToAsync(output, cancellationToken);
                }

                // Dosya tamamlandıktan sonra aynı klasörde nihai GUID adına taşı.
                System.IO.File.Move(temporaryPath, finalPath);

                if (document == null)
                {
                    document = new Document();
                    document.StudentId = student.Id;
                    database.Documents.Add(document);
                }

                document.OriginalFileName = Path.GetFileName(file.FileName);
                document.FilePath = relativePath;
                document.UploadedAt = DateTime.UtcNow;
                document.Status = DocumentStatus.Uploaded;
                document.InternshipStartDate = form.InternshipStartDate;
                document.InternshipEndDate = form.InternshipEndDate;
                document.WeeklyWorkDays = string.Join(",", form.InternshipDays);

                // Yeniden yüklemede eski belgeden okunan alanları kaldırma
                if (document.Id != 0)
                {
                    DocumentReadResult? previousReadResult = await database.DocumentReadResults
                        .FirstOrDefaultAsync(item => item.DocumentId == document.Id, cancellationToken);
                    if (previousReadResult != null)
                        database.DocumentReadResults.Remove(previousReadResult);
                }

                // Profil ve belgeyi tek veritabanı işlemiyle kaydetme
                await database.SaveChangesAsync(cancellationToken);
            }
            catch (OperationCanceledException)
            {
                TryDeleteUploadFile(temporaryPath);
                TryDeleteUploadFile(finalPath);
                throw;
            }
            catch (Exception exception)
            {
                if (document is not null &&
                    database.Entry(document).State != EntityState.Detached)
                {
                    database.Entry(document).State = EntityState.Detached;
                }

                // Disk yazımı veya DB kaydı başarısızsa yarım kalan dosyaları temizle.
                TryDeleteUploadFile(temporaryPath);
                TryDeleteUploadFile(finalPath);
                logger.LogError(exception, "Ek-16 yükleme veya belge kaydı başarısız oldu.");

                return StatusCode(500,
                    "Bilgiler ve dosya kaydedilemedi. Lütfen tekrar deneyin.");
            }

            // Yeni belge kaydedildikten sonra önceki dosyayı temizleme
            if (!string.IsNullOrWhiteSpace(previousFilePath))
            {
                try
                {
                    string previousFullPath = Path.GetFullPath(Path.Combine(
                        environment.ContentRootPath,
                        previousFilePath.Replace('/', Path.DirectorySeparatorChar)));
                    if (string.Equals(Path.GetDirectoryName(previousFullPath),
                        Path.GetFullPath(documentsDirectory), StringComparison.OrdinalIgnoreCase) &&
                        !string.Equals(previousFullPath, finalPath, StringComparison.OrdinalIgnoreCase))
                        TryDeleteUploadFile(previousFullPath);
                }
                catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
                {
                    logger.LogWarning(exception, "Önceki Ek-16 dosyasının yolu okunamadı.");
                }
            }

            // Belge okuma ve karşılaştırma öncesinde inceleme durumuna geçirme
            document.Status = DocumentStatus.Reviewing;
            await database.SaveChangesAsync(cancellationToken);

            // Desteklenen belge türlerinden metni okuyup EK-16 alanlarını çıkarma ve form bilgileriyle karşılaştırma
            string extractedText = "";
            string? extractionWarning = null;
            DocumentReadResult? extractedFields = null;
            List<FieldComparisonResult>? fieldComparisons = null;
            if (extension is ".docx" or ".pdf")
            {
                try
                {
                    extractedText = documentReaderService.ReadText(finalPath);
                    extractedFields = ek16FieldExtractor.Extract(extractedText, document.Id);
                    database.DocumentReadResults.Add(extractedFields);
                    await database.SaveChangesAsync(cancellationToken);
                    fieldComparisons = documentFieldComparisonService.Compare(extractedFields, form);

                    // Tüm okunabilen alanlar eşleşmeden belgeyi onaylamama
                    document.Status = fieldComparisons.All(item =>
                        item.Status == FieldComparisonStatus.Match)
                        ? DocumentStatus.AwaitingStudentApproval
                        : DocumentStatus.Incomplete;
                    await database.SaveChangesAsync(cancellationToken);

                    if (string.IsNullOrWhiteSpace(extractedText))
                        extractionWarning = "Belge kaydedildi ancak okunabilir metin bulunamadı.";
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception exception)
                {
                    // Okuma hatası, başarıyla kaydedilmiş yüklemeyi başarısız göstermesin.
                    logger.LogWarning(
                        exception,
                        "Yüklenen belgeden alanlar çıkarılamadı. Belge kimliği: {DocumentId}",
                        document.Id);
                    extractionWarning = "Belge kaydedildi ancak metin alanları çıkarılamadı.";
                }
            }

            // Kayıt, belge durumu, çıkarılan alanlar ve varsa okuma uyarısını istemciye döndürme
            return Ok(new
            {
                message = "Ek-16 belgesi kaydedildi.",
                extractedFields,
                fieldComparisons,
                documentStatus = document.Status,
                extractionWarning
            });
        }

        private static StudentProfileForm CreateSavedForm(Student student, Document? document)
        {
            return new StudentProfileForm
            {
                Email = student.Email,
                StudentNumber = student.StudentNumber,
                FullName = student.FullName,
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
                _ when string.IsNullOrWhiteSpace(document.FilePath) => StudentProfileStatus.Draft,
                _ => StudentProfileStatus.Approved
            };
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
