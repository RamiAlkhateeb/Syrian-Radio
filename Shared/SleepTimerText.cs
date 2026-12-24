namespace NinarFmPlayer.Shared;

/// <summary>The time left on the sleep timer, in whole minutes rounded up (so 30 minutes starts at "30").</summary>
public static class SleepTimerText
{
    /// <summary>Follows «بعد»: "دقيقة واحدة", "دقيقتين", "5 دقائق", "25 دقيقة".</summary>
    public static string Minutes(TimeSpan left) => Whole(left) switch
    {
        1 => "دقيقة واحدة",
        2 => "دقيقتين",
        <= 10 and var few => $"{few} دقائق",
        var many => $"{many} دقيقة"
    };

    /// <summary>How long until <see cref="Minutes"/> changes (or the time is up). Never zero, so a timer can wait for it.</summary>
    public static TimeSpan UntilNextMinute(TimeSpan left)
    {
        var wait = left - TimeSpan.FromMinutes(Whole(left) - 1);
        return wait > MinWait ? wait : MinWait;
    }

    private static readonly TimeSpan MinWait = TimeSpan.FromMilliseconds(50);

    private static int Whole(TimeSpan left) => Math.Max(1, (int)Math.Ceiling(left.TotalMinutes));
}
