namespace StajYonetimSistemi.Models;

// Ek-16 belge durumlarını ortak biçimde tanımlama
public static class DocumentStatus
{
    public const string Uploaded = "Uploaded";
    public const string Reviewing = "Reviewing";
    public const string Incomplete = "Incomplete";
    public const string ProfileReviewing = "ProfileReviewing";
    public const string ProfileApproved = "ProfileApproved";
    public const string ProfileNeedsCorrection = "ProfileNeedsCorrection";
    public const string AwaitingStudentApproval = "AwaitingStudentApproval";
    public const string Approved = "Approved";
    public const string Completed = "Completed";
}
