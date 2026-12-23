using System.Text.Json;
using Nxt.UI.Ai;

namespace NinarFmPlayer.Shared;

/// <summary>
/// The assistant for visitors without a Gemini key: no model and no network, just a hand-picked list of well-known
/// Arabic songs matched to the listener's words. It always answers with a short list to choose from (the
/// "options" stage of Pages/Assistant.razor); the chosen song's YouTube link is made by the page itself.
/// With a key set in Settings, GeminiClient uses Gemini and never calls this.
/// </summary>
public sealed class DemoAssistant : IAiFallback
{
    public const int OptionsPerReply = 4;

    public string Name => "وضع تجريبي";
    public bool IsAvailable => true;

    public sealed record Song(string Title, string Artist, params string[] Tags);

    // Real, widely known songs only. Tags are the words a listener is likely to use (Arabic, a few dialect forms).
    public static readonly IReadOnlyList<Song> Catalogue =
    [
        new("قدك المياس", "صباح فخري", "طرب", "طربي", "حلب", "سوري", "سورية", "قديم", "قديمة", "قدود", "صباح فخري"),
        new("يا مال الشام", "صباح فخري", "طرب", "طربي", "شام", "دمشق", "سوري", "سورية", "قديم", "قديمة", "قدود", "صباح فخري"),
        new("خمرة الحب", "صباح فخري", "طرب", "طربي", "سوري", "سورية", "قديم", "قديمة", "صباح فخري"),
        new("الأطلال", "أم كلثوم", "طرب", "طربي", "حزين", "حزينة", "قديم", "قديمة", "كلاسيك", "أم كلثوم", "ام كلثوم"),
        new("أنت عمري", "أم كلثوم", "طرب", "طربي", "رومانسي", "رومانسية", "حب", "قديم", "قديمة", "أم كلثوم", "ام كلثوم"),
        new("ألف ليلة وليلة", "أم كلثوم", "طرب", "طربي", "رومانسي", "سهرة", "قديم", "قديمة", "أم كلثوم", "ام كلثوم"),
        new("نسم علينا الهوا", "فيروز", "فيروز", "صباح", "صباحي", "صبح", "هادي", "هادئة", "حنين", "قديم", "قديمة"),
        new("سألوني الناس", "فيروز", "فيروز", "حزين", "حزينة", "حنين", "شوق", "صباح", "قديم", "قديمة"),
        new("شط اسكندرية", "فيروز", "فيروز", "صباح", "صباحي", "فرح", "مبسوط", "صيف", "قديم", "قديمة"),
        new("سائليني يا شآم", "فيروز", "فيروز", "شام", "دمشق", "سوري", "سورية", "وطن", "حنين", "قديم", "قديمة"),
        new("ع هدير البوسطة", "فيروز", "فيروز", "فرح", "مبسوط", "رايق", "صباح", "صباحي", "مرح"),
        new("قارئة الفنجان", "عبد الحليم حافظ", "حزين", "حزينة", "رومانسي", "حب", "طرب", "قديم", "قديمة", "عبد الحليم"),
        new("أهواك", "عبد الحليم حافظ", "رومانسي", "رومانسية", "حب", "هادي", "قديم", "قديمة", "عبد الحليم"),
        new("زي الهوا", "عبد الحليم حافظ", "حزين", "حزينة", "حب", "رومانسي", "طرب", "قديم", "قديمة", "عبد الحليم"),
        new("كلام الناس", "جورج وسوف", "حزين", "حزينة", "طرب", "طربي", "سوري", "سورية", "سهرة", "جورج وسوف", "سلطان الطرب"),
        new("الهوى سلطان", "جورج وسوف", "رومانسي", "حب", "طرب", "طربي", "سوري", "سورية", "سهرة", "جورج وسوف"),
        new("عندك بحرية", "وديع الصافي", "طرب", "لبناني", "جبل", "حنين", "قديم", "قديمة", "وديع الصافي"),
        new("حبيبي يا نور العين", "عمرو دياب", "فرح", "مبسوط", "رقص", "حديث", "حديثة", "جديد", "عرس", "عمرو دياب"),
        new("تملي معاك", "عمرو دياب", "رومانسي", "رومانسية", "حب", "حديث", "حديثة", "جديد", "عمرو دياب"),
        new("بشرة خير", "حسين الجسمي", "فرح", "مبسوط", "حديث", "حديثة", "جديد", "رقص", "حسين الجسمي"),
        new("بحبك وحشتيني", "حسين الجسمي", "رومانسي", "حب", "شوق", "حديث", "حديثة", "جديد", "حسين الجسمي"),
        new("مش عم تضبط", "ناصيف زيتون", "سوري", "سورية", "حديث", "حديثة", "جديد", "فرح", "رايق", "ناصيف زيتون"),
    ];

    public Task<string> GenerateJsonAsync(string prompt, object schema)
    {
        var (listenerText, offered, offeredBefore) = ReadPrompt(prompt);
        var picks = Pick(listenerText, offered);
        if (picks.Count < OptionsPerReply)
        {
            // Nearly everything has been offered (the page rejects a short list): fill up with songs offered longest ago.
            var skip = offered.TakeLast(Catalogue.Count / 2).Concat(picks.Select(Label)).ToList();
            picks = picks.Concat(Pick(listenerText, skip)).Take(OptionsPerReply).ToList();
        }

        var reply = offeredBefore
            ? "تفضّل كم أغنية تانية، اختار وحدة منها."
            : "هذا وضع تجريبي بقائمة أغانٍ مختارة 🎶 اختار أغنية، ولمحادثة كاملة أضف مفتاح Gemini من الإعدادات.";

        var json = JsonSerializer.Serialize(new
        {
            reply,
            stage = "options",
            options = picks.Select(s => new { title = s.Title, artist = s.Artist })
        });
        return Task.FromResult(json);
    }

    /// <summary>The best-matching songs for the listener's words that haven't been offered yet.</summary>
    public static List<Song> Pick(string listenerText, IReadOnlyCollection<string> offered)
    {
        var text = Normalize(listenerText);
        var candidates = Catalogue.Where(s => !offered.Contains(Label(s))).ToList();
        // A stable rotation so "اقترح غيرها" without new words still moves through the list.
        var rotation = offered.Count;
        return candidates
            .Select((song, index) => (song, score: song.Tags.Count(tag => text.Contains(Normalize(tag), StringComparison.Ordinal)), index))
            .OrderByDescending(x => x.score)
            .ThenBy(x => (x.index + rotation) % Math.Max(candidates.Count, 1))
            .Take(OptionsPerReply)
            .Select(x => x.song)
            .ToList();
    }

    /// <summary>The same "Title – Artist" label the assistant page lists and records as offered.</summary>
    public static string Label(Song song) => $"{song.Title} – {song.Artist}";

    // Reads what the assistant page's prompt (Pages/Assistant.razor, BuildPrompt) carries: the listener's lines
    // and the songs already offered, latest last. Kept tolerant: a changed prompt only makes the picks less targeted.
    private static (string ListenerText, List<string> Offered, bool OfferedBefore) ReadPrompt(string prompt)
    {
        var lines = prompt.Split('\n').Select(l => l.Trim()).ToList();
        var listener = string.Join(" ", lines.Where(l => l.StartsWith("Listener:", StringComparison.Ordinal))
            .TakeLast(3).Select(l => l["Listener:".Length..]));

        const string offeredPrefix = "Already offered (do not offer again):";
        var offeredLine = lines.FirstOrDefault(l => l.StartsWith(offeredPrefix, StringComparison.Ordinal))?[offeredPrefix.Length..].Trim() ?? "";
        var offered = offeredLine == "(none)" || offeredLine.Length == 0
            ? []
            : offeredLine.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();

        return (listener, offered, offered.Count > 0);
    }

    // Folds the spellings people type interchangeably (أ/إ/آ → ا, ة → ه, ى → ي) and drops tashkeel.
    private static string Normalize(string s)
    {
        var chars = s.Where(c => c is < 'ً' or > 'ٟ').Select(c => c switch
        {
            'أ' or 'إ' or 'آ' => 'ا',
            'ة' => 'ه',
            'ى' => 'ي',
            _ => c
        });
        return new string(chars.ToArray()).ToLowerInvariant();
    }
}
