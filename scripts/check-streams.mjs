// Checks that every live station in Shared/RadioStations.cs still answers with audio, and that the deployed
// stream proxy worker serves /now-playing as JSON. Run by .github/workflows/stream-check.yml; locally:
//   node scripts/check-streams.mjs
// Exits non-zero when something is down, so the scheduled run turns red and GitHub emails the repo owner.
import { X509Certificate } from "node:crypto";
import { readFile } from "node:fs/promises";
import https from "node:https";
import tls from "node:tls";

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

const judge = (url, status, type, bytes) => {
    const playlist = /mpegurl/i.test(type) || /\.m3u8(\?|$)/i.test(url);
    const ok = status >= 200 && status < 300 && bytes > 0 && (/^audio\//i.test(type) || /octet-stream/i.test(type) || playlist);
    return { ok, detail: `${status} ${type || "(no content-type)"}, ${bytes} bytes` };
};

const headers = { "User-Agent": "syrian-radio-stream-check" };

// Reads the first bytes only, then hangs up: enough to know the server sends audio.
async function probe(url) {
    const signal = AbortSignal.timeout(15000);
    try {
        const res = await fetch(url, { signal, headers });
        let bytes = 0;
        if (res.body) {
            const reader = res.body.getReader();
            const { value } = await reader.read();
            bytes = value?.length ?? 0;
            await reader.cancel().catch(() => {});
        }
        return judge(url, res.status, res.headers.get("content-type") || "", bytes);
    } catch (err) {
        try {
            if (err.cause?.code === "UNABLE_TO_VERIFY_LEAF_SIGNATURE") return await probeIncompleteChain(url, signal);
        } catch (retryErr) {
            err = retryErr;
        }
        return { ok: false, detail: signal.aborted ? "timed out after 15 s" : describe(err) };
    }
}

// Some servers (Sham FM's) send their certificate without the intermediate that links it to a trusted root. Browsers
// download the missing one from the address inside the certificate, so the station plays; Node doesn't. Do the same here.
async function probeIncompleteChain(url, signal) {
    const ca = [...(tls.getCACertificates?.("default") ?? tls.rootCertificates), ...(await missingIntermediates(url, signal))];
    return new Promise((resolve, reject) => {
        const req = https.get(url, { ca, signal, headers }, (res) => {
            res.once("data", (chunk) => {
                resolve(judge(url, res.statusCode, res.headers["content-type"] || "", chunk.length));
                req.destroy();
            });
            res.once("end", () => resolve(judge(url, res.statusCode, res.headers["content-type"] || "", 0)));
        });
        req.on("error", reject);
    });
}

async function missingIntermediates(url, signal) {
    const { hostname, port } = new URL(url);
    // Unverified, but only to read which certificate the server has; the request above verifies the full chain.
    let cert = await new Promise((resolve, reject) => {
        const socket = tls.connect({ host: hostname, port: port || 443, servername: hostname, rejectUnauthorized: false, signal }, () => {
            resolve(socket.getPeerX509Certificate());
            socket.destroy();
        });
        socket.on("error", reject);
    });

    const found = [];
    for (let hops = 0; hops < 3; hops++) {
        const issuerUrl = cert.infoAccess?.match(/^CA Issuers - URI:(\S+)$/m)?.[1];
        if (!issuerUrl) break;
        const res = await fetch(issuerUrl, { signal, headers });
        if (!res.ok) throw new Error(`the missing certificate at ${issuerUrl} answered ${res.status}`);
        cert = new X509Certificate(Buffer.from(await res.arrayBuffer()));
        // Never add a root: it would then be trusted. The chain has to end at one this machine already trusts.
        if (cert.checkIssued(cert)) break;
        found.push(cert.toString());
    }
    return found;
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
