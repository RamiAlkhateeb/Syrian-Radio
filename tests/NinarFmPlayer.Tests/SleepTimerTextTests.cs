using NinarFmPlayer.Shared;

namespace NinarFmPlayer.Tests;

public class SleepTimerTextTests
{
    [Theory]
    [InlineData(60 * 60, "60 دقيقة")]
    [InlineData(30 * 60, "30 دقيقة")]
    [InlineData(29 * 60 + 1, "30 دقيقة")]
    [InlineData(29 * 60, "29 دقيقة")]
    [InlineData(10 * 60, "10 دقائق")]
    [InlineData(3 * 60, "3 دقائق")]
    [InlineData(2 * 60, "دقيقتين")]
    [InlineData(60, "دقيقة واحدة")]
    [InlineData(1, "دقيقة واحدة")]
    [InlineData(0, "دقيقة واحدة")]
    public void Shows_whole_minutes_left(int seconds, string expected) =>
        Assert.Equal(expected, SleepTimerText.Minutes(TimeSpan.FromSeconds(seconds)));

    [Fact]
    public void Counts_down_every_minute_and_ends_on_time()
    {
        var left = TimeSpan.FromMinutes(15);
        var shown = new List<string>();
        while (left > TimeSpan.Zero)
        {
            shown.Add(SleepTimerText.Minutes(left));
            left -= SleepTimerText.UntilNextMinute(left);
        }

        Assert.Equal(15, shown.Distinct().Count());
        Assert.Equal(15, shown.Count);
        Assert.Equal(TimeSpan.Zero, left);
    }
}
