using NinarFmPlayer.Shared;

namespace NinarFmPlayer.Tests;

public class RadioStationsTests
{
    [Fact]
    public void Ids_are_unique() =>
        Assert.Equal(RadioStations.All.Count, RadioStations.All.Select(s => s.Id).Distinct().Count());

    [Fact]
    public void Frequencies_are_far_enough_apart_for_the_tuner_to_tell_them_apart()
    {
        // Index.razor snaps the tuner to a station within 0.25 MHz.
        var sorted = RadioStations.All.Select(s => s.Frequency).Order().ToList();
        Assert.All(sorted.Zip(sorted.Skip(1)), pair => Assert.True(pair.Second - pair.First >= 0.5, $"{pair.First} and {pair.Second}"));
    }

    [Fact]
    public void Frequencies_fit_on_the_tuner_scale() =>
        Assert.All(RadioStations.All, s => Assert.InRange(s.Frequency, 86.0, 106.0));

    [Fact]
    public void Live_stations_have_a_stream_and_website_only_stations_have_a_page()
    {
        foreach (var s in RadioStations.All)
        {
            if (s.IsLiveStream)
                Assert.True(Uri.TryCreate(s.StreamUrl, UriKind.Absolute, out _), $"{s.Id}: stream URL");
            else
                Assert.False(string.IsNullOrEmpty(s.Href) && s.EmbedUrl is null, $"{s.Id}: nothing to open");
        }
    }

    [Fact]
    public void Only_the_proxied_stream_is_plain_http()
    {
        // The app is served over HTTPS: an http:// stream only plays through the worker.
        Assert.All(RadioStations.All.Where(s => s.IsLiveStream), s =>
            Assert.True(s.UseProxy || s.StreamUrl.StartsWith("https://", StringComparison.Ordinal), s.Id));
    }

    [Fact]
    public void Now_playing_is_only_claimed_for_stations_the_worker_knows()
    {
        // worker/src/index.js serves /now-playing for these ids only.
        string[] workerStations = ["ninar", "sham", "rozana"];
        Assert.All(RadioStations.All.Where(s => s.HasNowPlaying), s => Assert.Contains(s.Id, workerStations));
    }

    [Theory]
    // Each stream comes from the broadcaster's own server, the one its own site or directory listing names.
    [InlineData("damascus", "stream.damasradio.fm")]
    [InlineData("syria-tv", "stream1.syria.fm")]
    public void Damascus_and_Syria_TV_play_their_own_streams(string id, string host)
    {
        var station = RadioStations.Find(id)!;
        Assert.True(station.IsLiveStream);
        Assert.False(station.UseProxy);
        Assert.Equal(host, new Uri(station.StreamUrl).Host);
    }

    [Fact]
    public void Radio_Damascus_falls_back_to_its_website_when_the_stream_is_full() =>
        // Its Icecast server refuses listeners past its cap; the app then shows the EmbedUrl page.
        Assert.Equal("https://damasradio.fm/", RadioStations.Find("damascus")!.EmbedUrl);

    [Fact]
    public void The_dead_ORTAS_stream_is_not_used() =>
        Assert.DoesNotContain(RadioStations.All, s => s.StreamUrl.Contains("ortas.live", StringComparison.OrdinalIgnoreCase));

    [Theory]
    [InlineData("ROZANA", "rozana")]
    [InlineData("sham", "sham")]
    public void Find_ignores_case(string query, string expected) => Assert.Equal(expected, RadioStations.Find(query)?.Id);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("nope")]
    public void Find_returns_null_for_unknown_ids(string? query) => Assert.Null(RadioStations.Find(query));
}
