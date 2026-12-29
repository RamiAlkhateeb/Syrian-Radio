using Nxt.UI;

namespace NinarFmPlayer.Shared;

/// <summary>The listener's own name and picture, for the button at the top. They are kept on this device only.</summary>
public sealed class ProfileService(LocalStore store)
{
    private const string NameKey = "nxt.radio.name";
    private const string PhotoKey = "nxt.radio.photo";

    public string Name { get; private set; } = "";
    /// <summary>A small picture as a data address; empty without one.</summary>
    public string Photo { get; private set; } = "";

    public async Task LoadAsync()
    {
        Name = await store.GetAsync(NameKey) ?? "";
        Photo = await store.GetAsync(PhotoKey) ?? "";
    }

    public Task SetNameAsync(string name) => SaveAsync(NameKey, Name = name.Trim());
    public Task SetPhotoAsync(string photo) => SaveAsync(PhotoKey, Photo = photo);

    private Task SaveAsync(string key, string value) => value == "" ? store.RemoveAsync(key) : store.SetAsync(key, value);
}
