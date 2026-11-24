// Tests for the stream proxy worker (src/index.js): `npm test` in worker/ (Node 20+, no dependencies).
// Upstream fetch and the Workers cache are mocked, so nothing here touches the network.
import { test } from "node:test";
import assert from "node:assert/strict";
import worker from "../src/index.js";

// Each check is its own test so a failure names what broke; they share state, so they run in order.
const checks = [];
const check = (cond, msg) => checks.push([msg, cond]);

const store = new Map();
globalThis.caches = { default: {
  match: async (req) => store.get(req.url)?.clone(),
  put: async (req, res) => { store.set(req.url, res); }
} };
const ctx = { waitUntil: (p) => p };

// cp1256 encoding of a short Arabic title, built from a code table so the test needs no encoder.
const cp1256 = { "ف": 0xdd, "ي": 0xed, "ر": 0xd1, "و": 0xe6, "ز": 0xd2, " ": 0x20, "-": 0x2d, "ن": 0xe4, "س": 0xd3, "م": 0xe3, "ع": 0xda, "ل": 0xe1, "ا": 0xc7, "ه": 0xe5, "ى": 0xec };
const enc1256 = (s) => Uint8Array.from([...s].map(c => cp1256[c]));

function icyStream(metaBytes, metaInt = 8000, chunk = 1000) {
  const block = new Uint8Array(Math.ceil(metaBytes.length / 16) * 16);
  block.set(metaBytes);
  const all = new Uint8Array(metaInt + 1 + block.length + 4000);
  all[metaInt] = block.length / 16;
  all.set(block, metaInt + 1);
  let pos = 0;
  const body = new ReadableStream({ pull(c) { if (pos >= all.length) { c.close(); return; } c.enqueue(all.slice(pos, pos + chunk)); pos += chunk; } });
  return new Response(body, { status: 200, headers: { "icy-metaint": String(metaInt), "content-type": "audio/mpeg" } });
}

let upstream = {};
const calls = [];
globalThis.fetch = async (url, init = {}) => {
  calls.push({ url: String(url), icy: new Headers(init.headers).get("Icy-MetaData") });
  const h = upstream[String(url)];
  if (!h) throw new Error("network down");
  return h(init);
};
const get = async (path) => worker.fetch(new Request("https://w.test" + path), {}, ctx);
const body = async (res) => JSON.parse(await res.text());

const NINAR = "http://ninarfm.grtvstream.com:8896/";
const SHAM = "https://radioshamfm.grtvstream.com:8400/stream";
const RADIOCO = "https://public.radio.co/stations/sea7ed1c60/status";

// UTF-8 ICY title, split across chunk boundaries.
upstream[NINAR] = () => icyStream(new TextEncoder().encode("StreamTitle='فيروز - نسم علينا الهوى';StreamUrl='';"), 8000, 777);
let r = await get("/now-playing?station=ninar");
let j = await body(r);
check(r.status === 200 && j.title === "فيروز - نسم علينا الهوى", "ninar: UTF-8 ICY title parsed: " + j.title);
check(r.headers.get("access-control-allow-origin") === "*" && r.headers.get("content-type").startsWith("application/json"), "JSON with CORS");
check(r.headers.get("cache-control") === "public, max-age=15", "cacheable for 15 s");
check(calls.at(-1).icy === "1", "asks upstream for ICY metadata");

// Cached: second call does not hit upstream.
const before = calls.length;
j = await body(await get("/now-playing?station=ninar"));
check(calls.length === before && j.title === "فيروز - نسم علينا الهوى", "second request served from cache");

// Windows-1256 Arabic title.
upstream[SHAM] = () => icyStream(Uint8Array.from([...new TextEncoder().encode("StreamTitle='"), ...enc1256("فيروز - نسم علينا الهوى"), ...new TextEncoder().encode("';")]), 16000);
j = await body(await get("/now-playing?station=sham"));
check(j.title === "فيروز - نسم علينا الهوى", "sham: Windows-1256 title decoded: " + j.title);

// radio.co
upstream[RADIOCO] = () => new Response(JSON.stringify({ status: "online", current_track: { title: "روزنة - نشرة الأخبار", artwork_url: "https://img.test/a.jpg", artwork_url_large: "https://img.test/a-large.jpg" } }), { headers: { "content-type": "application/json" } });
j = await body(await get("/now-playing?station=rozana"));
check(j.title === "روزنة - نشرة الأخبار" && j.artwork === "https://img.test/a-large.jpg", "rozana: radio.co title and large artwork");

// No metadata / upstream down / empty title → title null (not an error).
store.clear();
upstream[NINAR] = () => new Response("audio", { headers: { "content-type": "audio/mpeg" } });
j = await body(await get("/now-playing?station=ninar"));
check(j.title === null, "stream without icy-metaint → null title");
store.clear();
delete upstream[SHAM];
r = await get("/now-playing?station=sham");
j = await body(r);
check(r.status === 200 && j.title === null, "upstream down → 200 with null title");
store.clear();
upstream[NINAR] = () => icyStream(new TextEncoder().encode("StreamTitle='';"));
j = await body(await get("/now-playing?station=ninar"));
check(j.title === null, "empty StreamTitle → null");

// Not an open proxy.
r = await get("/now-playing?station=evil");
check(r.status === 404, "unknown station → 404");
r = await get("/now-playing?station=https://example.com");
check(r.status === 404, "URLs are not accepted as stations");

// The audio route still streams Ninar.
upstream[NINAR] = () => new Response("AUDIO", { headers: { "content-type": "audio/mpeg" } });
r = await get("/");
check((await r.text()) === "AUDIO" && r.headers.get("access-control-allow-origin") === "*", "root still proxies the Ninar audio stream");

// Other paths don't open the upstream stream (an old client asking a route this worker lacks).
const beforeStray = calls.length;
r = await get("/something-else");
check(r.status === 404 && calls.length === beforeStray, "unknown paths are 404 and never touch the stream");

for (const [msg, cond] of checks) test(msg, () => assert.ok(cond, msg));
