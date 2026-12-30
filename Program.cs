using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using NinarFmPlayer;
using Nxt.UI;
using Nxt.UI.Ai;
using NinarFmPlayer.Shared;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

builder.Services.AddScoped(_ => new HttpClient { BaseAddress = new Uri(builder.HostEnvironment.BaseAddress) });
// Arabic-only app: Nxt.UI falls back to FixedLocale(Arabic) when no locale is registered.
builder.Services.AddNxtUi(o =>
{
    o.App = NxtAppId.Radio;
    o.LogoUrl = "img/logo.png?v=20261224";
    o.Description = new() { ["ar"] = "دليل بسيط للاستماع إلى محطات الراديو السورية من مكان واحد." };
});
// Without a Gemini key the assistant still works, from a hand-picked song list (no network, no cost).
builder.Services.AddScoped<IAiFallback, DemoAssistant>();

builder.Services.AddScoped<UsageService>();
builder.Services.AddScoped<ProfileService>();
builder.Services.AddScoped<InstallService>();
builder.Services.AddScoped<SongService>();
builder.Services.AddScoped<RadioPlayer>();

await builder.Build().RunAsync();
