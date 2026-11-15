// Structured data (schema.org JSON-LD) that search engines read to understand the site.
// Only facts the site already states: no ratings, reviews or prices other than free.
const site = (ctx) => ctx.cfg.siteUrl.replace(/\/$/, "");

export const author = (ctx) => ({ "@type": "Person", name: "Ted Tabaka", url: ctx.cfg.homepage });

const plain = (html) => html.replace(/<[^>]+>/g, "").replace(/&gt;/g, ">").replace(/&lt;/g, "<").replace(/&quot;/g, '"').replace(/&#39;/g, "'").replace(/&amp;/g, "&").replace(/\s+/g, " ").trim();

// One edition of the app: "windows", "mac" or "linux".
export function softwareApp(ctx, edition) {
  const s = site(ctx);
  const ed = {
    windows: { name: "Kodiak Cleaner", os: "Windows 10, Windows 11", r: ctx.latest, page: "/", shot: "cleaner.png", req: "64-bit Windows 10 or 11" },
    mac: { name: "Kodiak Cleaner for Mac", os: "macOS 26", r: ctx.macLatest, page: "/mac/", shot: "mac-cleaner-honey-light.png", req: "macOS 26 or newer" },
    linux: { name: "Kodiak Cleaner for Linux", os: "Linux", r: ctx.linuxLatest, page: "/linux/", shot: "linux-cleaner.png", req: "64-bit Linux with GTK 4" },
  }[edition];
  return {
    "@context": "https://schema.org",
    "@type": "SoftwareApplication",
    name: ed.name,
    url: s + ed.page,
    applicationCategory: "UtilitiesApplication",
    applicationSubCategory: "System Cleaner",
    operatingSystem: ed.os,
    softwareRequirements: ed.req,
    softwareVersion: ed.r.version,
    ...(ed.r.date ? { datePublished: ed.r.date } : {}),
    description: "A free, open source cleaner with no telemetry, no ads and no upsells.",
    image: `${s}/images/logo-512.png`,
    screenshot: `${s}/images/screens/${ed.shot}`,
    downloadUrl: `${s}/download/`,
    releaseNotes: edition === "windows" ? `${s}/changelog/` : s + ed.page,
    license: "https://opensource.org/licenses/MIT",
    isAccessibleForFree: true,
    offers: { "@type": "Offer", price: "0", priceCurrency: "USD" },
    author: author(ctx),
    publisher: author(ctx),
  };
}

export function website(ctx) {
  return {
    "@context": "https://schema.org",
    "@type": "WebSite",
    name: "Kodiak Cleaner",
    url: site(ctx) + "/",
    inLanguage: "en",
    publisher: author(ctx),
  };
}

// groups: [[groupName, [[question, answerHtml], ...]], ...]
export function faqPage(groups) {
  return {
    "@context": "https://schema.org",
    "@type": "FAQPage",
    mainEntity: groups.flatMap(([, list]) => list.map(([q, a]) => ({
      "@type": "Question",
      name: plain(q),
      acceptedAnswer: { "@type": "Answer", text: plain(a) },
    }))),
  };
}

// JSON-LD script tags for a page. "<" is escaped so the data can never close the tag.
export function jsonLdTags(list) {
  return (list || []).map((d) => `<script type="application/ld+json">${JSON.stringify(d).replace(/</g, "\\u003c")}</script>`).join("\n");
}
