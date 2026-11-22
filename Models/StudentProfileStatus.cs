namespace StajYonetimSistemi.Models;

// Öğrenci bilgi formunun inceleme durumlarını tanımlama
public static class StudentProfileStatus
{
    public const string Draft = "Draft";
    public const string Reviewing = "Reviewing";
    public const string Approved = "Approved";
    public const string NeedsCorrection = "NeedsCorrection";
}
