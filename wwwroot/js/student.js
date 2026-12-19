// Öğrenci formu ve belge kontrol alanlarını kullanıma hazırlama
const profileForm = document.getElementById("studentProfileForm");
const profileFormMessage = document.getElementById("profileFormMessage");
const documentUploadForm = document.getElementById("studentDocumentUploadForm");
const documentUploadMessage = document.getElementById("documentUploadMessage");
const documentReport = document.getElementById("documentReport");
const documentReportRows = document.getElementById("documentReportRows");
const confirmDocumentUpload = document.getElementById("confirmDocumentUpload");
const cancelDocumentUpload = document.getElementById("cancelDocumentUpload");
const engineerCount = document.getElementById("engineerCount");
const engineerDepartments = document.getElementById("engineerDepartments");
const workplaceWeekend = profileForm?.querySelector("[name='Workplace.Weekend']");

function updateWeekendDays() {
    const allowed = workplaceWeekend?.value === "E";
    profileForm?.querySelectorAll("[data-weekend-day]").forEach(input => {
        if (!allowed) input.checked = false;
        input.disabled = !allowed;
    });
}
workplaceWeekend?.addEventListener("change", updateWeekendDays);
updateWeekendDays();

// Mühendis sayısı beşten azsa her mühendis için bölüm alanı gösterme
engineerCount.addEventListener("input", () => {
    const count = Number(engineerCount.value);
    const fields = engineerDepartments.querySelectorAll("input");
    engineerDepartments.hidden = !Number.isInteger(count) || count < 1 || count > 4;

    for (let i = 0; i < 4; i++) {
        let input = fields[i];
        if (!input) {
            const label = document.createElement("label");
            input = document.createElement("input");
            input.type = "text";
            input.name = "EngineerDepartments";
            input.id = `engineerDepartment${i + 1}`;
            label.htmlFor = input.id;
            label.textContent = `${i + 1}. mühendisin mezun olduğu bölüm`;
            const group = document.createElement("div");
            group.className = "form-group";
            group.append(label, input);
            engineerDepartments.append(group);
        }
        input.parentElement.hidden = engineerDepartments.hidden || i >= count;
        input.disabled = input.parentElement.hidden;
        input.required = !input.disabled;
    }
});

// Uyarıyı sayfanın ortasında açılan pencerede gösterme
function showPopup(message) {
    document.getElementById("messageDialogText").textContent = message;
    document.getElementById("messageDialog").showModal();
}

// Google Form bağlantısını sunucudaki kuralla aynı şekilde kontrol etme, boş bırakılabilir
function isValidGoogleFormUrl(value) {
    if (value === "") return true;
    try {
        const url = new URL(value);
        const isGoogleForm = url.hostname === "docs.google.com" && url.pathname.startsWith("/forms/");
        const isShortLink = url.hostname === "forms.gle" && url.pathname.length > 1;
        return url.protocol === "https:" && (isGoogleForm || isShortLink);
    } catch {
        return false;
    }
}

const comparisonLabels = {
    FullName: "Ad soyad", IdentityNumber: "Kimlik no", Nationality: "Uyruk",
    BirthDate: "Doğum tarihi", StudentNumber: "Öğrenci no", Department: "Bölüm",
    Address: "Adres", AcademicYear: "Teslim yılı / yarıyılı",
    PreviousInternshipDays: "Önceki staj günleri", Email: "E-posta",
    PhoneNumber: "Telefon", HealthAidStatus: "Sağlık yardımı statüsü", InternshipStartDate: "Staj başlangıcı",
    InternshipEndDate: "Staj bitişi", InternshipDayCount: "Toplam staj günü"
};

Object.assign(comparisonLabels, {
    WorkplaceName: "Staj yapılan işyeri", EmployerOrAuthorizedPerson: "İşveren / yetkili",
    EmployerPhoneNumber: "İşyeri telefonu", EmployerFaxNumber: "İşyeri faksı",
    EmployerEmail: "İşyeri e-postası", EmployerWebsite: "İşyeri web adresi",
    EmployeeCount: "Çalışan sayısı", WeekendWork: "Hafta sonu çalışması",
    ReceivesPay: "Ücret alıyor mu?"
});

const comparisonStatuses = {
    match: "Eşleşiyor", mismatch: "Uyuşmuyor",
    unreadable: "Belgeden okunamadı", formValueMissing: "Formda boş",
    documentEmpty: "Belgede boş bırakılmış",
    calculationUnavailable: "Tatil takvimi veya form bilgileri yetersiz"
};

// Onay, imza ve kaşe kurallarının sonucunu liste olarak gösterme
function renderDocumentRules(rules) {
    const list = document.getElementById("documentRuleList");
    if (!list) return;
    list.replaceChildren();
    const statusTexts = { valid: "Uygun", error: "Hatalı", warning: "Uyarı", unreadable: "Kontrol edilemedi" };
    for (const rule of rules ?? []) {
        const item = document.createElement("li");
        item.textContent = `${statusTexts[rule.status] ?? rule.status}: ${rule.message}`;
        list.append(item);
    }
}

// Son yüklenen Ek-16 belgesinin kontrol sonucunu gösterme
async function loadDocumentReport() {
    const response = await fetch("/Student/Report", {
        headers: { "Accept": "application/json" }
    });
    if (!response.ok) return;

    const report = await response.json();
    documentReport.hidden = !report.hasDocument;
    if (!report.hasDocument) return;

    documentReportRows.replaceChildren();
    renderDocumentRules(report.documentRules);

    if (!report.fieldComparisons) {
        const row = documentReportRows.insertRow();
        const cell = row.insertCell();
        cell.colSpan = 4;
        cell.textContent = "Belgeden alanlar okunamadı.";
        return;
    }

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

// Mesajı verilen renk sınıfıyla gösterme, sınıf yoksa hata rengi kalır
function setStatusMessage(element, text, className) {
    element.textContent = text;
    element.classList.remove("success-message", "info-message");
    if (className) element.classList.add(className);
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

        // Önerilen teslim tarihini kayıtlı staj bilgisi varsa gösterme
        document.getElementById("documentDeadlineDate").textContent = savedProfile.documentDeadline ?? "";
        document.getElementById("documentDeadline").hidden = !savedProfile.documentDeadline;

        const fields = {
            Email: profile.email,
            StudentNumber: profile.studentNumber,
            FirstName: profile.firstName,
            LastName: profile.lastName,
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

        // Kaydedilen işyeri ve yetkili bilgilerini forma aktarma
        for (const [name, value] of Object.entries(profile.workplace ?? {})) {
            setProfileValue(`Workplace.${name[0].toUpperCase()}${name.slice(1)}`, value);
        }

        // Kaydedilen mühendis bölümlerini yeniden gösterme
        engineerCount.value = profile.engineerCount ?? "";
        engineerCount.dispatchEvent(new Event("input"));
        engineerDepartments.querySelectorAll("input").forEach((input, index) => {
            input.value = profile.engineerDepartments?.[index] ?? "";
        });

        // Son kayıtta seçilen haftalık staj günlerini yeniden işaretleme
        const savedDays = profile.internshipDays ?? [];
        profileForm.querySelectorAll("input[name='InternshipDays']").forEach(input => {
            input.checked = savedDays.includes(input.value);
        });
        updateWeekendDays();

        const canUploadDocument = savedProfile.profileStatus === "Approved";
        const isCompleted = savedProfile.profileStatus === "Completed";
        documentUploadForm.dataset.approved = canUploadDocument ? "true" : "false";
        documentUploadForm.querySelector("input[name='file']").disabled = !canUploadDocument;
        documentUploadForm.querySelector("button[type='submit']").disabled = !canUploadDocument;

        // Tamamlanan başvuruda öğrenci formunu düzenlemeye kapatma
        profileForm.querySelectorAll("input:not([type='hidden']), select, textarea, button")
            .forEach(input => input.disabled = isCompleted);
        engineerDepartments.querySelectorAll("input").forEach(input => {
            input.disabled = isCompleted || input.parentElement.hidden;
        });

        // Durum mesajlarını hata olmadıkları için yeşil veya gri gösterme
        if (canUploadDocument)
            setStatusMessage(documentUploadMessage, "Formunuz onaylandı. Ek-16 belgenizi yükleyebilirsiniz.", "success-message");
        else if (isCompleted)
            setStatusMessage(documentUploadMessage, "Başvurunuz tamamlandı. Öğrenci tarafından değişiklik yapılamaz.", "success-message");
        else
            setStatusMessage(documentUploadMessage, "Bilgi formu admin tarafından onaylandıktan sonra belge yükleyebilirsiniz.", "info-message");

        if (isCompleted) {
            setStatusMessage(profileFormMessage, "Başvurunuz tamamlandı. Bilgileriniz artık değiştirilemez.", "success-message");
        } else if (savedProfile.profileStatus === "Reviewing") {
            setStatusMessage(profileFormMessage, "Bilgi formunuz admin incelemesinde.", "info-message");
        } else if (savedProfile.profileStatus === "Approved") {
            setStatusMessage(profileFormMessage, "Bilgi formunuz admin tarafından onaylandı.", "success-message");
        } else if (savedProfile.profileStatus === "NeedsCorrection") {
            setStatusMessage(profileFormMessage, "Bilgi formunuzda düzeltme bekleniyor.", null);
        }
    } catch {
        // Profil bilgisi yoksa form boş açılır
    }
}

// Öğrenci bilgi formunu belge yüklemesinden ayrı kaydetme
if (profileForm && profileFormMessage) {
    loadSavedProfile();
    loadDocumentReport().catch(() => {});

    profileForm.addEventListener("submit", async function (event) {
        event.preventDefault();
        profileFormMessage.textContent = "";
        profileFormMessage.classList.remove("success-message", "info-message");

        // Geçersiz Google Form bağlantısında formu göndermeden pop-up uyarı gösterme
        const googleFormUrl = profileForm.querySelector("[name='GoogleFormUrl']").value.trim();
        if (!isValidGoogleFormUrl(googleFormUrl)) {
            showPopup("Geçerli bir Google Form bağlantısı girin. Bağlantı https://docs.google.com/forms/... veya https://forms.gle/... biçiminde olmalıdır.");
            return;
        }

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

        updateWeekendDays();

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
                // Doğrulama hataları düz metin olarak döner
            }

            // Sunucu bazı mesajları {"message": ...} yerine düz metin olarak döndürür
            const message = typeof result === "string" ? result : result?.message;

            if (!response.ok) {
                profileFormMessage.textContent = message || responseBody || "Öğrenci bilgileri kaydedilemedi.";
                if ((message || "").includes("Google Form")) showPopup(message);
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

    function showUploadComparison(comparisons) {
        if (!comparisons) return;

        documentReport.hidden = false;
        documentReport.open = true;
        documentReportRows.replaceChildren();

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

    let uploadToken = "";

    async function postDocumentAction(url) {
        const data = new FormData(documentUploadForm);
        data.delete("file");
        data.set("uploadToken", uploadToken);
        const response = await fetch(url, {
            method: "POST",
            body: data,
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
        documentUploadMessage.classList.remove("success-message", "info-message");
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
                // Hata yanıtı düz metin olarak gösterilir
            }

            if (!response.ok) {
                documentUploadMessage.textContent = result?.message || responseText || "Belge yüklenemedi.";
                confirmDocumentUpload.hidden = true;
                cancelDocumentUpload.hidden = true;
                return;
            }

            documentUploadMessage.textContent = result?.message || responseText || "Ek-16 belgesi yüklendi.";
            documentUploadMessage.classList.toggle("success-message", result?.awaitingStudentApproval === true);
            uploadToken = result?.uploadToken || "";
            fileInput.value = "";
            showUploadComparison(result?.fieldComparisons);
            renderDocumentRules(result?.documentRules);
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
        documentUploadMessage.classList.remove("success-message", "info-message");
        documentUploadMessage.textContent = "Belge kaydediliyor...";
        try {
            const { response, responseText, result } = await postDocumentAction("/Student/ConfirmDocumentUpload");
            documentUploadMessage.textContent = result?.message || responseText || "Belge gönderilemedi.";
            documentUploadMessage.classList.toggle("success-message", response.ok);
            if (response.ok) {
                confirmDocumentUpload.hidden = true;
                cancelDocumentUpload.hidden = true;
                // Belge gönderildikten sonra rapor yüklenemezse gönderim hatası gösterilmez
                await loadDocumentReport().catch(() => {});
            } else if (result?.pendingUploadRemoved) {
                confirmDocumentUpload.hidden = true;
                cancelDocumentUpload.hidden = true;
                documentReport.hidden = true;
                await loadDocumentReport().catch(() => {});
            } else if (result?.fieldComparisons) {
                showUploadComparison(result.fieldComparisons);
                renderDocumentRules(result.documentRules);
            }
        } catch {
            documentUploadMessage.textContent = "Belge gönderilirken bağlantı hatası oluştu.";
            documentUploadMessage.classList.remove("success-message", "info-message");
        } finally {
            confirmDocumentUpload.disabled = false;
        }
    });

    cancelDocumentUpload.addEventListener("click", async function () {
        cancelDocumentUpload.disabled = true;
        documentUploadMessage.classList.remove("success-message", "info-message");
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
