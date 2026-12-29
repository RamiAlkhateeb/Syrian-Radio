using NinarFmPlayer.Shared;

namespace NinarFmPlayer.Tests;

public class UsageLogTests
{
    private static readonly DateOnly Today = new(2026, 12, 29);
    private static Dictionary<string, double> Heard(string id, double seconds) => new() { [id] = seconds };

    [Fact]
    public void Adds_up_by_day_and_station()
    {
        var log = new UsageLog();
        log.Add(Today, 10, Heard("sham", 10));
        log.Add(Today, 0, Heard("rozana", 50));
        log.Add(Today.AddDays(-6), 5, Heard("sham", 100));
        log.Add(Today.AddDays(-7), 5, Heard("sham", 1000));

        Assert.Equal(60, log.Sum(Today, 1).Heard);
        Assert.Equal(10, log.Sum(Today, 1).App);
        Assert.Equal(110, log.Sum(Today, 7).Stations["sham"]);
        Assert.Equal(1160, log.Sum(Today, null).Heard);
    }

    [Fact]
    public void Old_days_are_folded_together_and_still_count()
    {
        var log = new UsageLog();
        for (var i = 99; i >= 0; i--) log.Add(Today.AddDays(-i), 1, Heard("sham", 2));

        Assert.Equal(UsageLog.DaysKept, log.Days.Count);
        Assert.Equal(200, log.Sum(Today, null).Heard);
        Assert.Equal(100, log.Sum(Today, null).App);
    }

    [Fact]
    public void Survives_saving()
    {
        var log = new UsageLog();
        log.Add(Today, 12.34, Heard("ninar", 5));
        var read = UsageLog.Read(log.Write()).Sum(Today, 1);
        Assert.Equal((12.3, 5.0), (read.App, read.Stations["ninar"]));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("null")]
    [InlineData("""{"Days":null}""")]
    public void Starts_again_when_unreadable(string? json) => Assert.Empty(UsageLog.Read(json).Days);

    [Theory]
    [InlineData(0, "0 دقيقة")]
    [InlineData(59, "أقل من دقيقة")]
    [InlineData(60, "دقيقة")]
    [InlineData(150, "دقيقتان")]
    [InlineData(600, "10 دقائق")]
    [InlineData(660, "11 دقيقة")]
    [InlineData(3600, "ساعة")]
    [InlineData(3900, "ساعة و5 دقائق")]
    [InlineData(7200, "ساعتان")]
    [InlineData(43200, "12 ساعة")]
    public void Writes_durations(double seconds, string expected) => Assert.Equal(expected, DurationText.Of(seconds));
}
