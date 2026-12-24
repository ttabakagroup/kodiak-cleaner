// Usage and log reports from the apps (/api/report): checks, rate limit and the email to Ted, with fetch and caches mocked.
import { test, beforeEach } from "node:test";
import assert from "node:assert/strict";
import { onRequestPost, validate, buildEmail, base64, KINDS } from "../functions/api/report.js";

const env = { RESEND_API_KEY: "re_key", CONTACT_TO: "ted@example.com" };
const good = {
  kind: "usage", app: "Kodiak Cleaner", platform: "Windows", version: "0.9.67 Beta", os: "Windows 11 (X64)",
  summary: "Most used: Cleaner 40, Startup 12", note: "Love it", email: "", report: "Kodiak Cleaner usage report\nPages opened: Cleaner 40",
};
let calls, store;
beforeEach(() => {
  calls = [];
  store = new Map();
  globalThis.fetch = async (url, init) => { calls.push({ url: String(url), init }); return new Response("{}", { status: 200 }); };
  globalThis.caches = { default: {
    match: async (req) => (store.has(req.url) ? new Response(store.get(req.url)) : undefined),
    put: async (req, res) => { store.set(req.url, await res.text()); },
  } };
});
const post = (body, { e = env, ip = "1.2.3.4", type = "application/json" } = {}) => onRequestPost({
  request: new Request("https://x/api/report", { method: "POST", headers: { "content-type": type, "CF-Connecting-IP": ip }, body: JSON.stringify(body) }),
  env: e,
});

test("a valid report is emailed to Ted with the report attached", async () => {
  const res = await post(good);
  assert.equal(res.status, 200);
  assert.deepEqual(await res.json(), { ok: true });
  assert.equal(calls.length, 1);
  const mail = JSON.parse(calls[0].init.body);
  assert.deepEqual(mail.to, ["ted@example.com"]);
  assert.equal(mail.subject, "[Kodiak Cleaner] Usage Report: Windows 0.9.67 Beta");
  assert.equal(mail.reply_to, undefined);
  assert.match(mail.text, /Love it/);
  assert.equal(mail.attachments.length, 1);
  assert.match(mail.attachments[0].filename, /^kodiak-usage-windows-.*\.txt$/);
  assert.equal(Buffer.from(mail.attachments[0].content, "base64").toString("utf8"), good.report);
});

test("a reply address becomes reply-to", async () => {
  await post({ ...good, kind: "log", email: "pat@example.com" });
  const mail = JSON.parse(calls[0].init.body);
  assert.equal(mail.reply_to, "pat@example.com");
  assert.match(mail.subject, /Log Report: Windows/);
});

test("bad reports are refused before any email", async () => {
  for (const bad of [{ ...good, kind: "spam" }, { ...good, app: "Other" }, { ...good, platform: "Amiga" }, { ...good, version: "<b>" },
    { ...good, report: "" }, { ...good, report: "x".repeat(200_001) }, { ...good, note: "n".repeat(2001) }, { ...good, email: "nope" }]) {
    const res = await post(bad);
    assert.equal(res.status, 400, JSON.stringify(bad).slice(0, 80));
    assert.equal((await res.json()).ok, false);
  }
  assert.equal((await post(good, { type: "text/plain" })).status, 400);
  assert.equal(calls.length, 0);
});

test("one address can send only a few an hour", async () => {
  for (let i = 0; i < 6; i++) assert.equal((await post(good)).status, 200);
  const res = await post(good);
  assert.equal(res.status, 429);
  assert.equal((await post(good, { ip: "5.6.7.8" })).status, 200);
  assert.equal(calls.length, 7);
});

test("not set up says so and sends nothing", async () => {
  const res = await post(good, { e: {} });
  assert.equal((await res.json()).code, "not_set_up");
  assert.equal(calls.length, 0);
});

test("control characters are dropped and the attachment is dated", async () => {
  const { data } = validate({ ...good, note: "a\u0000b\u0007c" });
  assert.equal(data.note, "abc");
  assert.equal(Object.keys(KINDS).join(), "usage,log,error");
  assert.equal(base64("é"), Buffer.from("é").toString("base64"));
  const mail = buildEmail(data, { from: "f", to: "t" }, new Date("2026-12-11T10:20:00Z"));
  assert.match(mail.attachments[0].filename, /2026-12-11-10-20/);
});

test("reports: the body is capped however content-length is set, and the site has a daily cap (audit 2026-12-24)", async () => {
  const { readCapped, overDailyCap } = await import("../functions/api/report.js");
  const big = new Request("https://x/api/report", { method: "POST", body: "x".repeat(5000) });
  assert.equal(await readCapped(big, 1000), null);
  const small = new Request("https://x/api/report", { method: "POST", body: "hello" });
  assert.equal(await readCapped(small, 1000), "hello");
  const store = new Map();
  const env = { REPORT_DAILY_CAP: "2", REPORT_KV: { get: async (k) => store.get(k) ?? null, put: async (k, v) => { store.set(k, v); } } };
  assert.equal(await overDailyCap(env, "2026-12-24"), false);
  assert.equal(await overDailyCap(env, "2026-12-24"), false);
  assert.equal(await overDailyCap(env, "2026-12-24"), true);
  assert.equal(await overDailyCap(env, "2026-12-25"), false);
});
