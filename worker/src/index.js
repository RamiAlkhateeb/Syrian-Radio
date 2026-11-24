const STREAM_URL = "http://ninarfm.grtvstream.com:8896/";

// Stations whose "now playing" title this worker can look up (an allow-list, so it is not an open proxy).
const NOW_PLAYING = {
    ninar: { icy: STREAM_URL },
    sham: { icy: "https://radioshamfm.grtvstream.com:8400/stream" },
    rozana: { radioco: "sea7ed1c60" }
};

const corsHeaders = {
    "Access-Control-Allow-Origin": "*",
    "Access-Control-Allow-Methods": "GET, HEAD, OPTIONS",
    "Access-Control-Max-Age": "86400",
    "Cache-Control": "no-store"
};

export default {
    async fetch(request, env, ctx) {
        if (request.method === "OPTIONS") {
            return new Response(null, { headers: corsHeaders });
        }

        if (request.method !== "GET" && request.method !== "HEAD") {
            return new Response("Method not allowed", {
                status: 405,
                headers: { ...corsHeaders, Allow: "GET, HEAD, OPTIONS" }
            });
        }

        const url = new URL(request.url);
        if (url.pathname === "/now-playing") {
            return nowPlaying(url.searchParams.get("station"), ctx);
        }

        // Audio only on "/": any other path would otherwise open (and waste) an upstream stream.
        if (url.pathname !== "/") {
            return new Response("Not found", { status: 404, headers: corsHeaders });
        }

        const headers = new Headers();
        const range = request.headers.get("Range");
        if (range) headers.set("Range", range);

        const upstream = await fetch(STREAM_URL, {
            method: request.method,
            headers,
            cf: { cacheTtl: 0, cacheEverything: false }
        });

        const responseHeaders = new Headers(upstream.headers);
        for (const [name, value] of Object.entries(corsHeaders)) {
            responseHeaders.set(name, value);
        }

        return new Response(upstream.body, {
            status: upstream.status,
            statusText: upstream.statusText,
            headers: responseHeaders
        });
    }
};

// GET /now-playing?station=ninar → {"title": "...", "artwork": "..."|null}, cached for 15 s.
async function nowPlaying(stationId, ctx) {
    const source = NOW_PLAYING[stationId];
    if (!source) return json({ error: "unknown station" }, 404);

    const cache = caches.default;
    const cacheKey = new Request(`https://now-playing.cache/${stationId}`);
    const cached = await cache.match(cacheKey);
    if (cached) return cached;

    let result = { title: null, artwork: null };
    try {
        result = source.icy ? await readIcyTitle(source.icy) : await readRadioCo(source.radioco);
    } catch {
        // Upstream down or no metadata: the app simply hides the line.
    }

    const response = json(result, 200, 15);
    ctx.waitUntil(cache.put(cacheKey, response.clone()));
    return response;
}

// Icecast/Shoutcast: ask for in-band metadata and read the first block ("StreamTitle='Artist - Title';").
async function readIcyTitle(streamUrl) {
    const controller = new AbortController();
    const timer = setTimeout(() => controller.abort(), 6000);
    try {
        const res = await fetch(streamUrl, { headers: { "Icy-MetaData": "1" }, signal: controller.signal });
        const metaInt = parseInt(res.headers.get("icy-metaint") ?? "", 10);
        if (!res.ok || !res.body || !(metaInt > 0)) return { title: null, artwork: null };

        const reader = res.body.getReader();
        const buffer = new Uint8Array(metaInt + 1 + 255 * 16);
        let filled = 0;
        const readUntil = async (target) => {
            while (filled < target) {
                const { done, value } = await reader.read();
                if (done) return false;
                const take = Math.min(value.length, buffer.length - filled);
                buffer.set(value.subarray(0, take), filled);
                filled += take;
            }
            return true;
        };

        if (!(await readUntil(metaInt + 1))) return { title: null, artwork: null };
        const metaLength = buffer[metaInt] * 16;
        await readUntil(metaInt + 1 + metaLength);
        reader.cancel().catch(() => {});

        const meta = decode(buffer.subarray(metaInt + 1, Math.min(filled, metaInt + 1 + metaLength)));
        const match = /StreamTitle='(.*?)';/s.exec(meta);
        return { title: clean(match?.[1]), artwork: null };
    } finally {
        clearTimeout(timer);
        controller.abort();
    }
}

// radio.co's public status API (the one its own web players use).
async function readRadioCo(stationId) {
    const res = await fetch(`https://public.radio.co/stations/${stationId}/status`, { headers: { Accept: "application/json" } });
    if (!res.ok) return { title: null, artwork: null };
    const data = await res.json();
    const track = data?.current_track ?? {};
    return { title: clean(track.title), artwork: track.artwork_url_large || track.artwork_url || null };
}

// Arabic stations often send Windows-1256 rather than UTF-8 in ICY metadata.
function decode(bytes) {
    try {
        return new TextDecoder("utf-8", { fatal: true }).decode(bytes);
    } catch {
        try { return new TextDecoder("windows-1256").decode(bytes); } catch { return new TextDecoder().decode(bytes); }
    }
}

function clean(title) {
    const t = (title ?? "").replace(/\0/g, "").trim();
    return t && t !== "-" ? t.slice(0, 200) : null;
}

function json(body, status, maxAge = 0) {
    return new Response(JSON.stringify(body), {
        status,
        headers: {
            ...corsHeaders,
            "Content-Type": "application/json; charset=utf-8",
            "Cache-Control": maxAge ? `public, max-age=${maxAge}` : "no-store"
        }
    });
}
