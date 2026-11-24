# Syrian Radio Player

A Blazor WebAssembly radio for Syrian stations: Ninar FM, Sham FM, Radio Damascus, Rozana FM and Radio Syria.
It has an FM-style tuner, live playback, favorites, a sleep timer, lock-screen controls and an AI assistant that chats about what you feel like hearing, offers a few songs to pick from, and links your pick on YouTube.

## Run locally

Prerequisite: install the .NET 10 SDK.

```powershell
dotnet restore
dotnet run
```

Open the `https://localhost:<port>` address printed by the command. Stop the server with `Ctrl+C`.

## Project structure

- `Pages/Index.razor`: the radio home: station cards, a now-playing bar, and a full player sheet (FM tuner, controls, sleep timer, embedded station pages).
- `Pages/Assistant.razor`: AI song assistant (up to two short questions, then a list of songs to tap, then a YouTube link for the chosen one).
- `Shared/RadioStations.cs`: the station list shared by the player and the assistant.
- `wwwroot/js/radioPlayer.js`: native audio (incl. HLS via hls.js), auto-reconnect, Media Session, tuner, now-playing lookup.
- `wwwroot/js/homeChrome.js`: sticky header, online/offline status, and shortcut launches from the installed app.
- `wwwroot/service-worker.published.js`: offline support. It precaches the app shell from the build's asset list and never touches the audio streams. `wwwroot/manifest.webmanifest` holds the install metadata (shortcuts, screenshots, categories).
- `wwwroot/js/gestures.js`: swipe the now-playing bar up to open the player, drag the player down to close it, swipe its artwork to change station.
- `wwwroot/css/app.css`: visual styling, including the type scale (`--fs-*`, `--fw-*`).
- `wwwroot/fonts/ibm-plex-sans-arabic/`: the app typeface, IBM Plex Sans Arabic (self-hosted, SIL Open Font License; see `OFL.txt`).
- `lib/Nxt.UI`: shared UI library (git submodule).

## Stream sources

- Ninar FM's origin is HTTP-only, so HTTPS deployments play it through the Cloudflare Worker in `worker/`.
- The same Worker answers `/now-playing?station=ninar|sham|rozana` with the current song (ICY stream metadata for Ninar and Sham, radio.co's status API for Rozana). The app hides the line when there is no title. The Worker is deployed by hand: `cd worker && npx wrangler deploy`.
- Rozana FM (radio.co) and Sham FM (Shoutcast over HTTPS) play directly.
- Radio Damascus is an HLS stream (`.m3u8`); browsers without native HLS load hls.js from jsDelivr on demand.
- If a native stream keeps failing, stations with an `EmbedUrl` show their own website inside the app instead.
- Radio Syria (syria.tv) has no usable stream or embeddable page, so it opens the official site.
