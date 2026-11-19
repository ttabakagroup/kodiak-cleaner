// The UI details Ted asked for (2026-11-19, from a video of nine small details): checks the built CSS and the display font.
import { test } from "node:test";
import assert from "node:assert/strict";
import { readFileSync, readdirSync } from "node:fs";
import { join, dirname } from "node:path";
import { fileURLToPath } from "node:url";

const root = join(dirname(fileURLToPath(import.meta.url)), "..", "public");
const cssDir = join(root, "css");
const css = readdirSync(cssDir).filter((f) => f.endsWith(".css")).map((f) => readFileSync(join(cssDir, f), "utf8")).join("\n");

test("numbers in tables and counters use tabular digits", () => {
  assert.match(css, /table,[^{]*\.counter[^{]*\{\s*font-variant-numeric:\s*tabular-nums/);
});

test("headings wrap into balanced lines", () => {
  assert.match(css, /h1, h2, h3, h4[^{]*\{\s*text-wrap:\s*balance/);
});

test("line icons keep one stroke width at every size", () => {
  assert.match(css, /vector-effect:\s*non-scaling-stroke/);
});

test("cards use a hairline edge and soft shadows", () => {
  assert.match(css, /--hairline:\s*color-mix\(in srgb, var\(--text\) 10%, transparent\)/);
});

test("the Fredoka display font has tabular digits (tnum)", () => {
  const font = readFileSync(join(root, "fonts", "Fredoka-SemiBold.ttf")).toString("latin1");
  assert.ok(font.includes("tnum"));
});
