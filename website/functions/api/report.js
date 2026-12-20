// Usage and log reports from the apps (Cloudflare Pages Function at /api/report). Ted, 2026-12-11.
//
// Kodiak Cleaner never sends anything by itself. A report only arrives here after the person opened Send Usage Report or
// Send Log Report, read every word in the preview and pressed Send. Each report is checked, emailed to Ted with the
// report attached as a text file, and forgotten: nothing is stored.
//
// Uses the same settings as the Contact Us form (RESEND_API_KEY, CONTACT_TO, CONTACT_FROM). No Turnstile: the apps
// aren't browsers. Instead every report must look like one the apps make (known kind, app and platform, sizes capped),
// and one address may send only a few an hour (REPORT_LIMIT, default 6). Ted can add a Cloudflare rate-limiting rule
// on /api/report for more.

import { settings, explainMailError } from "./contact.js";

export const KINDS = { usage: "Usage Report", log: "Log Report", error: "Error Report" };
export const PLATFORMS = ["Windows", "Linux", "Mac"];
export const LIMITS = { report: 200_000, note: 2000, email: 254, version: 40, summary: 2000, os: 200 };
const EMAIL_RE = /^[^\s@<>()",;:]+@[^\s@<>()",;:]+\.[^\s@<>()",;:]{2,}$/;
const DEFAULT_LIMIT = 6;
const WINDOW_SECONDS = 3600;

function json(body, status = 200) {
  return new Response(JSON.stringify(body), {
    status,
    headers: { "content-type": "application/json; charset=utf-8", "cache-control": "no-store" },
  });
}

const text = (v) => (typeof v === "string" ? v.replace(/\r\n?/g, "\n").trim() : "");
// Only printable text: no control characters (tabs and line breaks stay).
const printable = (s) => s.replace(/[\u0000-\u0008\u000b\u000c\u000e-\u001f\u007f]/g, "");

export function validate(input) {
  if (!input || typeof input !== "object") return { error: "That report couldn't be read." };
  const data = {
    kind: text(input.kind),
    app: text(input.app),
    platform: text(input.platform),
    version: printable(text(input.version)),
    os: printable(text(input.os)),
    summary: printable(text(input.summary)),
    note: printable(text(input.note)),
    email: text(input.email),
    report: printable(text(input.report)),
  };
  if (!KINDS[data.kind]) return { error: "Unknown kind of report." };
  if (data.app !== "Kodiak Cleaner") return { error: "Unknown app." };
  if (!PLATFORMS.includes(data.platform)) return { error: "Unknown platform." };
  if (!/^\d+\.\d+\.\d+[0-9A-Za-z .()-]*$/.test(data.version) || data.version.length > LIMITS.version) return { error: "Unknown version." };
  if (data.os.length > LIMITS.os) data.os = data.os.slice(0, LIMITS.os);
  if (data.summary.length > LIMITS.summary) data.summary = data.summary.slice(0, LIMITS.summary);
  if (data.report.length < 20) return { error: "The report is empty." };
  if (data.report.length > LIMITS.report) return { error: "The report is too large to send (200,000 characters at most)." };
  if (data.note.length > LIMITS.note) return { error: "Please keep your note under 2,000 characters." };
  if (data.email && (!EMAIL_RE.test(data.email) || data.email.length > LIMITS.email)) return { error: "That email address doesn't look right. Fix it or leave it empty." };
  return { data };
}

// base64 of UTF-8 text, for Resend's attachment content.
export function base64(s) {
  const bytes = new TextEncoder().encode(s);
  let bin = "";
  for (let i = 0; i < bytes.length; i += 0x8000) bin += String.fromCharCode(...bytes.subarray(i, i + 0x8000));
  return btoa(bin);
}

export function buildEmail(data, cfg, now = new Date()) {
  const stamp = now.toISOString().replace(/[:T]/g, "-").slice(0, 16);
  const mail = {
    from: cfg.from,
    to: [cfg.to],
    subject: `[Kodiak Cleaner] ${KINDS[data.kind]}: ${data.platform} ${data.version}`,
    text:
      `${KINDS[data.kind]} sent from Kodiak Cleaner for ${data.platform} ${data.version}.\n` +
      `System: ${data.os || "(not given)"}\n` +
      `Reply to: ${data.email || "(no address given)"}\n\n` +
      (data.note ? `Their note:\n${data.note}\n\n` : "No note.\n\n") +
      (data.summary ? `Summary:\n${data.summary}\n\n` : "") +
      `The full report, exactly as they saw it before pressing Send, is attached.\n`,
    attachments: [{ filename: `kodiak-${data.kind}-${data.platform.toLowerCase()}-${stamp}.txt`, content: base64(data.report) }],
  };
  if (data.email) mail.reply_to = data.email;
  return mail;
}

// A few reports an hour per address, counted in this data center's cache (rough, but stops a loop or a flood).
async function overLimit(ip, env) {
  if (!ip || typeof caches === "undefined" || !caches.default) return false;
  const limit = Number.parseInt(String(env.REPORT_LIMIT || ""), 10) || DEFAULT_LIMIT;
  const key = new Request(`https://report-limit.invalid/${encodeURIComponent(ip)}`);
  const hit = await caches.default.match(key);
  const count = hit ? Number.parseInt(await hit.text(), 10) || 0 : 0;
  if (count >= limit) return true;
  await caches.default.put(key, new Response(String(count + 1), { headers: { "cache-control": `max-age=${WINDOW_SECONDS}` } }));
  return false;
}

export async function onRequestPost(context) {
  try {
    return await handlePost(context);
  } catch (err) {
    console.error("Report error:", err && err.stack ? err.stack : err);
    return json({ ok: false, code: "server_error", error: "The report couldn't be sent right now. Please try again later." });
  }
}

async function handlePost({ request, env }) {
  const cfg = settings(env);
  if (!cfg.resendKey || !cfg.to) return json({ ok: false, code: "not_set_up", error: "Reports aren't set up on the website yet. Please try again later." });
  if (!(request.headers.get("content-type") || "").includes("application/json")) return json({ ok: false, code: "bad_request", error: "That report couldn't be read." }, 400);
  const size = Number.parseInt(request.headers.get("content-length") || "0", 10);
  if (size > LIMITS.report * 2) return json({ ok: false, code: "too_large", error: "The report is too large to send." }, 413);

  let input;
  try {
    input = await request.json();
  } catch {
    return json({ ok: false, code: "bad_request", error: "That report couldn't be read." }, 400);
  }
  const { data, error } = validate(input);
  if (error) return json({ ok: false, code: "invalid", error }, 400);

  if (await overLimit(request.headers.get("CF-Connecting-IP"), env))
    return json({ ok: false, code: "too_many", error: "Several reports were already sent from this address in the last hour. Please try again later." }, 429);

  const res = await fetch("https://api.resend.com/emails", {
    method: "POST",
    headers: { authorization: `Bearer ${cfg.resendKey}`, "content-type": "application/json" },
    body: JSON.stringify(buildEmail(data, cfg)),
  });
  if (!res.ok) {
    const body = await res.json().catch(() => null);
    console.error("Resend refused the report:", res.status, JSON.stringify(body), explainMailError(res.status, body));
    return json({ ok: false, code: "mail_failed", error: "The report couldn't be sent right now. Please try again later." });
  }
  return json({ ok: true });
}

export function onRequestGet() {
  return json({ ok: true, kinds: Object.keys(KINDS) });
}
