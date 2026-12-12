namespace StajYonetimSistemi.Models;

// Öğrencinin bildirdiği mühendis bilgilerini tutma
public class EngineerInformation
{
    public int? Count { get; set; }
    public List<string> Departments { get; set; } = new();
    public WorkplaceInformation? Workplace { get; set; }
}

// Öğrencinin girdiği işyeri ve yetkili bilgilerini tutma
public class WorkplaceInformation
{
    public string? Name { get; set; }
    public string? Sector { get; set; }
    public string? Address { get; set; }
    public string? Phone { get; set; }
    public string? Fax { get; set; }
    public string? Email { get; set; }
    public string? Website { get; set; }
    public string? Abroad { get; set; }
    public string? Weekend { get; set; }
    public int? EmployeeCount { get; set; }
    public string? Paid { get; set; }
    public string? ContactName { get; set; }
    public string? ContactTitle { get; set; }
    public string? ContactEmail { get; set; }
    public string? ContactPhone { get; set; }
}
