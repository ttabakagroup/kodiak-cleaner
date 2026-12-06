// Checks the built FAQ page (public/faq/) and the Command Line section on the Features page.
import { test } from "node:test";
import assert from "node:assert/strict";
import { readFileSync, readdirSync, statSync } from "node:fs";
import { join, dirname } from "node:path";
import { fileURLToPath } from "node:url";

const root = join(dirname(fileURLToPath(import.meta.url)), "..", "public");
const walk = (d) => readdirSync(d).flatMap((f) => (statSync(join(d, f)).isDirectory() ? walk(join(d, f)) : [join(d, f)]));
const pages = walk(root).filter((f) => f.endsWith(".html")).map((f) => ({ file: f.slice(root.length), html: readFileSync(f, "utf8") }));
const page = (file) => pages.find((p) => p.file === file)?.html;
const main = (html) => html.split("<main")[1].split("</main>")[0];
const text = (s) => s.replace(/<[^>]+>/g, " ").replace(/&amp;/g, "&").replace(/&gt;/g, ">").replace(/&quot;/g, '"').replace(/&#39;/g, "'").replace(/\s+/g, " ").trim();
const sorted = (list) => [...list].sort((a, b) => a.localeCompare(b, "en", { sensitivity: "base" }));
const faq = page("/faq/index.html");

test("the FAQ page is built, in the sitemap and linked from every page's footer", () => {
  assert.ok(faq, "missing /faq/");
  assert.match(faq, /<h1>Frequently Asked Questions<\/h1>/);
  assert.match(faq, /<link rel="canonical" href="https:\/\/www\.kodiakcleaner\.app\/faq\/">/);
  assert.ok(readFileSync(join(root, "sitemap.xml"), "utf8").includes("https://www.kodiakcleaner.app/faq/"), "FAQ is in the sitemap");
  for (const p of pages) assert.match(p.html, /<footer[\s\S]*<a href="\/faq\/">FAQ<\/a>/, `${p.file} footer links the FAQ`);
  assert.match(page("/contact/index.html"), /href="\/faq\/"/, "Contact Us points to the FAQ");
});

test("FAQ groups and the questions in each are A to Z, every question is answered, and the jump links match", () => {
  const cards = [...main(faq).matchAll(/<div class="card pad[^"]*" id="([^"]+)">\s*<h2>([^<]+)<\/h2>([\s\S]*?)(?=<div class="card pad|<\/div><\/section>)/g)]
    .filter((m) => m[1] !== "more-questions");
  const groups = cards.map((m) => text(m[2]));
  assert.ok(groups.length >= 5, "a few groups");
  assert.deepEqual(groups, sorted(groups), "groups A to Z");
  for (const [, id, g, inner] of cards) {
    assert.match(faq, new RegExp(`<a class="chip-link" href="#${id}">`), `jump link for ${g}`);
    const items = [...inner.matchAll(/<div class="faq-item" id="[^"]+"><h3>([^<]+)<\/h3>([\s\S]*?)<\/div>/g)];
    const qs = items.map((m) => text(m[1]));
    assert.ok(qs.length >= 2, `${g} has questions`);
    assert.deepEqual(qs, sorted(qs), `${g} questions A to Z`);
    for (const [, q, a] of items) {
      assert.match(q, /\?$/, `"${q}" is a question`);
      assert.ok(text(a).length >= 60, `"${q}" has a real answer`);
    }
  }
  const ids = [...faq.matchAll(/\bid="([^"]+)"/g)].map((m) => m[1]);
  assert.equal(new Set(ids).size, ids.length, "ids are unique");
});

test("the FAQ never mentions the Windows Dev builds (Ted, 2026-11-28)", () => {
  const t = text(main(faq));
  for (const s of ["Dev Build Update", "0.8.121", "earlier Dev builds", "Dev install"]) assert.ok(!t.includes(s), s);
});

test("the FAQ covers the topics Ted asked for, with the facts from the app", () => {
  const t = text(main(faq));
  for (const s of [
    "Is Kodiak Cleaner Free?", "no paid or Premium version", "MIT License",
    "What Does Beta Mean?",
    "backed up before every change", "Recycle Bin", "caution",
    "no telemetry", "Privacy Policy",
    "SmartScreen", "More info", "Run anyway", "Get-FileHash",
    "Installer or Portable", "KodiakCleaner.exe",
    "How Do Updates Work?", "SHA-256", "off until you turn it on",
    "supporter code", "up to 10 of your computers", "Classic, Glacier and Lagoon color schemes", "Supporter badge", "Support link goes away", "Every feature is free",
    "Kodiak Cleaner for Mac", "Kodiak Cleaner for Linux",
    "Command Line", "/help", "Can I Install Kodiak Cleaner Silently?", "msiexec /i KodiakCleaner-Installer.msi /quiet",
    "Can I Hide Tools I Don't Use?", "from 0.9.1 Beta", "Settings > Tools", "hide it from the sidebar",
    "WCAG 2.1", "Text Size",
    "Contact Us",
  ]) assert.ok(t.includes(s), `FAQ is missing: ${s}`);
  for (const href of ["/download/", "/donate/", "/linux/", "/mac/", "/privacy/", "/accessibility/", "/open-source/", "/command-line/", "/command-line/#installer", "/contact/", "/contact/?topic=Security"]) {
    assert.ok(faq.includes(`href="${href}"`), `FAQ links ${href}`);
  }
});

test("the FAQ never shows an email address, never says donate, donation or tip, and keeps the slogan", () => {
  for (const html of [faq, page("/features/index.html")]) {
    const t = text(main(html));
    assert.deepEqual(t.match(/[\w.+-]+@[\w-]+\.[\w.]{2,}/g) || [], [], "no email address");
    assert.ok(!/mailto:/i.test(html), "no mailto link");
    assert.deepEqual(t.match(/\b(donate|donations?|donating|tips?|tipping)\b/gi) || [], [], "Support on Ko-fi, never donate or tip");
  }
  assert.ok(faq.includes("Not a Crap Cleaner. A Cleaner App, Built Around What Matters."), "slogan unchanged in the footer");
  assert.ok(!/premium/i.test(text(main(faq)).replace(/no paid or Premium version/, "")), "no Premium tier");
});

test("the Features page has a Command Line section with every switch, example and exit code from CommandLine.cs", () => {
  const f = page("/features/index.html");
  const sec = f.match(/<section[^>]*id="command-line"[\s\S]*?<\/section>/);
  assert.ok(sec, "Features page has #command-line");
  assert.match(f, /<a class="chip-link" href="#command-line">Command Line<\/a>/);
  const t = text(sec[0]);
  for (const s of [
    "KodiakCleaner.exe /clean [/items:ID,ID]", "KodiakCleaner.exe /list-items",
    'KodiakCleaner.exe /registry [/scan-only] [/categories:"Fonts,Help Files"]',
    'KodiakCleaner.exe /uninstall:"Program Name" [/quiet]', "KodiakCleaner.exe /uninstall:{PRODUCT-CODE-GUID} [/quiet]",
    "KodiakCleaner.exe /list-programs", "KodiakCleaner.exe /help", "msiexec /x {GUID} /qn",
    "start /wait", "%ERRORLEVEL%", "Start-Process KodiakCleaner.exe -ArgumentList '/clean' -Wait -PassThru", "ExitCode",
    "Items with a caution never run", "Run it as administrator", "activity log",
  ]) assert.ok(t.includes(s), `Command Line section is missing: ${s}`);
  const codes = [...sec[0].matchAll(/<li><code>(\d)<\/code> ([^<]+)<\/li>/g)].map((m) => [m[1], m[2]]);
  assert.deepEqual(codes.map((c) => c[0]), ["0", "1", "2", "3"]);
  assert.match(codes[1][1], /some failures/);
  assert.match(codes[2][1], /Wrong switch, nothing found/);
  assert.match(codes[3][1], /uninstall didn't finish/);
  assert.match(text(main(page("/features/list/index.html"))), /Command Line Clean, Deep Clean, scan or fix the registry/, "Full Feature List has Command Line");
});

test("the Command Line page lists every argument, is in the sitemap and is linked from the footer, FAQ, Features and Download", () => {
  const c = page("/command-line/index.html");
  assert.ok(c, "missing /command-line/");
  assert.match(c, /<h1>Command Line<\/h1>/);
  assert.match(c, /<link rel="canonical" href="https:\/\/www\.kodiakcleaner\.app\/command-line\/">/);
  assert.ok(readFileSync(join(root, "sitemap.xml"), "utf8").includes("https://www.kodiakcleaner.app/command-line/"), "in the sitemap");
  for (const p of pages) assert.match(p.html, /<footer[\s\S]*<a href="\/command-line\/">Command Line<\/a>/, `${p.file} footer links Command Line`);
  assert.ok(page("/features/index.html").includes('href="/command-line/"'), "Features links it");
  assert.ok(page("/download/index.html").includes('href="/command-line/#installer"'), "Download links the installer options");
  const t = text(main(c));
  // Every switch from the app's CommandLineHelp.cs, the ones it sets up, and every --page= key.
  for (const s of [
    "KodiakCleaner.exe /clean [/items:ID,ID]", "KodiakCleaner.exe /help", "/?", "KodiakCleaner.exe /list-items", "KodiakCleaner.exe /list-programs",
    'KodiakCleaner.exe /registry [/scan-only] [/categories:"Fonts,Help Files"]',
    'KodiakCleaner.exe /uninstall:"Program Name" [/quiet]', "KodiakCleaner.exe /uninstall:{PRODUCT-CODE-GUID} [/quiet]",
    "KodiakCleaner.exe /autoclean", "KodiakCleaner.exe /schedule:ID", "KodiakCleaner.exe --page=rename",
    "start /wait", "%ERRORLEVEL%", "Start-Process KodiakCleaner.exe -ArgumentList '/clean' -Wait -PassThru",
    "msiexec /i KodiakCleaner-Installer.msi /quiet", "/passive", "INSTALLFOLDER=", "/norestart", "msiexec /x KodiakCleaner-Installer.msi /quiet", "DELETEUSERDATA=1",
    "kodiak-cleaner --clean-now [--notify]", "kodiak-cleaner --run-schedule=ID [--notify]", "--sign-in",
    "Kodiak Cleaner for Mac", "no command-line arguments yet",
    "--startup", "--updated", "--uninstall-user", "--uninstall-system", "--activate",
  ]) assert.ok(t.includes(s), `Command Line page is missing: ${s}`);
  for (const key of ["about", "archives", "boottimer", "extensions", "cleaner", "optimize", "disk", "wiper", "drivers", "duplicates", "emptyfolders", "hash", "integrity", "largefiles", "rename", "programs", "registry", "resources", "tasks", "settings", "startup", "sysinfo", "restore", "taskmanager",
    "advanced", "appearance", "application", "cleaning", "commandline", "feedback", "faq", "general", "privacy", "backups", "supporter", "terms", "tools", "updates", "story"])
    assert.ok(t.includes(`--page=${key} `), `Command Line page is missing --page=${key}`);
  const codes = [...c.matchAll(/<li><code>(\d)<\/code> ([^<]+)<\/li>/g)].map((m) => m[1]);
  assert.deepEqual(codes, ["0", "1", "2", "3"]);
  assert.deepEqual(t.match(/[\w.+-]+@[\w-]+\.[\w.]{2,}/g) || [], [], "no email address");
});

// Keeps the page in step with the app (Ted, 2026-12-05): every usage line, page key and open switch in the app's own
// CommandLineHelp.cs and OpenSwitches.cs must be on the Command Line page, so a new switch can't be left off the website.
test("the Command Line page names every switch, page key and open switch the Windows app knows", () => {
  const util = join(dirname(fileURLToPath(import.meta.url)), "..", "..", "source", "src", "KodiakCleaner.Core", "Util");
  let help, open;
  try {
    help = readFileSync(join(util, "CommandLineHelp.cs"), "utf8") + readFileSync(join(util, "CommandLineHelp.Tools.cs"), "utf8");
    open = readFileSync(join(util, "OpenSwitches.cs"), "utf8");
  } catch {
    return; // The website copied on its own, without the app's source beside it.
  }
  const t = text(main(page("/command-line/index.html")));
  const unescape = (s) => s.replace(/\\"/g, '"').replace(/\\\\/g, "\\");
  const usages = [...help.matchAll(/new\("[\w-]+", new\[\]\s*\{([^}]*)\}/g)]
    .flatMap((m) => [...m[1].matchAll(/"((?:[^"\\]|\\.)*)"/g)].map((u) => unescape(u[1])));
  assert.ok(usages.length >= 14, `found only ${usages.length} usage lines in CommandLineHelp.cs`);
  for (const u of usages) assert.ok(t.includes(u), `Command Line page is missing the app's usage: ${u}`);
  const keys = [...help.matchAll(/new\("([a-z]+)", "(?:Settings > )?[^"]+"\)/g)].map((m) => m[1]);
  assert.ok(keys.length >= 35, `found only ${keys.length} page keys`);
  for (const k of keys) assert.ok(t.includes(`--page=${k} `), `Command Line page is missing --page=${k}`);
  for (const [, name] of open.matchAll(/\("(\w+)", OpenMode\./g)) assert.ok(t.includes(`--${name}`), `Command Line page is missing --${name}`);
  for (const code of [...help.matchAll(/new\((\d), "/g)].map((m) => m[1])) assert.match(main(page("/command-line/index.html")), new RegExp(`<li><code>${code}</code>`), `exit code ${code}`);
});
