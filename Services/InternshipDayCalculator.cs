namespace StajYonetimSistemi.Services;

public class InternshipDayCalculator
{
    // Yıllara göre Ramazan Bayramı'nın ilk gününü tutma
    private static readonly Dictionary<int, DateTime> RamadanHolidays = new Dictionary<int, DateTime>
    {
        { 2025, new DateTime(2025, 3, 30) },
        { 2026, new DateTime(2026, 3, 20) },
        { 2027, new DateTime(2027, 3, 9) },
        { 2028, new DateTime(2028, 2, 26) },
        { 2029, new DateTime(2029, 2, 14) },
        { 2030, new DateTime(2030, 2, 4) }
    };

    // Yıllara göre Kurban Bayramı'nın ilk gününü tutma
    private static readonly Dictionary<int, DateTime> SacrificeHolidays = new Dictionary<int, DateTime>
    {
        { 2025, new DateTime(2025, 6, 6) },
        { 2026, new DateTime(2026, 5, 27) },
        { 2027, new DateTime(2027, 5, 16) },
        { 2028, new DateTime(2028, 5, 5) },
        { 2029, new DateTime(2029, 4, 24) },
        { 2030, new DateTime(2030, 4, 13) }
    };

    // Başlangıç ve bitiş günleri dahil seçilen staj günlerini hesaplama
    public Nullable<int> Calculate(DateTime startDate, DateTime endDate, List<string> workDays)
    {
        if (startDate == DateTime.MinValue || endDate.Date < startDate.Date || workDays == null || workDays.Count == 0)
        {
            return null;
        }

        // Takvimi bilinmeyen yıllar için eksik tatille sonuç üretmeme
        for (int year = startDate.Year; year <= endDate.Year; year++)
        {
            if (RamadanHolidays.ContainsKey(year) == false || SacrificeHolidays.ContainsKey(year) == false)
            {
                return null;
            }
        }

        int totalDays = 0;
        DateTime date = startDate.Date;
        while (true)
        {
            string dayName = date.DayOfWeek.ToString().ToLowerInvariant();
            if (workDays.Contains(dayName) && IsHoliday(date) == false)
            {
                totalDays = totalDays + 1;
            }

            if (date == endDate.Date)
            {
                break;
            }

            date = date.AddDays(1);
        }

        return totalDays;
    }

    // Tam ve yarım gün resmî tatilleri staj günü saymama
    private bool IsHoliday(DateTime date)
    {
        DateTime ramadan = RamadanHolidays[date.Year];
        DateTime sacrifice = SacrificeHolidays[date.Year];

        if ((date.Month == 1 && date.Day == 1) ||
            (date.Month == 4 && date.Day == 23) ||
            (date.Month == 5 && (date.Day == 1 || date.Day == 19)) ||
            (date.Month == 7 && date.Day == 15) ||
            (date.Month == 8 && date.Day == 30) ||
            (date.Month == 10 && date.Day == 29) ||
            (date >= ramadan && date < ramadan.AddDays(3)) ||
            (date >= sacrifice && date < sacrifice.AddDays(4)))
        {
            return true;
        }

        if ((date.Month == 10 && date.Day == 28) ||
            date == ramadan.AddDays(-1) || date == sacrifice.AddDays(-1))
        {
            return true;
        }

        return false;
    }
}
