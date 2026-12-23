// Checks that every live station in Shared/RadioStations.cs still answers with audio, and that the deployed
// stream proxy worker serves /now-playing as JSON. Run by .github/workflows/stream-check.yml; locally:
//   node scripts/check-streams.mjs
// Exits non-zero when something is down, so the scheduled run turns red and GitHub emails the repo owner.
import { readFile } from "node:fs/promises";

const root = new URL("../", import.meta.url);
const source = await readFile(new URL("Shared/RadioStations.cs", root), "utf8");
const config = await readFile(new URL("wwwroot/config.js", root), "utf8");
const proxy = (config.match(/NINAR_FM_PROXY_URL\s*=\s*"([^"]*)"/)?.[1] || "").replace(/\/+$/, "");

// Each `new RadioStation(...)` block: string literals in order are Id, Name, ShortLabel, DialFrequency, DialUnit,
// Dial, Description, Logo, Href, StreamUrl; the first two booleans are UseProxy and IsLiveStream.
const stations = [...source.matchAll(/new RadioStation\(([\s\S]*?)\)(?:,|\s*\])/g)].map(([, body]) => {
    const code = body.replace(/^\s*\/\/.*$/gm, "");
    const strings = [...code.matchAll(/"((?:[^"\\]|\\.)*)"/g)].map((m) => m[1]);
    const bools = [...code.matchAll(/\b(true|false)\b/g)].map((m) => m[1] === "true");
    return { id: strings[0], stream: strings[9], useProxy: bools[0], live: bools[1] };
});

if (stations.length === 0 || stations.some((s) => !s.id)) {
    console.error("Could not read the station list from Shared/RadioStations.cs");
    process.exit(2);
}

// fetch() only says "fetch failed"; the reason (DNS, TLS, refused, bad HTTP) is in the cause.
const describe = (err) => {
    const cause = err.cause;
    return cause ? `${err.message} (${[cause.code, cause.message].filter(Boolean).join(": ")})` : err.message;
};

// Reads the first bytes only, then hangs up: enough to know the server sends audio.
async function probe(url) {
    const controller = new AbortController();
    const timer = setTimeout(() => controller.abort(), 15000);
    try {
        const res = await fetch(url, { signal: controller.signal, headers: { "User-Agent": "syrian-radio-stream-check" } });
        const type = res.headers.get("content-type") || "";
        let bytes = 0;
        if (res.body) {
            const reader = res.body.getReader();
            const { value } = await reader.read();
            bytes = value?.length ?? 0;
            await reader.cancel().catch(() => {});
        }
        const playlist = /mpegurl/i.test(type) || /\.m3u8(\?|$)/i.test(url);
        const ok = res.ok && bytes > 0 && (/^audio\//i.test(type) || /octet-stream/i.test(type) || playlist);
        return { ok, detail: `${res.status} ${type || "(no content-type)"}, ${bytes} bytes` };
    } catch (err) {
        return { ok: false, detail: err.name === "AbortError" ? "timed out after 15 s" : describe(err) };
    } finally {
        clearTimeout(timer);
    }
}

let failures = 0;
const report = (ok, label, detail) => {
    console.log(`${ok ? "OK  " : "FAIL"} ${label}: ${detail}`);
    if (!ok) failures++;
};

for (const s of stations) {
    if (!s.live) {
        console.log(`--   ${s.id}: website only, no stream to check`);
        continue;
    }
    if (s.useProxy) {
        if (!proxy) { report(false, `${s.id} (via proxy)`, "NINAR_FM_PROXY_URL is empty in wwwroot/config.js"); continue; }
        const viaProxy = await probe(proxy + "/");
        report(viaProxy.ok, `${s.id} (via proxy)`, viaProxy.detail);
    } else {
        const direct = await probe(s.stream);
        report(direct.ok, s.id, `${s.stream} → ${direct.detail}`);
    }
}

// The app shows the song title from here; a stale worker answers this path with audio instead.
if (proxy) {
    try {
        const res = await fetch(`${proxy}/now-playing?station=ninar`, { signal: AbortSignal.timeout(15000) });
        const type = res.headers.get("content-type") || "";
        const isJson = res.ok && type.includes("application/json");
        if (isJson) {
            const data = await res.json();
            report(true, "worker /now-playing", `JSON, title: ${data.title ?? "(none right now)"}`);
        } else {
            await res.body?.cancel();
            report(false, "worker /now-playing", `${res.status} ${type}: not JSON, so the deployed worker is out of date`);
        }
    } catch (err) {
        report(false, "worker /now-playing", describe(err));
    }
}

if (failures) {
    console.error(`\n${failures} check(s) failed.`);
    process.exit(1);
}
console.log("\nAll streams answered.");
