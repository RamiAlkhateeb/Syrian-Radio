using System.Globalization;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using Nxt.UI;

namespace NinarFmPlayer.Shared;

/// <summary>The radio itself: what is tuned in, whether it plays, the sleep timer and the song on air. It lives as long as the
/// app, so it keeps playing on every page; PlayerHost in the layout holds its audio element and starts it.</summary>
public sealed class RadioPlayer(IJSRuntime js, LocalStore store, UsageService usage, SongService songs, NavigationManager nav) : IAsyncDisposable
{
    public const string AudioId = "syrian-radio-audio";
    public const string EmbedId = "syrian-radio-embed";
    public const string CardId = "station-card";

    private const string VolumeKey = "nxt.radio.volume";
    private const string StationKey = "nxt.radio.station";
    private const string FavoritesKey = "nxt.radio.favorites";
    private const string NoiseKey = "nxt.radio.noise";
    private const double BriefNoise = 0.5;

    public sealed record Song(string Title, string? Artwork);
    public sealed record ShareResult(bool Success, string Method);

    private readonly HashSet<string> nativeFailed = [];
    private HashSet<string> favorites = [];
    private IJSObjectReference? module, network;
    private DotNetObjectReference<RadioPlayer>? self;
    private Task? starting;
    private System.Threading.Timer? sleepTimer, songTimer;
    private DateTime sleepEndsAt;
    private string? songFor;
    private int? index = 0;

    public event Action? Changed;

    public static IReadOnlyList<RadioStation> Stations => RadioStations.All;
    public int? CurrentIndex => index;
    public RadioStation? Station => index is { } i ? Stations[i] : null;
    public double Frequency { get; private set; } = Stations[0].Frequency;
    public int Volume { get; private set; } = 80;
    public IReadOnlySet<string> Favorites => favorites;
    /// <summary>The stations with the favourites first: the order of the list, of next and previous, and of swiping.</summary>
    public IReadOnlyList<int> Order => RadioStations.Order(favorites);

    public bool IsPlaying { get; private set; }
    /// <summary>Something was played since the app started, so the other pages show the small player.</summary>
    public bool WasPlayed { get; private set; }
    public bool IsOffline { get; private set; }
    /// <summary>The stream was lost because the network went away: play again when it returns. Any pause or station change clears it.</summary>
    public bool ResumesWhenOnline { get; private set; }
    /// <summary>idle, buffering, live, paused or error; follows the audio element's own events, not the tap.</summary>
    public string Status { get; private set; } = "idle";
    public string StatusText { get; private set; } = "جاهز";
    public bool IsLiveStream => Station?.IsLiveStream ?? true;
    public bool IsOnAir => IsPlaying && Station is { IsLiveStream: true } && Status == "live";
    /// <summary>The live stream gave up after its retries (or the network went away); playing again retries.</summary>
    public bool IsFailed => !IsPlaying && Station is { IsLiveStream: true } && Status == "error";
    public bool ShowsEmbed => Station is { EmbedUrl: not null } st && (!st.IsLiveStream || nativeFailed.Contains(st.Id));
    public bool EmbedFailed { get; private set; }
    /// <summary>The noise of an empty frequency, and for a moment between two stations.</summary>
    public bool HasNoise { get; private set; } = true;

    /// <summary>The song or programme on air, from the stream proxy worker.</summary>
    public Song? NowPlaying { get; private set; }

    /// <summary>The chosen length; 0 is off.</summary>
    public int SleepMinutes { get; private set; }
    public string SleepLeft => SleepTimerText.Minutes(sleepEndsAt - DateTime.UtcNow);

    public Task StartAsync() => starting ??= LoadAsync();

    private async Task LoadAsync()
    {
        try
        {
            if (int.TryParse(await store.GetAsync(VolumeKey), out var saved)) Volume = Math.Clamp(saved, 0, 100);
            HasNoise = await store.GetAsync(NoiseKey) != "off";
            favorites = (await store.GetAsync(FavoritesKey) ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).ToHashSet();
            await songs.LoadAsync();
            self = DotNetObjectReference.Create(this);
            module = await js.InvokeAsync<IJSObjectReference>("import", "./js/radioPlayer.js");
            await module.InvokeVoidAsync("init", AudioId, self);
            await module.InvokeVoidAsync("setVolume", Volume / 100.0);
            // A shared link ("/?station=rozana") counts once, when the app starts: going back to Home doesn't tune again.
            if ((RadioStations.Find(LinkedStation()) ?? RadioStations.Find(await store.GetAsync(StationKey))) is { } wanted) await TuneAsync(wanted.Frequency);
        }
        catch (Exception ex) { Console.WriteLine("Error initializing radio player: " + ex.Message); }

        try
        {
            network = await js.InvokeAsync<IJSObjectReference>("import", "./js/homeChrome.js");
            await network.InvokeVoidAsync("init", self);
        }
        catch (Exception ex) { Console.WriteLine("Error initializing network status: " + ex.Message); }
        Changed?.Invoke();
    }

    private string? LinkedStation() => new Uri(nav.Uri).Query.TrimStart('?').Split('&')
        .Where(part => part.StartsWith("station=", StringComparison.Ordinal)).Select(part => Uri.UnescapeDataString(part[8..])).FirstOrDefault();

    // ----- Home -----

    /// <summary>Home is on screen: its dial can be dragged and its card swiped.</summary>
    public async Task AttachHomeAsync()
    {
        await StartAsync();
        if (module is null) return;
        await module.InvokeVoidAsync("initTuner", "tuner-viewport", "tuner-track", self, TunerScale.BaseMhz, TunerScale.MaxMhz, TunerScale.PxPerMhz);
        await module.InvokeVoidAsync("updateTunerPosition", Frequency);
        await module.InvokeVoidAsync("initSwipe", CardId, self);
        await WatchEmbedAsync();
    }

    public async Task DetachHomeAsync()
    {
        if (module is not null) await module.InvokeVoidAsync("disposeHome");
    }

    private async Task WatchEmbedAsync()
    {
        EmbedFailed = false;
        if (ShowsEmbed && module is not null) await module.InvokeVoidAsync("watchEmbed", EmbedId, self, 8000);
    }

    [JSInvokable]
    public void OnEmbedTimeout()
    {
        EmbedFailed = true;
        Changed?.Invoke();
    }

    // ----- Playing -----

    public async Task ToggleAsync()
    {
        if (module is null || !IsLiveStream) return;
        if (IsPlaying)
        {
            IsPlaying = false;
            ResumesWhenOnline = false;
            SetStatus("paused", "متوقف مؤقتاً");
            await module.InvokeVoidAsync("pause");
            await module.InvokeVoidAsync("stopStatic");
        }
        else
        {
            IsPlaying = WasPlayed = true;
            if (Station is { } st) await LoadStreamAsync(st);
            else await PlayEmptyFrequencyAsync();
        }
        FollowSong();
        Changed?.Invoke();
    }

    /// <summary>Tunes to a station and starts it, also when the radio was off.</summary>
    public async Task PlayAsync(int station)
    {
        if (station == index)
        {
            if (!IsPlaying) await ToggleAsync();
            return;
        }
        if (Stations[station].IsLiveStream) IsPlaying = WasPlayed = true;
        await TuneAsync(Stations[station].Frequency);
    }

    private async Task LoadStreamAsync(RadioStation st)
    {
        nativeFailed.Remove(st.Id);
        SetStatus("buffering", "جارٍ الاتصال...");
        await module!.InvokeVoidAsync("play", st.StreamUrl, st.UseProxy);
    }

    private async Task PlayEmptyFrequencyAsync()
    {
        SetStatus(HasNoise ? "live" : "idle", HasNoise ? "تشويش" : "بين المحطات");
        if (HasNoise) await module!.InvokeVoidAsync("playStatic", Volume / 100.0);
    }

    public async Task SetNoiseAsync(bool on)
    {
        HasNoise = on;
        await store.SetAsync(NoiseKey, on ? "on" : "off");
        if (module is not null && !on) await module.InvokeVoidAsync("stopStatic");
        if (module is not null && IsPlaying && Station is null) await PlayEmptyFrequencyAsync();
        Changed?.Invoke();
    }

    public async Task SetVolumeAsync(int volume)
    {
        Volume = Math.Clamp(volume, 0, 100);
        if (module is not null) await module.InvokeVoidAsync("setVolume", Volume / 100.0);
        await store.SetAsync(VolumeKey, Volume.ToString(CultureInfo.InvariantCulture));
    }

    public async Task ToggleFavoriteAsync(string id)
    {
        if (!favorites.Remove(id)) favorites.Add(id);
        await store.SetAsync(FavoritesKey, string.Join(',', favorites));
        Changed?.Invoke();
    }

    public async Task<ShareResult> ShareAsync(string title, string text, string url) =>
        module is null ? new(false, "none") : await module.InvokeAsync<ShareResult>("shareStation", title, text, url);

    // Lock screen and headphones: only stations that play here, so a website-only one doesn't end the listening.
    [JSInvokable] public Task MediaPlay() => IsPlaying ? Task.CompletedTask : ToggleAsync();
    [JSInvokable] public Task MediaPause()
    {
        ResumesWhenOnline = false;
        return IsPlaying ? ToggleAsync() : Task.CompletedTask;
    }
    [JSInvokable] public Task MediaNext() => StepAsync(1, liveOnly: true);
    [JSInvokable] public Task MediaPrevious() => StepAsync(-1, liveOnly: true);

    [JSInvokable]
    public async Task OnStatusChanged(string status)
    {
        switch (status)
        {
            case "live":
                IsPlaying = WasPlayed = true;
                SetStatus("live", "على الهواء");
                break;
            case "buffering":
                SetStatus("buffering", "جارٍ التحميل...");
                break;
            case "paused":
                IsPlaying = false;
                ResumesWhenOnline = false;
                SetStatus("paused", "متوقف");
                break;
            case "error":
                IsPlaying = false;
                if (IsOffline) ResumesWhenOnline = true;
                SetStatus("error", "انقطع البث");
                if (Station is { EmbedUrl: not null } failed && nativeFailed.Add(failed.Id)) await WatchEmbedAsync();
                break;
        }
        FollowSong();
        Changed?.Invoke();
        await NoteSongAsync();
    }

    private void SetStatus(string status, string text) => (Status, StatusText) = (status, text);

    // ----- Tuning -----

    /// <summary>The next (1) or previous (-1) station. The radio stays on or off as it was.</summary>
    [JSInvokable] public Task Step(int step) => StepAsync(step);

    public Task StepAsync(int step, bool liveOnly = false) =>
        TuneAsync(Stations[RadioStations.Step(Order, index, step, i => !liveOnly || Stations[i].IsLiveStream)].Frequency);

    /// <summary>The dial is dragged: its picture is already where the finger is.</summary>
    [JSInvokable] public Task OnTunerScrolled(double frequency) => TuneAsync(frequency, movesDial: false);

    /// <summary>A tap on the dial: the station by that spot, or the frequency itself.</summary>
    [JSInvokable]
    public Task OnTunerTapped(double frequency) => TuneAsync(RadioStations.Near(frequency, 0.8) is { } near ? Stations[near].Frequency : frequency);

    [JSInvokable]
    public Task OnTunerReleased(double frequency) =>
        RadioStations.Near(frequency) is { } near ? TuneAsync(Stations[near].Frequency) : Task.CompletedTask;

    public async Task TuneAsync(double frequency, bool movesDial = true)
    {
        var next = RadioStations.Near(frequency);
        Frequency = next is { } n ? Stations[n].Frequency : Math.Round(frequency, 1);
        if (index != next)
        {
            index = next;
            await OnStationChangedAsync();
        }
        if (movesDial && module is not null) await module.InvokeVoidAsync("updateTunerPosition", Frequency);
        Changed?.Invoke();
    }

    private async Task OnStationChangedAsync()
    {
        if (module is null) return;
        ResumesWhenOnline = false;
        if (Station is { } st)
        {
            _ = store.SetAsync(StationKey, st.Id);
            if (IsPlaying && st.IsLiveStream)
            {
                // Like turning the dial of a real radio, while the new station loads.
                if (HasNoise) await module.InvokeVoidAsync("playStaticBriefly", Volume / 100.0, BriefNoise);
                else await module.InvokeVoidAsync("stopStatic");
                await LoadStreamAsync(st);
            }
            else await StopAsync();
            await ShowOnLockScreenAsync();
        }
        else
        {
            var wasPlaying = IsPlaying;
            await module.InvokeVoidAsync("pause");
            if (wasPlaying) await PlayEmptyFrequencyAsync();
            else await StopAsync();
        }
        await WatchEmbedAsync();
        FollowSong();
    }

    private async Task StopAsync()
    {
        IsPlaying = false;
        SetStatus("idle", "جاهز");
        await module!.InvokeVoidAsync("stopStatic");
        await module!.InvokeVoidAsync("pause");
    }

    /// <summary>A shortcut of the installed app ("/?station=…") while it is already open.</summary>
    [JSInvokable]
    public async Task LaunchStation(string id)
    {
        if (RadioStations.Find(id) is { } st && st != Station) await TuneAsync(st.Frequency);
        nav.NavigateTo("");
    }

    // ----- Network: resume when a stream dropped because the connection went away (or play was tapped without one) -----

    [JSInvokable]
    public async Task OnNetworkChanged(bool online)
    {
        IsOffline = !online;
        if (IsOffline && (IsPlaying || IsFailed) && Station is { IsLiveStream: true }) ResumesWhenOnline = true;
        if (online && ResumesWhenOnline)
        {
            ResumesWhenOnline = false;
            if (!IsPlaying && Station is { IsLiveStream: true }) await ToggleAsync();
        }
        Changed?.Invoke();
    }

    // ----- Sleep timer -----

    /// <summary>Stops the radio after this many minutes; 0 switches the timer off.</summary>
    public void SetSleepTimer(int minutes)
    {
        SleepMinutes = minutes;
        sleepTimer?.Dispose();
        sleepTimer = null;
        if (SleepMinutes > 0)
        {
            sleepEndsAt = DateTime.UtcNow.AddMinutes(SleepMinutes);
            // Wakes up each time the shown minute changes, and at the end.
            sleepTimer = new System.Threading.Timer(me => _ = OnSleepTickAsync(me!));
            sleepTimer.Change(SleepTimerText.UntilNextMinute(sleepEndsAt - DateTime.UtcNow), System.Threading.Timeout.InfiniteTimeSpan);
        }
        Changed?.Invoke();
    }

    private async Task OnSleepTickAsync(object timer)
    {
        if (timer != sleepTimer) return;   // changed or switched off while this tick was on its way
        var left = sleepEndsAt - DateTime.UtcNow;
        if (left > TimeSpan.Zero) sleepTimer.Change(SleepTimerText.UntilNextMinute(left), System.Threading.Timeout.InfiniteTimeSpan);
        else
        {
            SleepMinutes = 0;
            ResumesWhenOnline = false;
            if (IsPlaying) await ToggleAsync();
        }
        Changed?.Invoke();
    }

    // ----- The song on air -----

    // Asks for the station's song while it plays; stops (and forgets it) on pause, error or station change.
    private void FollowSong()
    {
        usage.Listen(IsOnAir ? Station!.Id : null);
        var want = IsPlaying && Station is { IsLiveStream: true, HasNowPlaying: true } st ? st.Id : null;
        if (want == songFor) return;

        songTimer?.Dispose();
        songTimer = null;
        songFor = want;
        if (NowPlaying is not null)
        {
            NowPlaying = null;
            _ = ShowOnLockScreenAsync();
        }
        if (want is not null) songTimer = new System.Threading.Timer(_ => _ = AskForSongAsync(want), null, TimeSpan.Zero, TimeSpan.FromSeconds(30));
    }

    private async Task AskForSongAsync(string station)
    {
        if (module is null || songFor != station) return;
        Song? song = null;
        try { song = await module.InvokeAsync<Song?>("fetchNowPlaying", station); } catch (JSException) { }
        if (songFor != station) return;
        if (song == NowPlaying) return;

        NowPlaying = song;
        await NoteSongAsync();
        await ShowOnLockScreenAsync();
        Changed?.Invoke();
    }

    // Its name can arrive before the sound does, so this is asked again once the station is live. A song is noted once.
    private Task NoteSongAsync() => IsOnAir && NowPlaying is { } song ? songs.HeardAsync(song.Title, Station!.Id) : Task.CompletedTask;

    // The song as the title and the station as the artist when known.
    private async Task ShowOnLockScreenAsync()
    {
        if (module is null || Station is not { } st) return;
        try { await module.InvokeVoidAsync("setMediaSession", NowPlaying?.Title ?? st.Name, NowPlaying is null ? "راديو سوريا" : st.Name, NowPlaying?.Artwork ?? st.Logo, self); }
        catch (JSException) { }
    }

    public async ValueTask DisposeAsync()
    {
        sleepTimer?.Dispose();
        songTimer?.Dispose();
        if (network is not null) await network.DisposeAsync();
        if (module is not null) await module.DisposeAsync();
        self?.Dispose();
    }
}
