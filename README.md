# Syrian Radio Player

A Blazor WebAssembly radio for Syrian stations: Ninar FM, Sham FM, Radio Damascus, Rozana FM and Radio Syria.
It has an FM-style tuner, live playback, favorites, a sleep timer, lock-screen controls and an AI assistant that chats about what you feel like hearing, offers a few songs to pick from, and links your pick on YouTube.
Without a Gemini key the assistant runs as a demo from a hand-picked song list (`Shared/DemoAssistant.cs`); add a key in Settings for the full chat.

## Run locally

Prerequisite: install the .NET 10 SDK.

```powershell
dotnet restore
dotnet run
```

Open the `https://localhost:<port>` address printed by the command. Stop the server with `Ctrl+C`.

## Project structure

- `Pages/Index.razor`: the radio home: one receiver card (frequency, now playing, toolbar, FM tuner, controls, volume, sleep timer, embedded station pages) and the «محطات الراديو» sheet with favourites.
- `Pages/Assistant.razor`: AI song assistant (up to two short questions, then a list of songs to tap, then a YouTube link for the chosen one).
- `Shared/RadioStations.cs`: the station list shared by the player and the assistant.
- `Shared/DemoAssistant.cs`: the assistant's keyless demo mode (registered in `Program.cs` as Nxt.UI's `IAiFallback`).
- `wwwroot/js/radioPlayer.js`: native audio (incl. HLS via hls.js), auto-reconnect, Media Session, tuner, now-playing lookup.
- `wwwroot/js/homeChrome.js`: online/offline status on the home page.
- `wwwroot/js/launch.js`: station shortcuts opened while the installed app is already running.
- `wwwroot/service-worker.published.js`: offline support. It precaches the app shell from the build's asset list and never touches the audio streams. `wwwroot/manifest.webmanifest` holds the install metadata (shortcuts, screenshots, categories).
- `wwwroot/css/app.css`: visual styling, including the type scale (`--fs-*`, `--fw-*`).
- `wwwroot/fonts/ibm-plex-sans-arabic/`: the app typeface, IBM Plex Sans Arabic (self-hosted, SIL Open Font License; see `OFL.txt`).
- `lib/Nxt.UI`: shared UI library (git submodule).
- `tests/NinarFmPlayer.Tests`: unit tests (station list, demo assistant). `worker/test`: tests for the stream proxy worker.
- `scripts/check-streams.mjs`: asks every live stream and the deployed worker for a few bytes; run daily by CI.

## Stream sources

- Ninar FM's origin is HTTP-only, so HTTPS deployments play it through the Cloudflare Worker in `worker/`.
- The same Worker answers `/now-playing?station=ninar|sham|rozana` with the current song (ICY stream metadata for Ninar and Sham, radio.co's status API for Rozana). The app hides the line when there is no title. Any other path returns 404, so only `/` opens the audio stream.
- Rozana FM (radio.co) and Sham FM (Shoutcast over HTTPS) play directly.
- Radio Damascus: its old ORTAS HLS stream now answers 404, so it opens its own website inside the app until a working stream is found. HLS streams still work: browsers without native HLS load a pinned hls.js from jsDelivr, checked against its integrity hash.
- If a native stream keeps failing, stations with an `EmbedUrl` show their own website inside the app instead.
- Radio Syria (syria.tv) has no usable stream or embeddable page, so it opens the official site.

## Tests and CI

```bash
dotnet test tests/NinarFmPlayer.Tests   # station list and demo assistant
cd worker && npm test                   # stream proxy worker (Node 20+, no dependencies)
node scripts/check-streams.mjs          # live check of every stream (needs network)
```

- `.github/workflows/ci.yml` builds the app and runs both test suites on every pull request.
- `.github/workflows/deploy.yml` runs the same checks on `main`, then deploys the app to Cloudflare Pages and the Worker with `wrangler deploy`. The `CLOUDFLARE_API_TOKEN` secret needs both "Cloudflare Pages: Edit" and "Workers Scripts: Edit".
- `.github/workflows/stream-check.yml` runs the stream check every day; a red run means a station stopped answering or the Worker is out of date.
