// CSV yükleme ve önizleme alanlarını kullanıma hazırlama
const datasetFile = document.getElementById("datasetFile");
const datasetFileName = document.getElementById("datasetFileName");
const datasetMessage = document.getElementById("datasetMessage");
const datasetPreviewButton = document.getElementById("datasetPreviewButton");
const datasetImportButton = document.getElementById("datasetImportButton");
const datasetPreview = document.getElementById("datasetPreview");
const datasetPreviewTable = document.getElementById("datasetPreviewTable");
const datasetRowCount = document.getElementById("datasetRowCount");
const referenceNumberSearch = document.getElementById("referenceNumberSearch");
const referenceSearchEmpty = document.getElementById("referenceSearchEmpty");
const referenceCount = document.getElementById("referenceCount");

let csvRows = [];
let datasetReader = null;
let csvValidationError = "";

function setDatasetButtonsDisabled(disabled) {
    datasetPreviewButton.disabled = disabled;
    datasetImportButton.disabled = disabled || csvValidationError !== "";
}

function rejectDatasetFile(message) {
    datasetFileName.textContent = message;
    datasetMessage.textContent = "";
    datasetMessage.classList.remove("success-message");
    setDatasetButtonsDisabled(true);
    datasetFile.value = "";
}

function clearCsvPreview() {
    datasetPreview.hidden = true;
    datasetPreviewTable.replaceChildren();
    datasetRowCount.textContent = "";
    datasetPreviewButton.textContent = "Önizlemeyi Göster";
}

function resetDatasetSelection() {
    datasetReader?.abort();
    datasetReader = null;
    csvRows = [];
    csvValidationError = "";
    datasetFile.value = "";
    datasetFileName.textContent = "Henüz dosya seçilmedi.";
    datasetMessage.textContent = "";
    datasetMessage.classList.remove("success-message");
    datasetPreviewButton.disabled = true;
    datasetImportButton.disabled = true;
    clearCsvPreview();
}

// CSV satırlarını ayraç ve tırnak kurallarına göre okuma
function parseCsv(text) {
    const firstLine = text.split(/\r?\n/, 1)[0];
    const delimiter = (firstLine.match(/;/g) ?? []).length > (firstLine.match(/,/g) ?? []).length ? ";" : ",";
    const rows = [];
    let values = [];
    let value = "";
    let insideQuotes = false;

    for (let index = 0; index < text.length; index++) {
        const character = text[index];

        if (character === '"' && insideQuotes && text[index + 1] === '"') {
            value += '"';
            index++;
        } else if (character === '"') {
            insideQuotes = !insideQuotes;
        } else if (character === delimiter && !insideQuotes) {
            values.push(value.trim());
            value = "";
        } else if ((character === "\r" || character === "\n") && !insideQuotes) {
            if (character === "\r" && text[index + 1] === "\n") index++;
            values.push(value.trim());
            if (values.some(cell => cell !== "")) rows.push(values);
            values = [];
            value = "";
        } else {
            value += character;
        }
    }

    values.push(value.trim());
    if (values.some(cell => cell !== "")) rows.push(values);
    return rows;
}

function normalizeCsvHeader(value) {
    return value.replace(/^\uFEFF/, "").toLocaleLowerCase("tr-TR")
        .replace(/ı/g, "i").normalize("NFD").replace(/[\u0300-\u036f]/g, "")
        .replace(/[^a-z0-9]+/g, " ").trim();
}

// Sağlık yardım değerlerinin 1-6 aralığında olmasını kontrol etme
function validateCsvHealth(rows) {
    if (rows.length < 2) return "CSV dosyasında kayıt bulunamadı.";

    const headerAliases = ["saglik yardimi statusu", "saglik yardimi", "sigorta durumu", "health aid status"];
    const healthIndex = rows[0].findIndex(header => headerAliases.includes(normalizeCsvHeader(header)));
    if (healthIndex < 0) return "CSV başlığında sağlık yardımı statüsü sütunu bulunamadı.";

    for (let index = 1; index < rows.length; index++) {
        const healthValue = rows[index][healthIndex]?.trim() ?? "";
        if (!/^[1-6]$/.test(healthValue)) {
            return `${index + 1}. satır: sağlık yardımı statüsü '${healthValue.slice(0, 40) || "boş"}' geçersiz; 1-6 arasında olmalıdır.`;
        }
    }

    return "";
}

// Önizlemede CSV içeriğinin HTML olarak çalışmasını engelleme
function escapeHtml(value) {
    return value.replace(/[&<>'"]/g, character => ({
        "&": "&amp;",
        "<": "&lt;",
        ">": "&gt;",
        "'": "&#39;",
        "\"": "&quot;"
    }[character]));
}

// CSV içinden ilk on kaydı önizleme tablosunda gösterme
function renderCsvPreview() {
    if (csvRows.length < 2) {
        datasetMessage.textContent = "CSV dosyasında gösterilecek kayıt bulunamadı.";
        datasetPreview.hidden = true;
        return;
    }

    const headers = csvRows[0];
    const rows = csvRows.slice(1, 11);
    const headerHtml = headers.map(header => `<th>${escapeHtml(header)}</th>`).join("");
    const rowHtml = rows.map(row => {
        const cells = headers.map((_, index) => `<td>${escapeHtml(row[index] ?? "")}</td>`).join("");
        return `<tr>${cells}</tr>`;
    }).join("");

    datasetPreviewTable.innerHTML = `<thead><tr>${headerHtml}</tr></thead><tbody>${rowHtml}</tbody>`;
    datasetRowCount.textContent = `${csvRows.length - 1} kayıt bulundu, ilk ${rows.length} kayıt gösteriliyor.`;
    datasetPreview.hidden = false;
    datasetPreviewButton.textContent = "Önizlemeyi Kaldır";
    if (!csvValidationError) {
        datasetMessage.textContent = "Önizleme hazırlandı. Test referanslarını kaydetmek için Referans Veriyi Kaydet butonuna basın.";
        datasetMessage.classList.add("success-message");
    }
}

datasetFile?.addEventListener("change", function () {
    datasetReader?.abort();
    datasetReader = null;
    csvRows = [];
    csvValidationError = "";
    clearCsvPreview();
    const file = datasetFile.files[0];

    if (!file || !file.name.toLowerCase().endsWith(".csv")) {
        rejectDatasetFile("Geçerli bir CSV dosyası seçilmedi.");
        return;
    }

    if (file.size > 10 * 1024 * 1024) {
        rejectDatasetFile("CSV dosyası 10 MB'dan büyük olamaz.");
        return;
    }

    datasetFileName.textContent = `${file.name} (${Math.ceil(file.size / 1024)} KB)`;
    datasetMessage.textContent = "Dosya seçildi. Önizlemeyi göstermek için butona basın.";
    datasetMessage.classList.remove("success-message");
    setDatasetButtonsDisabled(true);

    const reader = new FileReader();
    datasetReader = reader;
    reader.onload = event => {
        if (datasetReader !== reader) return;
        csvRows = parseCsv(event.target.result);
        csvValidationError = validateCsvHealth(csvRows);
        datasetPreviewButton.disabled = false;
        datasetImportButton.disabled = csvValidationError !== "";
        datasetMessage.textContent = csvValidationError
            ? `${file.name}: ${csvValidationError}`
            : "Dosya okundu. Önizlemeyi gösterebilir veya referans veriyi kaydedebilirsiniz.";
    };
    reader.onerror = () => {
        if (datasetReader !== reader) return;
        datasetMessage.textContent = "CSV dosyası okunamadı.";
        setDatasetButtonsDisabled(true);
    };
    reader.readAsText(file, "UTF-8");
});

datasetPreviewButton?.addEventListener("click", function () {
    if (datasetPreview.hidden) {
        renderCsvPreview();
    } else {
        resetDatasetSelection();
    }
});

// Öğrenci numarasına göre tabloda bulunan kayıtları süzme
function filterStudentRows(input, rowSelector, emptyRow, countBadge, itemName) {
    const searchValue = input.value.trim();
    const rows = document.querySelectorAll(rowSelector);
    let visibleCount = 0;

    rows.forEach(row => {
        row.hidden = !row.dataset.studentNumber.includes(searchValue);
        if (!row.hidden) visibleCount++;
    });

    emptyRow.hidden = visibleCount > 0;
    countBadge.textContent = searchValue
        ? `${visibleCount} / ${rows.length} ${itemName}`
        : `${rows.length} ${itemName}`;
}

referenceNumberSearch?.addEventListener("input", () => {
    filterStudentRows(
        referenceNumberSearch,
        ".reference-table tbody tr[data-student-number]",
        referenceSearchEmpty,
        referenceCount,
        "kayıt");
});

const registeredNumberSearch = document.getElementById("registeredNumberSearch");
const registeredSearchEmpty = document.getElementById("registeredSearchEmpty");
const registeredCount = document.getElementById("registeredCount");
const detailPanel = document.getElementById("adminStudentDetails");
const detailMessage = document.getElementById("detailMessage");
const adminStudentForm = document.getElementById("adminStudentForm");
const completeAdminDocument = document.getElementById("completeAdminDocument");
const deleteAdminDocument = document.getElementById("deleteAdminDocument");
const approveStudentProfile = document.getElementById("approveStudentProfile");
const requestProfileCorrection = document.getElementById("requestProfileCorrection");
let selectedDocumentId = null;

const studentSearch = document.getElementById("studentSearch");
const studentStatusFilter = document.getElementById("studentStatusFilter");
const allStudentsTab = document.getElementById("allStudentsTab");
const completedStudentsTab = document.getElementById("completedStudentsTab");
let showCompletedStudents = false;

// Öğrenci bilgisi, numara ve başvuru durumuna göre kayıtları filtreleme
function filterRegisteredStudents() {
    const rows = document.querySelectorAll(".registered-student-row");
    const search = studentSearch.value.trim().toLocaleLowerCase("tr-TR");
    const number = registeredNumberSearch.value.trim();
    const status = studentStatusFilter.value;
    let visible = 0;

    rows.forEach(row => {
        const studentInfo = [row.dataset.studentName, row.dataset.userName,
            row.dataset.studentNumber, row.dataset.department, row.dataset.email]
            .join(" ").toLocaleLowerCase("tr-TR");
        const matches = (!showCompletedStudents || row.dataset.statusKey === "completed") &&
            (!status || row.dataset.status === status) &&
            row.dataset.studentNumber.includes(number) && studentInfo.includes(search);
        row.hidden = !matches;
        if (matches) visible++;
    });

    registeredSearchEmpty.hidden = visible !== 0;
    registeredCount.textContent = `${visible} / ${rows.length} öğrenci`;
}

// Seçilen sekmeye göre tamamlanan başvuruları gösterme
function selectStudentTab(completed) {
    showCompletedStudents = completed;
    document.getElementById("ek17Form").hidden = !completed;
    document.querySelectorAll(".ek17-selection").forEach(cell => cell.hidden = !completed);
    if (!completed) document.querySelectorAll("input[name='documentIds'][form='ek17Form']")
        .forEach(input => input.checked = false);
    updateEk17Selection();
    allStudentsTab.classList.toggle("active-tab", !completed);
    completedStudentsTab.classList.toggle("active-tab", completed);
    allStudentsTab.setAttribute("aria-pressed", String(!completed));
    completedStudentsTab.setAttribute("aria-pressed", String(completed));
    studentStatusFilter.value = "";
    filterRegisteredStudents();
}

registeredNumberSearch?.addEventListener("input", filterRegisteredStudents);
studentSearch?.addEventListener("input", filterRegisteredStudents);
studentStatusFilter?.addEventListener("change", filterRegisteredStudents);
allStudentsTab?.addEventListener("click", () => selectStudentTab(false));
completedStudentsTab?.addEventListener("click", () => selectStudentTab(true));

function updateEk17Selection(message = "") {
    const selected = document.querySelectorAll("input[name='documentIds'][form='ek17Form']:checked").length;
    const count = document.getElementById("ek17SelectionCount");
    const button = document.getElementById("createEk17Button");
    const status = document.getElementById("ek17SelectionMessage");
    if (count) count.textContent = `${selected} öğrenci seçildi`;
    if (button) button.disabled = selected === 0 || selected > 17;
    if (status) status.textContent = message;
}

document.querySelectorAll("input[name='documentIds'][form='ek17Form']").forEach(input => {
    input.addEventListener("change", event => {
        const selected = document.querySelectorAll("input[name='documentIds'][form='ek17Form']:checked").length;
        if (selected > 17) {
            event.target.checked = false;
            updateEk17Selection("Bir dosyada en fazla 17 öğrenci seçebilirsiniz.");
            return;
        }
        updateEk17Selection();
    });
});
updateEk17Selection();

const fieldLabels = {
    WorkplaceName: "Staj yapılan işyeri", EmployerOrAuthorizedPerson: "İşveren / yetkili",
    EmployerPhoneNumber: "İşyeri telefonu", EmployerFaxNumber: "İşyeri faksı",
    EmployerEmail: "İşyeri e-postası", EmployerWebsite: "İşyeri web adresi",
    EmployeeCount: "Çalışan sayısı", WeekendWork: "Hafta sonu çalışması",
    ReceivesPay: "Ücret alıyor mu?",
    FullName: "Ad soyad", IdentityNumber: "Kimlik no", Nationality: "Uyruk",
    BirthDate: "Doğum tarihi", StudentNumber: "Öğrenci no", Address: "Adres",
    Department: "Bölüm", AcademicYear: "Ek-16 teslim yılı / yarıyılı",
    PreviousInternshipDays: "Önceki staj günleri", Email: "E-posta",
    PhoneNumber: "Telefon", HealthAidStatus: "Sağlık yardımı statüsü",
    InternshipStartDate: "Staj başlangıcı", InternshipEndDate: "Staj bitişi",
    InternshipDayCount: "Toplam staj günü"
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

// Belge, form ve referans alanlarının karşılaştırma tablosunu oluşturma
function renderComparisonRows(targetId, comparisons, unreadableText, emptyText, successText) {
    const target = document.getElementById(targetId);
    const prefix = targetId.replace("Rows", "");
    const summary = document.getElementById(`${prefix}Summary`);
    const toggle = document.getElementById(`${prefix}Toggle`);
    const table = document.getElementById(`${prefix}Table`);
    target.replaceChildren();
    toggle.hidden = true;
    toggle.onclick = null;
    table.hidden = true;

    if (!comparisons?.length) {
        summary.textContent = emptyText;
        return;
    }

    const problems = comparisons.filter(item => item.status !== "match");
    summary.textContent = problems.length
        ? `${problems.length} alanda uyuşmazlık veya eksik bilgi var.`
        : successText;
    toggle.hidden = false;
    toggle.setAttribute("aria-expanded", "false");

    // İlk görünümde yalnızca sorunlu alanları gösterme
    function showRows(showAll) {
        target.replaceChildren();
        table.hidden = !showAll && problems.length === 0;
        toggle.textContent = showAll ? "Yalnızca sorunlu alanları göster" : "Tüm alanları göster";
        toggle.setAttribute("aria-expanded", String(showAll));
        for (const item of showAll ? comparisons : problems) {
            const row = document.createElement("tr");
            const status = item.status === "match" ? "Eşleşiyor"
                : item.status === "mismatch" ? "Uyuşmuyor"
                : item.status === "calculationUnavailable" ? "Tatil takvimi veya form bilgileri yetersiz"
                : item.status === "formValueMissing" ? "Karşılaştırma değeri boş"
                : item.status === "documentEmpty" ? "Belgede boş bırakılmış"
                : unreadableText;

            for (const value of [fieldLabels[item.fieldName] ?? item.fieldName,
                item.documentValue || "—", item.formValue || "—", status]) {
                const cell = document.createElement("td");
                cell.textContent = value;
                row.append(cell);
            }
            target.append(row);
        }
    }

    let showAll = false;
    showRows(showAll);
    toggle.onclick = () => {
        showAll = !showAll;
        showRows(showAll);
    };
}

function fillAdminForm(profile) {
    const fields = {
        FirstName: profile.firstName, LastName: profile.lastName, StudentNumber: profile.studentNumber,
        IdentityNumber: profile.identityNumber, Nationality: profile.nationality,
        BirthDate: profile.birthDate?.substring(0, 10), Address: profile.address,
        Department: profile.department, AcademicYear: profile.academicYear,
        PreviousInternshipDays: profile.previousInternshipDays, Email: profile.email,
        PhoneNumber: profile.phoneNumber, HealthAidStatus: profile.healthAidStatus,
        InternshipStartDate: profile.internshipStartDate?.startsWith("0001")
            ? "" : profile.internshipStartDate?.substring(0, 10),
        InternshipEndDate: profile.internshipEndDate?.startsWith("0001")
            ? "" : profile.internshipEndDate?.substring(0, 10)
    };

    for (const [name, value] of Object.entries(fields)) {
        adminStudentForm.elements.namedItem(name).value = value ?? "";
    }

    adminStudentForm.querySelectorAll("input[name='InternshipDays']").forEach(input => {
        input.checked = (profile.internshipDays ?? []).includes(input.value);
    });
    const weekend = adminStudentForm.elements.namedItem("Workplace.Weekend");
    if (weekend) weekend.value = profile.workplace?.weekend ?? "H";
    const enableWeekend = weekend?.value === "E";
    adminStudentForm.querySelectorAll("[data-weekend-day]").forEach(input => {
        input.disabled = !enableWeekend;
        if (!enableWeekend) input.checked = false;
    });
}

document.getElementById("adminWeekend")?.addEventListener("change", event => {
    const enabled = event.target.value === "E";
    adminStudentForm.querySelectorAll("[data-weekend-day]").forEach(input => {
        input.disabled = !enabled;
        if (!enabled) input.checked = false;
    });
});

// Seçilen öğrencinin form, belge ve referans bilgilerini yükleme
async function showStudentDetails(studentId) {
    detailPanel.hidden = false;
    document.getElementById("adminStudentEdit").open = false;
    document.getElementById("referenceComparisonSection").open = false;
    document.getElementById("documentComparisonSection").open = false;
    detailMessage.textContent = "Öğrenci bilgileri yükleniyor...";
    renderComparisonRows("referenceComparisonRows", null, "", "Karşılaştırma yükleniyor...", "");
    renderComparisonRows("documentComparisonRows", null, "", "Karşılaştırma yükleniyor...", "");

    try {
        const response = await fetch(`/Admin/StudentDetails?studentId=${studentId}`);
        if (!response.ok) throw new Error("Öğrenci bilgileri alınamadı.");
        const data = await response.json();
        document.getElementById("adminStudentId").value = data.studentId;
        document.getElementById("detailStudentName").textContent =
            data.profile.fullName || data.userName;
        selectedDocumentId = data.documentId;

        // Yüklenen belge varsa dosyayı yeni sekmede açan bağlantıyı gösterme
        const documentFileLink = document.getElementById("documentFileLink");
        documentFileLink.hidden = !data.documentId;
        documentFileLink.href = data.documentId ? `/Admin/DocumentFile?documentId=${data.documentId}` : "#";
        deleteAdminDocument.disabled = !data.documentId;
        fillAdminForm(data.profile);
        adminStudentForm.elements.namedItem("InternshipStartDate").required = !!data.documentId;
        adminStudentForm.elements.namedItem("InternshipEndDate").required = !!data.documentId;

        renderComparisonRows("referenceComparisonRows", data.referenceComparisons,
            "Kayıtlı bilgi yok", "CSV referansı bulunamadı.", "Öğrenci formu ve CSV bilgileri eşleşiyor.");
        renderComparisonRows("documentComparisonRows", data.documentComparisons,
            "Belgeden okunamadı", data.documentName
                ? "Belgedeki alanlar okunamadı." : "Ek-16 belgesi bekleniyor.",
            "Ek-16 belgesi ve öğrenci formu eşleşiyor.");
        renderDocumentRules(data.documentRules);
        completeAdminDocument.disabled = !data.canComplete;
        document.getElementById("absentDays").value = data.absentDays || "Yok";
        document.getElementById("retryGoogleForm").disabled = !data.documentId || data.documentStatus !== "Tamamlandı" || data.googleFormSubmitted;
        approveStudentProfile.disabled = !data.canApproveProfile;
        requestProfileCorrection.disabled = !data.canRequestCorrection;
        detailMessage.textContent = "";
        detailPanel.scrollIntoView({ block: "start" });
    } catch (error) {
        detailMessage.textContent = error.message;
    }
}

document.querySelectorAll(".registered-student-row").forEach(row => {
    const open = () => {
        const studentId = row.dataset.studentId;
        history.replaceState(null, "", `/Admin?studentId=${studentId}`);
        showStudentDetails(studentId);
    };
    row.addEventListener("click", event => {
        if (!event.target.closest(".ek17-selection")) open();
    });
    row.addEventListener("keydown", event => {
        if (event.target === row && (event.key === "Enter" || event.key === " ")) {
            event.preventDefault();
            open();
        }
    });
});

// Seçim sayısını dosyayı göndermeden önce kontrol etme
document.getElementById("ek17Form")?.addEventListener("submit", event => {
    const count = document.querySelectorAll("input[name='documentIds']:checked").length;
    if (count < 1 || count > 17) {
        event.preventDefault();
        updateEk17Selection("Ek-17 için 1 ile 17 arasında öğrenci seçin.");
    }
});

document.getElementById("closeStudentDetails")?.addEventListener("click", () => {
    detailPanel.hidden = true;
    history.replaceState(null, "", "/Admin");
});

const initialStudentId = new URLSearchParams(location.search).get("studentId");
if (initialStudentId && /^\d+$/.test(initialStudentId)) {
    showStudentDetails(initialStudentId);
}

// Yönetici işlemlerini sunucuya gönderip yanıtı kontrol etme
async function postAdminAction(url, formData) {
    const response = await fetch(url, { method: "POST", body: formData });
    const text = await response.text();
    if (!response.ok) throw new Error(text || "İşlem tamamlanamadı.");
    return JSON.parse(text);
}

adminStudentForm?.addEventListener("submit", async event => {
    event.preventDefault();
    const button = document.getElementById("saveAdminStudent");
    button.disabled = true;
    try {
        await postAdminAction(adminStudentForm.action, new FormData(adminStudentForm));
        location.reload();
    } catch (error) {
        detailMessage.textContent = error.message;
        button.disabled = false;
    }
});

async function runDocumentAction(button, url, confirmationMessage = "") {
    if (!selectedDocumentId || (confirmationMessage && !confirm(confirmationMessage))) return;

    button.disabled = true;
    const data = new FormData();
    data.append("documentId", selectedDocumentId);
    if (url === "/Admin/CompleteDocument") {
        const absentDays = document.getElementById("absentDays").value.trim() || "Yok";
        data.append("absentDays", absentDays);
    }
    data.append("__RequestVerificationToken",
        adminStudentForm.querySelector("input[name='__RequestVerificationToken']").value);

    try {
        const result = await postAdminAction(url, data);
        if (result.message) alert(result.message);
        location.reload();
    } catch (error) {
        detailMessage.textContent = error.message;
        button.disabled = false;
    }
}

async function runProfileAction(button, url) {
    const studentId = document.getElementById("adminStudentId").value;
    if (!studentId) return;

    button.disabled = true;
    const data = new FormData();
    data.append("studentId", studentId);
    data.append("__RequestVerificationToken",
        adminStudentForm.querySelector("input[name='__RequestVerificationToken']").value);

    try {
        await postAdminAction(url, data);
        location.reload();
    } catch (error) {
        detailMessage.textContent = error.message;
        button.disabled = false;
    }
}

approveStudentProfile?.addEventListener("click", () => {
    runProfileAction(approveStudentProfile, "/Admin/ApproveProfile");
});

requestProfileCorrection?.addEventListener("click", () => {
    runProfileAction(requestProfileCorrection, "/Admin/RequestProfileCorrection");
});

completeAdminDocument?.addEventListener("click", () => {
    runDocumentAction(completeAdminDocument, "/Admin/CompleteDocument");
});

document.getElementById("retryGoogleForm")?.addEventListener("click", () => {
    runDocumentAction(document.getElementById("retryGoogleForm"), "/Admin/RetryGoogleForm",
        "Tekrar göndermeden önce Google Form yanıtlarını kontrol ettiniz mi?");
});

deleteAdminDocument?.addEventListener("click", () => {
    runDocumentAction(
        deleteAdminDocument,
        "/Admin/DeleteDocument",
        "Seçili Ek-16 belgesi silinsin mi?");
});
