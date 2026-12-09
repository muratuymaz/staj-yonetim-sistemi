// Öğrenci formu ve belge kontrol alanlarını kullanıma hazırlama
const profileForm = document.getElementById("studentProfileForm");
const profileFormMessage = document.getElementById("profileFormMessage");
const documentUploadForm = document.getElementById("studentDocumentUploadForm");
const documentUploadMessage = document.getElementById("documentUploadMessage");
const documentReport = document.getElementById("documentReport");
const documentReportStatus = document.getElementById("documentReportStatus");
const documentReportSummary = document.getElementById("documentReportSummary");
const documentReportRows = document.getElementById("documentReportRows");
const confirmDocumentUpload = document.getElementById("confirmDocumentUpload");
const cancelDocumentUpload = document.getElementById("cancelDocumentUpload");

const documentStatuses = {
    Uploaded: "Yüklendi",
    Reviewing: "İnceleniyor",
    Incomplete: "Hatalı / Eksik",
    AwaitingStudentApproval: "Öğrenci onayı bekleniyor",
    Approved: "Onaylandı",
    Completed: "Tamamlandı"
};

const comparisonLabels = {
    FullName: "Ad soyad", IdentityNumber: "Kimlik no", Nationality: "Uyruk",
    BirthDate: "Doğum tarihi", StudentNumber: "Öğrenci no", Department: "Bölüm",
    Address: "Adres", AcademicYear: "Teslim yılı / yarıyılı",
    PreviousInternshipDays: "Önceki staj günleri", Email: "E-posta",
    PhoneNumber: "Telefon", HealthAidStatus: "Sağlık yardımı statüsü", InternshipStartDate: "Staj başlangıcı",
    InternshipEndDate: "Staj bitişi", InternshipDayCount: "Toplam staj günü"
};

const comparisonStatuses = {
    match: "Eşleşiyor", mismatch: "Uyuşmuyor",
    unreadable: "Belgeden okunamadı", formValueMissing: "Formda boş",
    calculationUnavailable: "Tatil takvimi veya form bilgileri yetersiz"
};

// Son yüklenen Ek-16 belgesinin kontrol sonucunu gösterme
async function loadDocumentReport() {
    const response = await fetch("/Student/Report", {
        headers: { "Accept": "application/json" }
    });
    if (!response.ok) return;

    const report = await response.json();
    documentReport.hidden = !report.hasDocument;
    if (!report.hasDocument) return;

    documentReportStatus.textContent = `${report.originalFileName} — ${documentStatuses[report.status] ?? report.status}`;
    documentReportRows.replaceChildren();

    if (!report.fieldComparisons) {
        documentReportSummary.textContent = "Bu dosya türünden alanlar otomatik okunamadı. Belge inceleme bekliyor.";
        return;
    }

    const mismatches = report.fieldComparisons.filter(item => item.status !== "match").length;
    documentReportSummary.textContent = mismatches === 0
        ? report.status === "Completed"
            ? "Alanlar eşleşiyor ve belge tamamlandı. Öğrenci tarafından değiştirilemez."
            : "Kontrol edilen form ve belge bilgileri eşleşiyor. Admin incelemesi bekleniyor."
        : `${mismatches} alanda uyuşmazlık veya okunamayan bilgi var. Düzeltilmiş Ek-16 ile yeniden yükleyin.`;

    for (const item of report.fieldComparisons) {
        const row = document.createElement("tr");
        for (const value of [
            comparisonLabels[item.fieldName] ?? item.fieldName,
            item.documentValue || "—", item.formValue || "—",
            comparisonStatuses[item.status] ?? item.status
        ]) {
            const cell = document.createElement("td");
            cell.textContent = value;
            row.append(cell);
        }
        documentReportRows.append(row);
    }
}

// Kaydedilmiş bir değeri form alanına aktarma
function setProfileValue(name, value) {
    const input = profileForm.querySelector(`[name='${name}']`);
    if (input && value != null) input.value = value;
}

// Öğrencinin kayıtlı bilgilerini forma yükleme
async function loadSavedProfile() {
    try {
        const response = await fetch("/Student/Profile", {
            headers: {
                "Accept": "application/json"
            }
        });

        if (!response.ok) {
            return;
        }

        const savedProfile = await response.json();
        const profile = savedProfile.profile;

        // Son teslim tarihini kayıtlı staj bilgisi varsa gösterme
        document.getElementById("documentDeadlineDate").textContent = savedProfile.documentDeadline ?? "";
        document.getElementById("documentDeadline").hidden = !savedProfile.documentDeadline;

        const fields = {
            Email: profile.email,
            StudentNumber: profile.studentNumber,
            FullName: profile.fullName,
            IdentityNumber: profile.identityNumber,
            Nationality: profile.nationality,
            BirthDate: profile.birthDate?.substring(0, 10),
            Address: profile.address,
            PhoneNumber: profile.phoneNumber,
            Department: profile.department,
            AcademicYear: profile.academicYear,
            PreviousInternshipDays: profile.previousInternshipDays,
            HealthAidStatus: profile.healthAidStatus,
            GoogleFormUrl: profile.googleFormUrl,
            InternshipStartDate: profile.internshipStartDate?.substring(0, 10),
            InternshipEndDate: profile.internshipEndDate?.substring(0, 10)
        };
        Object.entries(fields).forEach(([name, value]) => setProfileValue(name, value));

        // Son kayıtta seçilen haftalık staj günlerini yeniden işaretleme
        const savedDays = profile.internshipDays ?? [];
        profileForm.querySelectorAll("input[name='InternshipDays']").forEach(input => {
            input.checked = savedDays.includes(input.value);
        });

        const canUploadDocument = savedProfile.profileStatus === "Approved";
        const isCompleted = savedProfile.profileStatus === "Completed";
        documentUploadForm.dataset.approved = canUploadDocument ? "true" : "false";
        documentUploadForm.querySelector("input[name='file']").disabled = !canUploadDocument;
        documentUploadForm.querySelector("button[type='submit']").disabled = !canUploadDocument;

        // Tamamlanan başvuruda öğrenci formunu düzenlemeye kapatma
        profileForm.querySelectorAll("input:not([type='hidden']), select, textarea, button")
            .forEach(input => input.disabled = isCompleted);

        documentUploadMessage.textContent = canUploadDocument
            ? "Formunuz onaylandı. Ek-16 belgenizi yükleyebilirsiniz."
            : isCompleted
                ? "Başvurunuz tamamlandı. Öğrenci tarafından değişiklik yapılamaz."
                : "Bilgi formu admin tarafından onaylandıktan sonra belge yükleyebilirsiniz.";

        if (isCompleted) {
            profileFormMessage.textContent = "Başvurunuz tamamlandı. Bilgileriniz artık değiştirilemez.";
        } else if (savedProfile.profileStatus === "Reviewing") {
            profileFormMessage.textContent = "Bilgi formunuz admin incelemesinde.";
        } else if (savedProfile.profileStatus === "Approved") {
            profileFormMessage.textContent = "Bilgi formunuz admin tarafından onaylandı.";
        } else if (savedProfile.profileStatus === "NeedsCorrection") {
            profileFormMessage.textContent = "Bilgi formunuzda düzeltme bekleniyor.";
        }
    } catch {
        // Profil bilgisi henüz oluşturulmadıysa form boş olarak açılır.
    }
}

// Öğrenci bilgi formunu belge yüklemesinden ayrı kaydetme
if (profileForm && profileFormMessage) {
    loadSavedProfile();
    loadDocumentReport().catch(() => {});

    profileForm.addEventListener("submit", async function (event) {
        event.preventDefault();
        profileFormMessage.textContent = "";
        profileFormMessage.classList.remove("success-message");

        if (!profileForm.checkValidity()) {
            profileForm.reportValidity();
            profileFormMessage.textContent = "Lütfen zorunlu alanları kontrol edin.";
            return;
        }

        // Eski genel sağlık durumları yerine Ek-16'daki maddeyi seçtirme
        const healthAidStatus = profileForm.querySelector("[name='HealthAidStatus']");

        if (Number(healthAidStatus.value) < 1 || Number(healthAidStatus.value) > 6) {
            profileFormMessage.textContent = "Ek-16'daki altı sağlık yardımı maddesinden birini seçin.";
            healthAidStatus.focus();
            return;
        }

        const selectedDays = profileForm.querySelectorAll("input[name='InternshipDays']:checked");

        if (selectedDays.length === 0) {
            profileFormMessage.textContent = "En az bir staj günü seçmelisiniz.";
            return;
        }

        const button = profileForm.querySelector("button[type='submit']");
        button.disabled = true;

        try {
            const response = await fetch(profileForm.action, {
                method: "POST",
                body: new FormData(profileForm),
                headers: {
                    "Accept": "application/json"
                }
            });

            // Sunucu yanıtını metin olarak alıp JSON ise ayrıştırma
            const responseBody = await response.text();
            let result = null;

            try {
                result = responseBody ? JSON.parse(responseBody) : null;
            } catch {
                // Doğrulama hataları mevcut akışta düz metin olarak döner.
            }

            if (!response.ok) {
                profileFormMessage.textContent = result?.message || responseBody || "Öğrenci bilgileri kaydedilemedi.";
                return;
            }

            profileFormMessage.textContent = result?.extractionWarning
                ? `${result.message} ${result.extractionWarning}`
                : result?.message || responseBody || "Öğrenci bilgileri kaydedildi.";
            profileFormMessage.classList.add("success-message");
            await loadSavedProfile();
            await loadDocumentReport().catch(() => {});
        } catch {
            profileFormMessage.textContent = "Kayıt sırasında beklenmeyen bir hata oluştu.";
        } finally {
            button.disabled = false;
        }
    });

    function showUploadComparison(comparisons, isPending) {
        if (!comparisons) return;

        documentReport.hidden = false;
        documentReport.open = true;
        documentReportStatus.textContent = isPending ? "Belge öğrenci onayı bekliyor" : "Belgede uyuşmayan alanlar var";
        documentReportRows.replaceChildren();
        const mismatches = comparisons.filter(item => item.status !== "match").length;
        documentReportSummary.textContent = mismatches === 0
            ? "Kontrol edilen alanlar form bilgileriyle eşleşiyor."
            : `${mismatches} alanda uyuşmazlık veya okunamayan bilgi var.`;

        for (const item of comparisons) {
            const row = document.createElement("tr");
            for (const value of [
                comparisonLabels[item.fieldName] ?? item.fieldName,
                item.documentValue || "—", item.formValue || "—",
                comparisonStatuses[item.status] ?? item.status
            ]) {
                const cell = document.createElement("td");
                cell.textContent = value;
                row.append(cell);
            }
            documentReportRows.append(row);
        }
    }

    async function postDocumentAction(url) {
        const response = await fetch(url, {
            method: "POST",
            body: new FormData(documentUploadForm),
            headers: { "Accept": "application/json" }
        });
        const responseText = await response.text();
        let result = null;
        try { result = responseText ? JSON.parse(responseText) : null; } catch { }
        return { response, responseText, result };
    }

    documentUploadForm.addEventListener("submit", async function (event) {
        event.preventDefault();
        const button = documentUploadForm.querySelector("button[type='submit']");
        const fileInput = documentUploadForm.querySelector("input[name='file']");
        const file = fileInput.files[0];

        if (!file) {
            documentUploadMessage.textContent = "Lütfen Ek-16 dosyası seçin.";
            return;
        }

        button.disabled = true;
        documentUploadMessage.textContent = "Belge yükleniyor...";

        try {
            const response = await fetch(documentUploadForm.action, {
                method: "POST",
                body: new FormData(documentUploadForm),
                headers: { "Accept": "application/json" }
            });
            const responseText = await response.text();
            let result = null;

            try {
                result = responseText ? JSON.parse(responseText) : null;
            } catch {
                // Hata yanıtı düz metin olarak gösterilir.
            }

            if (!response.ok) {
                documentUploadMessage.textContent = result?.message || responseText || "Belge yüklenemedi.";
                confirmDocumentUpload.hidden = true;
                cancelDocumentUpload.hidden = true;
                return;
            }

            documentUploadMessage.textContent = result?.message || responseText || "Ek-16 belgesi yüklendi.";
            fileInput.value = "";
            showUploadComparison(result?.fieldComparisons, result?.awaitingStudentApproval === true);
            confirmDocumentUpload.hidden = result?.awaitingStudentApproval !== true;
            cancelDocumentUpload.hidden = result?.awaitingStudentApproval !== true;
        } catch {
            documentUploadMessage.textContent = "Belge yüklenirken bağlantı hatası oluştu.";
        } finally {
            button.disabled = documentUploadForm.dataset.approved !== "true";
        }
    });

    confirmDocumentUpload.addEventListener("click", async function () {
        confirmDocumentUpload.disabled = true;
        documentUploadMessage.textContent = "Belge kaydediliyor...";
        try {
            const { response, responseText, result } = await postDocumentAction("/Student/ConfirmDocumentUpload");
            documentUploadMessage.textContent = result?.message || responseText || "Belge gönderilemedi.";
            if (response.ok) {
                confirmDocumentUpload.hidden = true;
                cancelDocumentUpload.hidden = true;
                await loadDocumentReport();
            } else if (result?.pendingUploadRemoved) {
                confirmDocumentUpload.hidden = true;
                cancelDocumentUpload.hidden = true;
                documentReport.hidden = true;
                await loadDocumentReport().catch(() => {});
            } else if (result?.fieldComparisons) {
                showUploadComparison(result.fieldComparisons, false);
            }
        } catch {
            documentUploadMessage.textContent = "Belge gönderilirken bağlantı hatası oluştu.";
        } finally {
            confirmDocumentUpload.disabled = false;
        }
    });

    cancelDocumentUpload.addEventListener("click", async function () {
        cancelDocumentUpload.disabled = true;
        try {
            const { response, responseText, result } = await postDocumentAction("/Student/CancelDocumentUpload");
            documentUploadMessage.textContent = result?.message || responseText || "Bekleyen belge iptal edilemedi.";
            confirmDocumentUpload.hidden = true;
            cancelDocumentUpload.hidden = true;
            if (response.ok) await loadDocumentReport();
        } catch {
            documentUploadMessage.textContent = "Belge iptal edilirken bağlantı hatası oluştu.";
        } finally {
            cancelDocumentUpload.disabled = false;
        }
    });
}
