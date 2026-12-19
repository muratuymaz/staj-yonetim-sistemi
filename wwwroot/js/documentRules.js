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
