using System.Globalization;

namespace NinarFmPlayer.Shared;

/// <summary>When Home offers to put the app on the iPhone's Home Screen: not to someone who just arrived, and at most twice.
/// The same rule as in NxtTask and Makdous.</summary>
public sealed record InstallOffer(DateOnly FirstVisit, int Refusals = 0, DateOnly? RefusedOn = null)
{
    private const int DaysUntilSecond = 7;

    public bool IsDue(DateOnly today, bool hasListened) => Refusals switch
    {
        0 => hasListened || today > FirstVisit,
        1 => today >= RefusedOn?.AddDays(DaysUntilSecond),
        _ => false
    };

    public InstallOffer Refuse(DateOnly today) => this with { Refusals = Refusals + 1, RefusedOn = today };

    /// <summary>"2026-12-30|1|2027-01-02"</summary>
    public string Write() => $"{Text(FirstVisit)}|{Refusals.ToString(CultureInfo.InvariantCulture)}|{(RefusedOn is { } day ? Text(day) : "")}";

    /// <summary>Null when there is none yet or it can't be read.</summary>
    public static InstallOffer? Read(string? text) =>
        text?.Split('|') is [var first, var refusals, var refused] && Date(first) is { } visit && int.TryParse(refusals, NumberStyles.None, CultureInfo.InvariantCulture, out var count)
            ? new(visit, count, Date(refused)) : null;

    private static string Text(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    private static DateOnly? Date(string text) => DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;
}
