// Thin wrapper around the <audio> element so Blazor can control it
// and receive status callbacks (playing / waiting / error) back via JSInterop.

let audioEl = null;
let dotNetRef = null;

export function init(elementId, dotNetHelper) {
    audioEl = document.getElementById(elementId);
    dotNetRef = dotNetHelper;

    if (!audioEl) {
        console.error("radioPlayer: audio element not found:", elementId);
        return;
    }

    audioEl.addEventListener("playing", () => {
        // Audio is flowing again: a retry scheduled by an earlier stall would only interrupt it.
        ownPause = false;
        attemptDropped = false;
        retries = 0;
        clearTimeout(retryTimer);
        notifyStatus("live");
    });
    audioEl.addEventListener("waiting", () => notifyStatus("buffering"));
    audioEl.addEventListener("pause", () => {
        // Only a pause from outside the app (OS, headphones) counts: not a failed load, a live stream
        // that ended (the server hung up), or one we caused ourselves via pause()/load()/hls.destroy(),
        // whose event can arrive late, after a newer play() has started.
        if (ownPause || audioEl.error || audioEl.ended || !audioEl.paused || !wantPlaying) return;
        wantPlaying = false;
        clearTimeout(retryTimer);
        notifyStatus("paused");
    });
    // A live stream has no end: "ended" means the connection closed, so reconnect.
    audioEl.addEventListener("ended", () => handleDrop());
    audioEl.addEventListener("error", () => handleDrop());
    audioEl.addEventListener("stalled", () => { if (audioEl.readyState < 3) handleDrop(); });
}

// Live streams drop now and then; retry quietly a few times before telling the UI.
let wantPlaying = false;
let currentSource = null;
let retries = 0;
let retryTimer = null;
let hls = null;
// One failed load raises several signals (error event, rejected play(), stalled); count it once.
let attemptDropped = false;
// Set whenever we pause/reload the element ourselves; cleared once audio is playing again.
let ownPause = false;
const MAX_RETRIES = 3;

function handleDrop() {
    if (!wantPlaying || !currentSource || attemptDropped) return;
    attemptDropped = true;
    if (retries >= MAX_RETRIES) {
        wantPlaying = false;
        notifyStatus("error");
        return;
    }
    retries++;
    notifyStatus("buffering");
    clearTimeout(retryTimer);
    retryTimer = setTimeout(() => { if (wantPlaying) startNativePlayback(currentSource); }, 1500 * retries);
}

let hlsLoader = null;
function loadHlsLib() {
    if (globalThis.Hls) return Promise.resolve(globalThis.Hls);
    hlsLoader ??= new Promise((resolve, reject) => {
        const el = document.createElement("script");
        // Pinned version with its integrity hash (sha384 of dist/hls.min.js in the npm package), so a changed or
        // compromised CDN file is refused instead of run. Update both together.
        el.src = "https://cdn.jsdelivr.net/npm/hls.js@1.6.19/dist/hls.min.js";
        el.integrity = "sha384-eIepVstlIv9sSqP0mAsB37yZCJzcs0Y9qhxne7qDj9mO6EneOgR3uvZy28Xn6XqH";
        el.crossOrigin = "anonymous";
        el.onload = () => resolve(globalThis.Hls);
        el.onerror = () => reject(new Error("hls.js failed to load"));
        document.head.appendChild(el);
    });
    return hlsLoader;
}

function notifyStatus(status) {
    if (dotNetRef) dotNetRef.invokeMethodAsync("OnStatusChanged", status);
}

function clearSource() {
    if (!audioEl) return;
    ownPause = true;
    if (hls) { hls.destroy(); hls = null; }
    audioEl.pause();
    audioEl.removeAttribute("src");
    audioEl.load();
}

function startNativePlayback(sourceUrl) {
    if (!audioEl) return;
    ownPause = true;
    if (hls) { hls.destroy(); hls = null; }
    attemptDropped = false;

    if (/\.m3u8(\?|$)/i.test(sourceUrl) && !audioEl.canPlayType("application/vnd.apple.mpegurl")) {
        // Chrome/Firefox/Edge have no native HLS: use hls.js.
        loadHlsLib().then((Hls) => {
            if (!audioEl || currentSource !== sourceUrl || !wantPlaying) return;
            if (!Hls.isSupported()) { handleDrop(); return; }
            hls = new Hls();
            hls.on(Hls.Events.ERROR, (_, data) => { if (data.fatal) handleDrop(); });
            hls.loadSource(sourceUrl);
            hls.attachMedia(audioEl);
            audioEl.play().catch(onPlayRejected);
        }).catch(() => handleDrop());
        return;
    }

    audioEl.src = sourceUrl;
    audioEl.load();
    audioEl.play().catch(onPlayRejected);
}

function onPlayRejected(err) {
    // AbortError means a newer load/pause superseded this play(), not that the stream failed.
    if (err?.name === "AbortError") return;
    // The browser blocked playback without a user gesture; retrying can't help, a tap on play will.
    if (err?.name === "NotAllowedError") {
        wantPlaying = false;
        clearTimeout(retryTimer);
        notifyStatus("paused");
        return;
    }
    handleDrop();
}

export function play(streamUrl, useNinarProxy) {
    if (!audioEl) return;

    const sourceUrl = useNinarProxy
        ? globalThis.NINAR_FM_PROXY_URL || streamUrl
        : streamUrl;

    clearSource();

    wantPlaying = true;
    retries = 0;
    currentSource = sourceUrl;
    startNativePlayback(sourceUrl);
}

// Set once the worker answers /now-playing with something other than JSON (a deployed worker that predates the
// route proxies audio on every path). Asking again would only open, and drop, another upstream audio stream.
let nowPlayingUnsupported = false;

// Current song/programme from the stream proxy worker ("/now-playing?station=…"), or null.
export async function fetchNowPlaying(stationId) {
    const base = (globalThis.NINAR_FM_PROXY_URL || "").replace(/\/+$/, "");
    if (!base || nowPlayingUnsupported) return null;

    const controller = new AbortController();
    const timer = setTimeout(() => controller.abort(), 8000);
    try {
        const res = await fetch(`${base}/now-playing?station=${encodeURIComponent(stationId)}`, { signal: controller.signal });
        // A worker without this route streams audio on every path: never read a body that is not JSON.
        if (!(res.headers.get("content-type") || "").includes("application/json")) {
            if (res.ok) nowPlayingUnsupported = true;
            return null;
        }
        if (!res.ok) return null;
        const data = await res.json();
        const title = typeof data?.title === "string" ? data.title.trim() : "";
        if (!title) return null;
        const artwork = typeof data.artwork === "string" && /^https?:\/\//i.test(data.artwork) ? data.artwork : null;
        return { title: title.slice(0, 200), artwork };
    } catch {
        return null;
    } finally {
        clearTimeout(timer);
        controller.abort();
    }
}

export function pause() {
    wantPlaying = false;
    clearTimeout(retryTimer);
    clearSource();
}

/** Lock-screen / notification controls. Actions call back into Blazor. */
export function setMediaSession(title, artist, artworkUrl, dotNetHelper) {
    if (!("mediaSession" in navigator)) return;
    const artwork = artworkUrl ? [{ src: new URL(artworkUrl, document.baseURI).href }] : [];
    navigator.mediaSession.metadata = new MediaMetadata({ title, artist, artwork });
    const handlers = {
        play: "MediaPlay", pause: "MediaPause", nexttrack: "MediaNext", previoustrack: "MediaPrevious"
    };
    for (const [action, method] of Object.entries(handlers)) {
        try { navigator.mediaSession.setActionHandler(action, () => dotNetHelper.invokeMethodAsync(method)); } catch { /* unsupported action */ }
    }
}

export function setVolume(value) {
    if (!audioEl) return;
    const boundedVolume = Math.min(1, Math.max(0, value));
    audioEl.volume = boundedVolume;
    if (staticGain && !staticIsBrief) {
        staticGain.gain.value = boundedVolume * 0.15;
    }
}

export async function shareStation(title, text, url) {
    if (navigator.share) {
        try {
            await navigator.share({
                title: title,
                text: text,
                url: url
            });
            return { success: true, method: "native" };
        } catch (err) {
            if (err.name === "AbortError") {
                return { success: true, method: "aborted" };
            }
        }
    }

    try {
        if (navigator.clipboard && navigator.clipboard.writeText) {
            await navigator.clipboard.writeText(`${text} ${url}`);
            return { success: true, method: "clipboard" };
        }
    } catch (e) { }

    return { success: false, method: "none" };
}

let audioCtx = null;
let staticNode = null;
let staticGain = null;

function initWebAudio() {
    if (audioCtx) return;
    const AudioContext = window.AudioContext || window.webkitAudioContext;
    audioCtx = new AudioContext();
}

let noise = null;
function getWhiteNoiseBuffer() {
    if (noise) return noise;
    const bufferSize = audioCtx.sampleRate * 2; // 2 seconds
    const buffer = audioCtx.createBuffer(1, bufferSize, audioCtx.sampleRate);
    const data = buffer.getChannelData(0);
    for (let i = 0; i < bufferSize; i++) {
        data[i] = Math.random() * 2 - 1;
    }
    return noise = buffer;
}

// Set while the noise is a short one that ends by itself.
let staticIsBrief = false;

export function playStatic(volumeLevel) {
    if (!audioCtx) initWebAudio();
    if (audioCtx.state === 'suspended') audioCtx.resume();

    if (staticNode && !staticIsBrief) return; // already playing
    stopStatic();

    const buffer = getWhiteNoiseBuffer();
    staticNode = audioCtx.createBufferSource();
    staticNode.buffer = buffer;
    staticNode.loop = true;
    
    staticGain = audioCtx.createGain();
    staticGain.gain.value = volumeLevel * 0.15; // static shouldn't be too loud
    
    staticNode.connect(staticGain);
    staticGain.connect(audioCtx.destination);
    
    staticNode.start();
    showSnow();
}

/** The noise between two stations: `seconds` long, faded at its end. It starts anew with every change of station. */
export function playStaticBriefly(volumeLevel, seconds) {
    stopStatic();
    playStatic(volumeLevel);
    staticIsBrief = true;
    showSnow();

    const node = staticNode;
    const end = audioCtx.currentTime + seconds;
    staticGain.gain.setValueAtTime(staticGain.gain.value, end - 0.1);
    staticGain.gain.linearRampToValueAtTime(0, end);
    node.stop(end);
    node.onended = () => { if (staticNode === node) stopStatic(); };
}

export function stopStatic() {
    staticIsBrief = false;
    if (staticNode) {
        staticNode.stop();
        staticNode.disconnect();
        staticNode = null;
    }
    if (staticGain) {
        staticGain.disconnect();
        staticGain = null;
    }
    showSnow();
}

let snowTimer = null;

/** The noise as a picture behind the card's words, for as long as it is heard: clear between two stations, faint on an empty frequency. */
function showSnow() {
    clearInterval(snowTimer);
    const canvas = document.querySelector(".station-snow");
    if (!canvas) return;
    const on = !!staticNode && !matchMedia("(prefers-reduced-motion: reduce)").matches;
    canvas.classList.toggle("is-on", on);
    canvas.classList.toggle("is-brief", on && staticIsBrief);
    if (!on) return;

    const pen = canvas.getContext("2d");
    const picture = pen.createImageData(canvas.width, canvas.height);
    const dots = new Uint32Array(picture.data.buffer);
    const draw = () => {
        for (let i = 0; i < dots.length; i++) {
            const grey = Math.random() * 256 | 0;
            dots[i] = 0xff000000 | grey << 16 | grey << 8 | grey;
        }
        pen.putImageData(picture, 0, 0);
    };
    draw();
    snowTimer = setInterval(draw, staticIsBrief ? 45 : 110);
}

let tunerDotNetRef = null;
let tunerTrack = null;
let tunerViewport = null;
let minFrequency = 86.0;
let maxFrequency = 106.0;
let pxScale = 46.0;
let currentTunerFreq = 89.6;
let cleanupTunerFn = null;

export function initTuner(viewportId, trackId, dotNetHelper, minF, maxF, pxMhz) {
    cleanupTunerFn?.();
    cleanupTunerFn = null;
    tunerViewport = document.getElementById(viewportId);
    tunerTrack = document.getElementById(trackId);
    tunerDotNetRef = dotNetHelper;
    minFrequency = minF || 86.0;
    maxFrequency = maxF || 106.0;
    pxScale = pxMhz || 46.0;

    if (!tunerViewport || !tunerTrack) return;

    let isDragging = false;
    let startX = 0;
    let startFreq = currentTunerFreq;
    let hasMoved = false;

    function onPointerDown(e) {
        if (e.button !== undefined && e.button !== 0) return;
        isDragging = true;
        hasMoved = false;
        startX = e.clientX;
        startFreq = currentTunerFreq;
        try { tunerViewport.setPointerCapture(e.pointerId); } catch (_) {}
        tunerTrack.classList.add("dragging");
        tunerViewport.classList.add("is-dragging");
    }

    function onPointerMove(e) {
        if (!isDragging) return;
        const dx = e.clientX - startX;
        if (Math.abs(dx) > 3) {
            hasMoved = true;
        }
        // Dragging left (negative dx) moves forward in frequency
        const freqDiff = -dx / pxScale;
        let newFreq = Math.round((startFreq + freqDiff) * 10) / 10;
        newFreq = Math.min(maxFrequency, Math.max(minFrequency, newFreq));

        if (newFreq !== currentTunerFreq) {
            currentTunerFreq = newFreq;
            applyTunerTransform(currentTunerFreq);
            if (tunerDotNetRef) {
                tunerDotNetRef.invokeMethodAsync("OnTunerScrolled", currentTunerFreq);
            }
        }
    }

    function onPointerUp(e) {
        if (!isDragging) return;
        isDragging = false;
        try { tunerViewport.releasePointerCapture(e.pointerId); } catch (_) {}
        tunerTrack.classList.remove("dragging");
        tunerViewport.classList.remove("is-dragging");

        if (!tunerDotNetRef) return;
        if (hasMoved) {
            tunerDotNetRef.invokeMethodAsync("OnTunerReleased", currentTunerFreq);
        } else if (e.type === "pointerup") {
            // The viewport has the pointer, so the names on the dial get no clicks of their own.
            const box = tunerViewport.getBoundingClientRect();
            const freq = currentTunerFreq + (e.clientX - box.left - box.width / 2) / pxScale;
            tunerDotNetRef.invokeMethodAsync("OnTunerTapped", Math.min(maxFrequency, Math.max(minFrequency, freq)));
        }
    }

    function onWheel(e) {
        e.preventDefault();
        const delta = Math.abs(e.deltaX) > Math.abs(e.deltaY) ? e.deltaX : e.deltaY;
        const freqStep = (delta > 0 ? 0.1 : -0.1);
        let newFreq = Math.round((currentTunerFreq + freqStep) * 10) / 10;
        newFreq = Math.min(maxFrequency, Math.max(minFrequency, newFreq));
        if (newFreq !== currentTunerFreq) {
            currentTunerFreq = newFreq;
            applyTunerTransform(currentTunerFreq);
            if (tunerDotNetRef) {
                tunerDotNetRef.invokeMethodAsync("OnTunerScrolled", currentTunerFreq);
            }
        }
    }

    tunerViewport.addEventListener("pointerdown", onPointerDown);
    tunerViewport.addEventListener("pointermove", onPointerMove);
    tunerViewport.addEventListener("pointerup", onPointerUp);
    tunerViewport.addEventListener("pointercancel", onPointerUp);
    tunerViewport.addEventListener("wheel", onWheel, { passive: false });

    cleanupTunerFn = () => {
        if (tunerViewport) {
            tunerViewport.removeEventListener("pointerdown", onPointerDown);
            tunerViewport.removeEventListener("pointermove", onPointerMove);
            tunerViewport.removeEventListener("pointerup", onPointerUp);
            tunerViewport.removeEventListener("pointercancel", onPointerUp);
            tunerViewport.removeEventListener("wheel", onWheel);
        }
    };
}

export function updateTunerPosition(freq) {
    currentTunerFreq = freq;
    applyTunerTransform(freq);
}

function applyTunerTransform(freq) {
    if (!tunerTrack) return;
    const offsetPx = -((freq - minFrequency) * pxScale);
    tunerTrack.style.transform = `translateX(${offsetPx.toFixed(1)}px)`;
}

let embedTimer = null;

export function watchEmbed(frameId, dotNetHelper, timeoutMs) {
    clearTimeout(embedTimer);
    // The iframe is rendered after this call; wait a tick for Blazor to put it in the DOM.
    setTimeout(() => {
        const frame = document.getElementById(frameId);
        if (!frame) return;
        let loaded = false;
        frame.addEventListener("load", () => { loaded = true; clearTimeout(embedTimer); }, { once: true });
        embedTimer = setTimeout(() => { if (!loaded) dotNetHelper.invokeMethodAsync("OnEmbedTimeout"); }, timeoutMs);
    }, 50);
}

// ----- Swiping the card: to the left the next station, to the right the previous one, like the buttons in the bar -----

let cleanupSwipe = null;

export function initSwipe(cardId, dotNetHelper) {
    cleanupSwipe?.();
    const card = document.getElementById(cardId);
    const content = card?.querySelector(".ios-station-display");
    if (!content) return;

    const calm = matchMedia("(prefers-reduced-motion: reduce)").matches;
    let start = null;   // where the finger went down; null while it isn't swiping
    let moving = false;

    const place = (x, seconds) => {
        content.style.transition = seconds && !calm ? `transform ${seconds}s ease-out, opacity ${seconds}s ease-out` : "none";
        content.style.transform = x && !calm ? `translateX(${x}px)` : "";
        content.style.opacity = x && !calm ? String(1 - Math.min(Math.abs(x) / 160, .8)) : "";
    };

    // The dial and the volume have a sideways drag of their own. A mouse has the buttons.
    const down = (e) => {
        if (e.pointerType === "mouse" || !e.isPrimary || e.target.closest(".ios-tuner-section, input, iframe")) return;
        start = { x: e.clientX, y: e.clientY, at: performance.now() };
        moving = false;
    };
    const move = (e) => {
        if (!start || !e.isPrimary) return;
        const x = e.clientX - start.x, y = e.clientY - start.y;
        if (!moving) {
            if (Math.abs(y) > 10 && Math.abs(y) >= Math.abs(x)) { start = null; return; }
            if (Math.abs(x) < 12) return;
            moving = true;
            card.setPointerCapture(e.pointerId);   // also keeps the button below from being tapped
        }
        place(x * .6);
    };
    const up = async (e) => {
        if (!start || !e.isPrimary) return;
        const x = e.clientX - start.x, quick = performance.now() - start.at < 250;
        start = null;
        if (!moving) return;
        if (e.type === "pointercancel" || Math.abs(x) < (quick ? 30 : 70)) { place(0, .15); return; }

        const side = Math.sign(x);
        place(side * 160, .12);
        await new Promise((r) => setTimeout(r, calm ? 0 : 120));
        await dotNetHelper.invokeMethodAsync("Step", -side);
        place(-side * 90);
        content.getBoundingClientRect();   // draws it on the other side before it slides in
        place(0, .2);
    };

    const types = { pointerdown: down, pointermove: move, pointerup: up, pointercancel: up };
    for (const [type, listener] of Object.entries(types)) card.addEventListener(type, listener);
    showSnow();   // Home is back while an empty frequency plays
    cleanupSwipe = () => {
        for (const [type, listener] of Object.entries(types)) card.removeEventListener(type, listener);
        cleanupSwipe = null;
    };
}

/** Home was left. The radio goes on. */
export function disposeHome() {
    clearTimeout(embedTimer);
    cleanupTunerFn?.();
    cleanupTunerFn = null;
    tunerDotNetRef = null;
    tunerViewport = null;
    tunerTrack = null;
    cleanupSwipe?.();
    clearInterval(snowTimer);
}

// The assistant's microphone would hear the radio, so it is silent while someone dictates.
const Dictation = window.SpeechRecognition || window.webkitSpeechRecognition;
if (Dictation) {
    const begin = Dictation.prototype.start;
    Dictation.prototype.start = function () {
        if (audioEl) {
            audioEl.muted = true;
            this.addEventListener("end", () => { audioEl.muted = false; }, { once: true });
        }
        try {
            return begin.call(this);
        } catch (error) {
            if (audioEl) audioEl.muted = false;
            throw error;
        }
    };
}
