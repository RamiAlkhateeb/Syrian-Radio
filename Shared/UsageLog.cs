using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace NinarFmPlayer.Shared;

/// <summary>Seconds the app was on screen, and seconds each station was heard.</summary>
public sealed class UsageTime
{
    public double App { get; set; }
    public Dictionary<string, double> Stations { get; set; } = [];

    [JsonIgnore] public double Heard => Stations.Values.Sum();

    public void Add(double app, IEnumerable<KeyValuePair<string, double>> stations)
    {
        App = Math.Round(App + app, 1);
        foreach (var (id, seconds) in stations) Stations[id] = Math.Round(Stations.GetValueOrDefault(id) + seconds, 1);
    }
}

/// <summary>How long the app was used, day by day. It is kept on this device only (<see cref="UsageService"/>).</summary>
public sealed class UsageLog
{
    public const int DaysKept = 60;

    /// <summary>By date (yyyy-MM-dd).</summary>
    public Dictionary<string, UsageTime> Days { get; set; } = [];
    /// <summary>Everything from before the days that are kept.</summary>
    public UsageTime Older { get; set; } = new();

    public void Add(DateOnly today, double app, IEnumerable<KeyValuePair<string, double>> stations)
    {
        var key = Key(today);
        if (!Days.TryGetValue(key, out var day)) Days[key] = day = new();
        day.Add(app, stations);

        var first = Key(today.AddDays(1 - DaysKept));
        foreach (var old in Days.Keys.Where(k => string.CompareOrdinal(k, first) < 0).ToList())
        {
            Older.Add(Days[old].App, Days[old].Stations);
            Days.Remove(old);
        }
    }

    /// <summary>The last <paramref name="days"/> days including today; null is everything.</summary>
    public UsageTime Sum(DateOnly today, int? days)
    {
        var sum = new UsageTime();
        if (days is null) sum.Add(Older.App, Older.Stations);
        var first = days is { } n ? Key(today.AddDays(1 - n)) : "";
        foreach (var (date, time) in Days)
            if (string.CompareOrdinal(date, first) >= 0) sum.Add(time.App, time.Stations);
        return sum;
    }

    public string Write() => JsonSerializer.Serialize(this, UsageJson.Default.UsageLog);

    /// <summary>An empty log when there is none yet or it can't be read.</summary>
    public static UsageLog Read(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new();
        try { return JsonSerializer.Deserialize(json, UsageJson.Default.UsageLog) is { Days: not null, Older: not null } log ? log : new(); }
        catch (JsonException) { return new(); }
    }

    private static string Key(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}

[JsonSerializable(typeof(UsageLog))]
internal sealed partial class UsageJson : JsonSerializerContext;

public static class DurationText
{
    /// <summary>"أقل من دقيقة", "12 دقيقة", "ساعة و5 دقائق".</summary>
    public static string Of(double seconds)
    {
        if (seconds is > 0 and < 60) return "أقل من دقيقة";
        var minutes = (int)(seconds / 60);
        var hours = minutes / 60;
        var rest = minutes % 60;
        if (hours == 0) return Count(rest, "دقيقة", "دقيقتان", "دقائق");
        var text = Count(hours, "ساعة", "ساعتان", "ساعات");
        return rest == 0 ? text : $"{text} و{Count(rest, "دقيقة", "دقيقتان", "دقائق")}";
    }

    private static string Count(int n, string one, string two, string few) => n switch
    {
        1 => one,
        2 => two,
        >= 3 and <= 10 => $"{n} {few}",
        _ => $"{n} {one}"
    };
}
