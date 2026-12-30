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
- `Shared/TunerScale.razor`, `Shared/StationsSheet.razor`, `Shared/ShareToast.razor`: the home page's FM tuner ruler, station sheet and share toast (markup only; the state is in `RadioPlayer`).
- `Pages/Assistant.razor`: AI song assistant (up to two short questions, then a list of songs to tap, then a YouTube link for the chosen one).
- `Shared/RadioPlayer.cs`: the radio itself (station, playback, sleep timer, song on air). It lives as long as the app; `Shared/PlayerHost.razor` in the layout holds the audio element and shows the small player on every page but Home. `Pages/Index.razor` only shows it.
- `Shared/SongService.cs`, `Shared/SongLog.cs`, `Pages/Songs.razor`: the songs heard, from `/now-playing`, only on the device.
- `Shared/UsageService.cs`, `Shared/UsageLog.cs`: time in the app and per station, kept in localStorage; `UsageRing` and `UsagePanel` show it. `Shared/InstallService.cs`, `Shared/InstallOffer.cs`, `Shared/InstallSteps.razor`: the iPhone install guide (`/install`, and a card on Home that comes after someone listened, twice at most). Its film is `wwwroot/install/iphone.mp4`; the second each step starts at is in `InstallSteps.razor`. `Shared/ProfileService.cs` and `Pages/Me.razor`: the listener's name and picture, also only on the device.
- `Shared/RadioStations.cs`: the station list shared by the player and the assistant.
- `Shared/DemoAssistant.cs`: the assistant's keyless demo mode (registered in `Program.cs` as Nxt.UI's `IAiFallback`).
- `wwwroot/js/radioPlayer.js`: native audio (incl. HLS via hls.js), auto-reconnect, Media Session, tuner, now-playing lookup.
- `wwwroot/js/homeChrome.js`: online/offline status, for `RadioPlayer`.
- `wwwroot/js/launch.js`: station shortcuts opened while the installed app is already running.
- `wwwroot/service-worker.published.js`: offline support. It precaches the app shell from the build's asset list and never touches the audio streams. `wwwroot/manifest.webmanifest` holds the install metadata (shortcuts, screenshots, categories).
- `wwwroot/css/app.css`: visual styling, including the type scale (`--fs-*`, `--fw-*`).
- `wwwroot/fonts/ibm-plex-sans-arabic/`: the app typeface, IBM Plex Sans Arabic (self-hosted, SIL Open Font License; see `OFL.txt`).
- `wwwroot/thmanyah-font-license-en.pdf`, `wwwroot/ترخيص خط ثمانية.pdf`: the Thmanyah font's licence (English, Arabic), kept from when the app used that font.
- `lib/Nxt.UI`: shared UI library (git submodule).
- `tests/NinarFmPlayer.Tests`: unit tests (station list, demo assistant). `worker/test`: tests for the stream proxy worker.
- `scripts/check-streams.mjs`: asks every live stream and the deployed worker for a few bytes; run daily by CI.

## Stream sources

- Ninar FM's origin is HTTP-only, so HTTPS deployments play it through the Cloudflare Worker in `worker/`.
- The same Worker answers `/now-playing?station=ninar|sham|rozana` with the current song (ICY stream metadata for Ninar and Sham, radio.co's status API for Rozana). The app hides the line when there is no title. Any other path returns 404, so only `/` opens the audio stream.
- Rozana FM (radio.co) and Sham FM (Shoutcast over HTTPS) play directly.
- Radio Damascus plays its own Icecast stream (`stream.damasradio.fm/radio`, as listed on radio-browser.info); the old ORTAS HLS stream answers 404. The server caps its listeners and answers 403 when full, and then the app falls back to the station's website.
- Radio Syria (syria.tv) plays the HLS stream its own radio page uses (`stream1.syria.fm/…/playlist.m3u8`). Browsers without native HLS load a pinned hls.js from jsDelivr, checked against its integrity hash.
- If a native stream keeps failing, stations with an `EmbedUrl` show their own website inside the app instead.

## Tests and CI

```bash
dotnet test tests/NinarFmPlayer.Tests   # station list and demo assistant
cd worker && npm test                   # stream proxy worker (Node 20+, no dependencies)
node scripts/check-streams.mjs          # live check of every stream (needs network)
```

- `.github/workflows/ci.yml` builds the app and runs both test suites on every pull request.
- `.github/workflows/deploy.yml` runs the same checks on `main`, then deploys the app to Cloudflare Pages and the Worker with `wrangler deploy`. The `CLOUDFLARE_API_TOKEN` secret needs both "Cloudflare Pages: Edit" and "Workers Scripts: Edit".
- `.github/workflows/stream-check.yml` runs the stream check every day; a red run means a station stopped answering or the Worker is out of date.

## License

MIT, see `LICENSE`. Fonts and station logos keep their own licences and owners.
