using System.Text.Json;
using System.Text.Json.Serialization;

namespace NinarFmPlayer.Shared;

/// <param name="Station">The id of the station it was heard on.</param>
/// <param name="At">When it was last heard, local time.</param>
public sealed record HeardSong(string Title, string Station, DateTime At, bool Saved = false)
{
    /// <summary>A search always finds something; the radio only gives us the name.</summary>
    [JsonIgnore] public string YouTube => "https://www.youtube.com/results?search_query=" + Uri.EscapeDataString(Title);
}

/// <summary>The songs heard, the latest first. Saved ones stay; of the others only the latest are kept.</summary>
public sealed class SongLog
{
    public const int Kept = 60;

    public List<HeardSong> Songs { get; set; } = [];

    /// <summary>False when nothing changed: it is still the same song, or no song at all.</summary>
    public bool Hear(string title, string station, DateTime now)
    {
        title = title.Trim();
        if (title == "" || string.Equals(title, RadioStations.Find(station)?.Name, StringComparison.OrdinalIgnoreCase)) return false;
        var at = Songs.FindIndex(song => song.Station == station && string.Equals(song.Title, title, StringComparison.OrdinalIgnoreCase));
        if (at == 0) return false;

        var saved = at > 0 && Songs[at].Saved;
        if (at > 0) Songs.RemoveAt(at);
        Songs.Insert(0, new(title, station, now, saved));
        foreach (var old in Songs.Where(song => !song.Saved).Skip(Kept).ToList()) Songs.Remove(old);
        return true;
    }

    public void ToggleSaved(string title, string station)
    {
        var at = Songs.FindIndex(song => song.Title == title && song.Station == station);
        if (at >= 0) Songs[at] = Songs[at] with { Saved = !Songs[at].Saved };
    }

    /// <summary>Forgets what was heard, except what was saved.</summary>
    public void Clear() => Songs.RemoveAll(song => !song.Saved);

    public string Write() => JsonSerializer.Serialize(this, SongJson.Default.SongLog);

    /// <summary>An empty log when there is none yet or it can't be read.</summary>
    public static SongLog Read(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new();
        try { return JsonSerializer.Deserialize(json, SongJson.Default.SongLog) is { Songs: not null } log ? log : new(); }
        catch (JsonException) { return new(); }
    }
}

[JsonSerializable(typeof(SongLog))]
internal sealed partial class SongJson : JsonSerializerContext;
