namespace NinarFmPlayer.Shared;

/// <summary>Day and month names. The app ships without culture data, and the months are the ones used in Syria.</summary>
public static class ArabicDate
{
    private static readonly string[] Days = ["الأحد", "الاثنين", "الثلاثاء", "الأربعاء", "الخميس", "الجمعة", "السبت"];
    private static readonly string[] Months =
        ["كانون الثاني", "شباط", "آذار", "نيسان", "أيار", "حزيران", "تموز", "آب", "أيلول", "تشرين الأول", "تشرين الثاني", "كانون الأول"];

    public static string Weekday(DateOnly date) => Days[(int)date.DayOfWeek];
    public static string DayAndMonth(DateOnly date) => $"{date.Day} {Months[date.Month - 1]}";

    /// <summary>"اليوم 14:05", "أمس 14:05", "28 كانون الأول".</summary>
    public static string When(DateTime at, DateTime now) => (now.Date - at.Date).Days switch
    {
        0 => $"اليوم {at:HH:mm}",
        1 => $"أمس {at:HH:mm}",
        _ => DayAndMonth(DateOnly.FromDateTime(at))
    };
}
