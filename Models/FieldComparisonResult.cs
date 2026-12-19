namespace StajYonetimSistemi.Models;

// Karşılaştırma sonuçlarında kullanılan durumları tanımlama
public static class FieldComparisonStatus
{
    public const string Match = "match";
    public const string Mismatch = "mismatch";
    public const string Unreadable = "unreadable";
    // Başlığı olup değeri boş bırakılan alanı işaretleme
    public const string DocumentEmpty = "documentEmpty";
    public const string FormValueMissing = "formValueMissing";
    public const string CalculationUnavailable = "calculationUnavailable";
}

// Belge kuralı sonuçlarında kullanılan durumları tanımlama
public static class DocumentRuleStatus
{
    public const string Valid = "valid";
    public const string Error = "error";
    public const string Warning = "warning";
    public const string Unreadable = "unreadable";
}

public sealed class DocumentRuleResult
{
    public string FieldName { get; init; } = "";
    public Nullable<int> DocumentValue { get; init; }
    public string Status { get; init; } = DocumentRuleStatus.Unreadable;
    public string Message { get; init; } = "";
    public bool BlocksApproval { get; init; }
}

// Tek bir alanın karşılaştırma sonucunu tutma
public sealed class FieldComparisonResult
{
    private string fieldName = "";
    private string? documentValue;
    private string? formValue;
    private string status = FieldComparisonStatus.Unreadable;

    // Karşılaştırılan alanın adını tutma
    public string FieldName
    {
        get
        {
            return fieldName;
        }

        init
        {
            fieldName = value;
        }
    }

    // İlk kaynaktaki değeri tutma
    public string? DocumentValue
    {
        get
        {
            return documentValue;
        }

        init
        {
            documentValue = value;
        }
    }

    // Karşılaştırılacak ikinci kaynaktaki değeri tutma
    public string? FormValue
    {
        get
        {
            return formValue;
        }

        init
        {
            formValue = value;
        }
    }

    // Durum bilgisini tutma
    public string Status
    {
        get
        {
            return status;
        }

        init
        {
            status = value;
        }
    }
}
