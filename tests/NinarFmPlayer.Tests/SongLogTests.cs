using NinarFmPlayer.Shared;

namespace NinarFmPlayer.Tests;

public class SongLogTests
{
    private static readonly DateTime Now = new(2026, 12, 30, 14, 5, 0);

    [Fact]
    public void Latest_first_and_the_same_song_once()
    {
        var log = new SongLog();
        Assert.True(log.Hear("A", "rozana", Now));
        Assert.False(log.Hear(" a ", "rozana", Now.AddMinutes(1)));
        Assert.True(log.Hear("B", "rozana", Now.AddMinutes(4)));
        log.ToggleSaved("A", "rozana");
        Assert.True(log.Hear("A", "rozana", Now.AddMinutes(8)));

        Assert.Equal(["A", "B"], log.Songs.Select(s => s.Title));
        Assert.True(log.Songs[0].Saved);
    }

    [Fact]
    public void Ignores_the_name_of_the_station()
    {
        var log = new SongLog();
        Assert.False(log.Hear("روزنة FM", "rozana", Now));
        Assert.False(log.Hear("  ", "rozana", Now));
    }

    [Fact]
    public void Drops_old_songs_but_never_saved_ones()
    {
        var log = new SongLog();
        log.Hear("keep", "sham", Now);
        log.ToggleSaved("keep", "sham");
        for (var i = 0; i < SongLog.Kept + 20; i++) log.Hear($"song {i}", "sham", Now);

        Assert.Equal(SongLog.Kept + 1, log.Songs.Count);
        Assert.Contains(log.Songs, s => s.Title == "keep");
        log.Clear();
        Assert.Equal("keep", Assert.Single(log.Songs).Title);
    }

    [Fact]
    public void Survives_saving()
    {
        var log = new SongLog();
        log.Hear("جوليا بطرس - حبيبي", "rozana", Now);
        Assert.Equal(log.Songs, SongLog.Read(log.Write()).Songs);
        Assert.Empty(SongLog.Read("broken").Songs);
        Assert.Empty(SongLog.Read(null).Songs);
    }

    [Theory]
    [InlineData(0, "اليوم 14:05")]
    [InlineData(1, "أمس 14:05")]
    [InlineData(3, "30 كانون الأول")]
    public void Says_when(int daysLater, string expected) => Assert.Equal(expected, ArabicDate.When(Now, Now.AddDays(daysLater)));
}

public class StationOrderTests
{
    private static int At(string id) => RadioStations.All.ToList().FindIndex(s => s.Id == id);

    [Fact]
    public void Favourites_come_first()
    {
        var order = RadioStations.Order(new HashSet<string> { "rozana", "damascus" });
        Assert.Equal([At("damascus"), At("rozana")], order.Take(2));
        Assert.Equal(RadioStations.All.Count, order.Distinct().Count());
    }

    [Fact]
    public void Steps_through_that_order_and_around()
    {
        var order = RadioStations.Order(new HashSet<string> { "rozana" });
        Assert.Equal(At("ninar"), RadioStations.Step(order, At("rozana"), 1, _ => true));
        Assert.Equal(order[^1], RadioStations.Step(order, At("rozana"), -1, _ => true));
        Assert.Equal(At("sham"), RadioStations.Step(order, At("rozana"), 1, i => i != At("ninar")));
    }

    [Fact]
    public void Starts_at_the_edge_between_stations()
    {
        var order = RadioStations.Order(new HashSet<string> { "rozana" });
        Assert.Equal(order[0], RadioStations.Step(order, null, 1, _ => true));
        Assert.Equal(order[^1], RadioStations.Step(order, null, -1, _ => true));
    }

    [Theory]
    [InlineData(98.1, "rozana")]
    [InlineData(89.4, "ninar")]
    public void Finds_the_station_nearby(double frequency, string id) => Assert.Equal(At(id), RadioStations.Near(frequency));

    [Fact]
    public void A_tap_on_the_dial_reaches_further() => Assert.Equal(At("damascus"), RadioStations.Near(94.5, within: 0.8));

    [Fact]
    public void Finds_nothing_between_stations() => Assert.Null(RadioStations.Near(94.5));
}
