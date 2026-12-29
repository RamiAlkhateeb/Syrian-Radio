using Microsoft.JSInterop;
using Nxt.UI;

namespace NinarFmPlayer.Shared;

/// <summary>Measures how long the app is on screen and how long each station plays. MainLayout starts it.</summary>
public sealed class UsageService(LocalStore store, IJSRuntime js) : IDisposable
{
    private const string StorageKey = "nxt.radio.usage";
    private static readonly TimeSpan Every = TimeSpan.FromSeconds(10);
    // Browsers slow timers of hidden pages down to one a minute. A longer gap means the device slept, so it doesn't count.
    private const double LongestGap = 90;

    private readonly Dictionary<string, double> heard = [];
    private IJSObjectReference? module;
    private System.Threading.Timer? timer;
    private string? station;
    private DateTime since;
    private bool busy;

    public UsageLog Log { get; private set; } = new();
    public event Action? Changed;

    public static DateOnly Today => DateOnly.FromDateTime(DateTime.Now);

    public async Task StartAsync()
    {
        if (timer is not null) return;
        Log = UsageLog.Read(await store.GetAsync(StorageKey));
        module = await js.InvokeAsync<IJSObjectReference>("import", "./js/usage.js");
        timer = new System.Threading.Timer(_ => _ = SaveAsync(), null, Every, Every);
        Changed?.Invoke();
    }

    /// <summary>The station that can be heard right now; null for none.</summary>
    public void Listen(string? stationId)
    {
        if (stationId == station) return;
        Count();
        station = stationId;
    }

    public async Task ClearAsync()
    {
        heard.Clear();
        since = DateTime.UtcNow;
        Log = new();
        await store.RemoveAsync(StorageKey);
        Changed?.Invoke();
    }

    private void Count()
    {
        var now = DateTime.UtcNow;
        if (station is not null) heard[station] = heard.GetValueOrDefault(station) + Math.Clamp((now - since).TotalSeconds, 0, LongestGap);
        since = now;
    }

    private async Task SaveAsync()
    {
        if (busy || module is null) return;
        busy = true;
        try
        {
            Count();
            var app = await module.InvokeAsync<double>("takeSecondsOnScreen");
            if (app <= 0 && heard.Count == 0) return;
            // Read again first: the app may be open in another tab too.
            var log = UsageLog.Read(await store.GetAsync(StorageKey));
            log.Add(Today, app, heard);
            heard.Clear();
            Log = log;
            await store.SetAsync(StorageKey, log.Write());
            Changed?.Invoke();
        }
        catch (JSException) { /* storage is full or blocked: the numbers stay for this visit */ }
        finally { busy = false; }
    }

    public void Dispose() => timer?.Dispose();
}
