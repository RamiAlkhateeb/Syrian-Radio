using Microsoft.JSInterop;
using Nxt.UI;

namespace NinarFmPlayer.Shared;

/// <summary>Keeps the songs heard on this device only.</summary>
public sealed class SongService(LocalStore store)
{
    private const string StorageKey = "nxt.radio.songs";

    public SongLog Log { get; private set; } = new();
    public event Action? Changed;

    public async Task LoadAsync() => Log = SongLog.Read(await store.GetAsync(StorageKey));

    public Task HeardAsync(string title, string station) => ChangeAsync(log => log.Hear(title, station, DateTime.Now));
    public Task ToggleSavedAsync(HeardSong song) => ChangeAsync(log => { log.ToggleSaved(song.Title, song.Station); return true; });
    public Task ClearAsync() => ChangeAsync(log => { log.Clear(); return true; });

    private async Task ChangeAsync(Func<SongLog, bool> change)
    {
        try
        {
            // Read again first: the app may be open in another tab too.
            await LoadAsync();
            if (!change(Log)) return;
            await store.SetAsync(StorageKey, Log.Write());
        }
        catch (JSException) { /* storage is full or blocked: the list stays for this visit */ }
        Changed?.Invoke();
    }
}
