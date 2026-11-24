// Offline support for the published app: precache the app shell (the build's asset list, with integrity
// hashes), serve it cache-first, and fall back to the network for everything else (streams, APIs, images
// that aren't part of the build). A new deploy installs a new cache and takes over at once.
self.importScripts("./service-worker-assets.js");
self.addEventListener("install", (event) => event.waitUntil(onInstall()));
self.addEventListener("activate", (event) => event.waitUntil(onActivate()));
self.addEventListener("fetch", (event) => {
    const request = event.request;
    // Leave streams, APIs and anything cross-origin to the browser: piping a live radio stream through the
    // worker would tie it to the worker's lifetime. Only same-origin GETs (the app itself) are answered here.
    if (request.method !== "GET" || new URL(request.url).origin !== self.origin) return;
    event.respondWith(onFetch(request));
});

const cacheNamePrefix = "offline-cache-";
const cacheName = `${cacheNamePrefix}${self.assetsManifest.version}`;
const offlineAssetsInclude = [/\.dll$/, /\.pdb$/, /\.wasm/, /\.html/, /\.js$/, /\.json$/, /\.css$/, /\.woff2?$/, /\.png$/, /\.svg$/, /\.jpe?g$/, /\.ico$/, /\.blat$/, /\.dat$/, /\.webmanifest$/, /\.webp$/];
const offlineAssetsExclude = [
    /^service-worker\.js$/,
    /^version\.json$/,                   // the update banner must always see the live version
    /^img\/(install-|step )/,            // install-guide photos: large and only useful online
    /^img\/screenshots\//,               // store-listing screenshots
    /^\.well-known\//                    // Android app verification, read by Google's servers
];

const base = "/";
const baseUrl = new URL(base, self.origin);
const manifestUrlList = self.assetsManifest.assets.map((asset) => new URL(asset.url, baseUrl).href);

async function onInstall() {
    const assetsRequests = self.assetsManifest.assets
        .filter((asset) => offlineAssetsInclude.some((pattern) => pattern.test(asset.url)))
        .filter((asset) => !offlineAssetsExclude.some((pattern) => pattern.test(asset.url)))
        .map((asset) => new Request(asset.url, { integrity: asset.hash, cache: "no-cache" }));
    const cache = await caches.open(cacheName);
    await cache.addAll(assetsRequests);
    await self.skipWaiting();
}

async function onActivate() {
    const cacheKeys = await caches.keys();
    await Promise.all(cacheKeys
        .filter((key) => key.startsWith(cacheNamePrefix) && key !== cacheName)
        .map((key) => caches.delete(key)));
    await self.clients.claim();
}

async function onFetch(request) {
    // Page navigations get the app shell (the app routes client-side).
    const shouldServeIndexHtml = request.mode === "navigate" && !manifestUrlList.some((url) => url === request.url);
    const cache = await caches.open(cacheName);
    // ignoreSearch: links carry cache-busting queries (css/app.css?v=…) that the precache doesn't have.
    const cached = shouldServeIndexHtml
        ? await cache.match("index.html")
        : await cache.match(request, { ignoreSearch: true });
    if (!cached) return fetch(request);
    // Cloudflare Pages answers /index.html with a redirect to /, so the cached copy is a "redirected"
    // response. Browsers reject those for page navigations (the page fails to load): hand back a clean copy.
    return cached.redirected
        ? new Response(cached.body, { status: cached.status, statusText: cached.statusText, headers: cached.headers })
        : cached;
}
