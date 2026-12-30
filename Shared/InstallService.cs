using Microsoft.JSInterop;
using Nxt.UI;

namespace NinarFmPlayer.Shared;

/// <summary>Putting the app on the Home Screen: how it is done in this browser (nxt-install.js), and whether Home offers it.</summary>
public sealed class InstallService(IJSRuntime js, LocalStore store) : IDisposable
{
    private const string OfferKey = "nxt.radio.install";
    // Set by the popup this offer replaced: whoever saw it isn't new.
    private const string OldPopupKey = "syrian-radio-ios-onboarding-seen";

    /// <summary>What nxt-install.js knows about this browser.</summary>
    public sealed record Where(string Place, bool Ios, bool Phone, bool Mirrored, bool Known);

    private DotNetObjectReference<InstallService>? self;
    private Task? loading;
    private Where where = new("none", false, false, false, false);
    private InstallOffer? offer;

    public event Action? Changed;

    /// <summary>The place to explain. Off an iPhone it is the newest Safari: the guide is about the iPhone.</summary>
    public string Place => where.Ios ? where.Place : "safari";
    public bool IsMirrored => where.Mirrored;
    /// <summary>This browser has an install question of its own (Chrome and Edge).</summary>
    public bool CanAsk => where.Place == "button";

    public bool IsOffered(bool hasListened) =>
        where.Ios && where.Place is not ("app" or "installed" or "none") && offer?.IsDue(UsageService.Today, hasListened) == true;

    public Task LoadAsync() => loading ??= ReadAsync();

    private async Task ReadAsync()
    {
        try
        {
            offer = InstallOffer.Read(await store.GetAsync(OfferKey));
            if (offer is null)
            {
                var isKnown = await store.GetAsync(OldPopupKey) is not null;
                offer = new(UsageService.Today.AddDays(isKnown ? -1 : 0));
                await store.SetAsync(OfferKey, offer.Write());
            }
            self = DotNetObjectReference.Create(this);
            where = await js.InvokeAsync<Where>("nxtInstall.watch", self);
        }
        catch (JSException ex) { Console.WriteLine("Install offer is off: " + ex.Message); }
        Changed?.Invoke();
    }

    [JSInvokable]
    public void Refresh(Where now)
    {
        where = now;
        Changed?.Invoke();
    }

    public async Task RefuseAsync()
    {
        if (offer is null) return;
        offer = offer.Refuse(UsageService.Today);
        Changed?.Invoke();
        await store.SetAsync(OfferKey, offer.Write());
    }

    /// <summary>Asks the browser's own question. Call it straight from a tap.</summary>
    public async Task AskAsync() => await js.InvokeAsync<string>("nxtInstall.ask");

    public void Dispose() => self?.Dispose();
}
