using System.Text.Json;
using NinarFmPlayer.Shared;

namespace NinarFmPlayer.Tests;

public class DemoAssistantTests
{
    // The same shape Pages/Assistant.razor (BuildPrompt) sends.
    private static string Prompt(string listener, params string[] offered) => $"""
        You are the music assistant inside the "Syrian Radio" app.
            Already offered (do not offer again): {(offered.Length == 0 ? "(none)" : string.Join("; ", offered))}

            Conversation so far:
            Listener: {listener}
        """;

    private static async Task<JsonElement> AskAsync(string prompt) =>
        JsonDocument.Parse(await new DemoAssistant().GenerateJsonAsync(prompt, new object())).RootElement;

    [Fact]
    public async Task Answers_with_options_the_assistant_page_accepts()
    {
        var answer = await AskAsync(Prompt("بدي شي طربي قديم"));

        Assert.Equal("options", answer.GetProperty("stage").GetString());
        Assert.False(string.IsNullOrWhiteSpace(answer.GetProperty("reply").GetString()));
        var options = answer.GetProperty("options").EnumerateArray().ToList();
        Assert.InRange(options.Count, 3, 5); // Assistant.razor's Validate needs at least 3.
        Assert.All(options, o =>
        {
            Assert.False(string.IsNullOrWhiteSpace(o.GetProperty("title").GetString()));
            Assert.False(string.IsNullOrWhiteSpace(o.GetProperty("artist").GetString()));
        });
    }

    [Fact]
    public async Task Says_it_is_a_demo_on_the_first_list()
    {
        var answer = await AskAsync(Prompt("أي شي"));
        Assert.Contains("تجريبي", answer.GetProperty("reply").GetString());
    }

    [Theory]
    [InlineData("بدي أغنية لفيروز", "فيروز")]
    [InlineData("شي لأم كلثوم", "أم كلثوم")]
    [InlineData("بدي جورج وسوف", "جورج وسوف")]
    public void Matches_the_singer_the_listener_names(string text, string artist)
    {
        var picks = DemoAssistant.Pick(text, []);
        Assert.Equal(artist, picks[0].Artist);
    }

    [Fact]
    public void Folds_hamza_and_taa_marbuta_spellings()
    {
        var picks = DemoAssistant.Pick("شي لام كلثوم", []);
        Assert.Equal("أم كلثوم", picks[0].Artist);
    }

    [Fact]
    public async Task Never_repeats_a_song_already_offered()
    {
        var first = DemoAssistant.Pick("طرب", []).Select(DemoAssistant.Label).ToArray();
        var answer = await AskAsync(Prompt("اقترح غيرها", first));
        var again = answer.GetProperty("options").EnumerateArray()
            .Select(o => $"{o.GetProperty("title").GetString()} – {o.GetProperty("artist").GetString()}");
        Assert.Empty(again.Intersect(first));
    }

    [Fact]
    public async Task Starts_over_when_every_song_was_offered()
    {
        var all = DemoAssistant.Catalogue.Select(DemoAssistant.Label).ToArray();
        var answer = await AskAsync(Prompt("اقترح غيرها", all));
        Assert.Equal(DemoAssistant.OptionsPerReply, answer.GetProperty("options").GetArrayLength());
    }

    [Fact]
    public async Task Keeps_offering_full_lists_however_long_the_listener_asks()
    {
        var offered = new List<string>();
        string[] previous = [];
        for (var round = 1; round <= 15; round++)
        {
            // The page lists each song once, latest last (Assistant.razor, BuildPrompt).
            var latestLast = Enumerable.Reverse(offered).Distinct().Reverse().ToArray();
            var answer = await AskAsync(Prompt("اقترح غيرها", latestLast));
            var labels = answer.GetProperty("options").EnumerateArray()
                .Select(o => $"{o.GetProperty("title").GetString()} – {o.GetProperty("artist").GetString()}").ToArray();

            Assert.Equal(DemoAssistant.OptionsPerReply, labels.Distinct().Count());
            Assert.Empty(labels.Intersect(previous));
            offered.AddRange(labels);
            previous = labels;
        }
    }

    [Fact]
    public void Catalogue_has_no_duplicates() =>
        Assert.Equal(DemoAssistant.Catalogue.Count, DemoAssistant.Catalogue.Select(DemoAssistant.Label).Distinct().Count());
}
