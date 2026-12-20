#!/usr/bin/env python3
"""Source checks that don't need a Mac: Title Case, colors only in the theme files, no network code, A to Z lists
and Settings cards.

Run: python3 tests/check_source.py   (build.sh test runs it too)
"""

import re
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
SOURCES = ROOT / "Sources"
THEME_FILES = {"Themes.swift", "WindowLook.swift", "Theme.swift", "LiquidAccent.swift"}

SMALL_WORDS = {"a", "an", "and", "as", "at", "but", "by", "for", "from", "in", "into", "nor", "of", "on", "or", "per",
               "the", "to", "vs", "via", "with"}
# Phrasal verbs whose small word is part of the verb and so capitalized ("Look Into It", as Windows' Is This Normal?).
PHRASAL_VERBS = {("look", "into"), ("run", "on"), ("turn", "on"), ("turn", "off")}
# Names that keep their own spelling.
LOWERCASE_NAMES = {"npm", "pip", "macOS", "e.g", "cron", "zsh", "eyJpZCI6Ij"}

# Calls and labels whose text is a title, label, button, option or chip. Sentences (WarnBox, Caption, Text) aren't.
TITLE_PATTERNS = [
    r'\bButton\("([^"\\]+)"',
    r'\bLabel\("([^"\\]+)"',
    r'\bToggle\("([^"\\]+)"',
    r'\bPageHeader\(title: "([^"\\]+)"',
    r'\bCard\(title: "([^"\\]+)"',
    r'\bSwitchRow\(title: "([^"\\]+)"',
    r'\bChip\(text: "([^"\\]+)"',
    r'\bDialogRequest\(title: "([^"\\]+)"',
    r'\bconfirm: "([^"\\]+)"',
    r'\bcancel: "([^"\\]+)"',
    r'\bmodel\.tell\("([^"\\]+)"',
    r'\(\s*"[a-z]+",\s*"([^"\\]+)"\)',             # ("key", "Label") options and sort choices
    r'\.(?:turnedOff|turnedOn|removed): "([^"\\]+)"',
    r'Text\("([^"\\]+)"\)\.font\(theme\.body\(1[13], weight: \.(?:semibold|bold)\)\)',  # headings and labels
]


def title_problems(text):
    words = re.findall(r"[A-Za-z][A-Za-z'’.-]*", text)
    bad = []
    for index, word in enumerate(words):
        bare = word.strip(".'’-")
        if not bare or bare in LOWERCASE_NAMES or word in LOWERCASE_NAMES:
            continue
        small = bare.lower() in SMALL_WORDS and 0 < index < len(words) - 1
        if small and (words[index - 1].lower(), bare.lower()) in PHRASAL_VERBS:
            small = False
        if small:
            if bare != bare.lower():
                bad.append(word)
        elif bare[0].islower():
            bad.append(word)
    return bad


def swift_files():
    return sorted(SOURCES.rglob("*.swift"))


def check_title_case(errors):
    checked = 0
    for path in swift_files():
        text = path.read_text(encoding="utf-8")
        for pattern in TITLE_PATTERNS:
            for match in re.finditer(pattern, text):
                value = match.group(1)
                checked += 1
                bad = title_problems(value)
                if bad:
                    line = text.count("\n", 0, match.start()) + 1
                    errors.append(f"Not Title Case: {value!r} ({', '.join(bad)}) in {path.name}:{line}")
    # Feature names, group names and Triggers groups are titles too.
    core = (SOURCES / "KodiakCleaner" / "HomeAbout.swift").read_text(encoding="utf-8")
    for name in re.findall(r'^\s*\("([^"]+)", "', core, flags=re.M):
        checked += 1
        if title_problems(name):
            errors.append(f"Not Title Case: feature {name!r}")
    triggers = (SOURCES / "KodiakCore" / "Triggers.swift").read_text(encoding="utf-8")
    block = triggers[triggers.index("groupNames"):triggers.index("groupBlurbs")]
    for name in re.findall(r': "([^"]+)"', block):
        checked += 1
        if title_problems(name):
            errors.append(f"Not Title Case: Triggers group {name!r}")
    if checked < 100:
        errors.append(f"Title Case check found only {checked} labels; the patterns may be out of date")
    return checked


def check_colors(errors):
    """Every color comes from Themes.swift (values) through Theme.swift (SwiftUI colors)."""
    hex_color = re.compile(r'"#[0-9A-Fa-f]{6}"|"rgba\(')
    system_color = re.compile(r'\bColor\.(red|blue|green|white|black|gray|grey|orange|yellow|pink|purple|accentColor|primary|secondary)\b'
                              r'|\.foregroundStyle\(\.(red|blue|green|white|black|gray|orange|yellow|pink|purple|primary|secondary|tint)\)'
                              r'|\bColor\((?:red|\.sRGB|nsColor|hue|white)')
    for path in swift_files():
        if path.name in THEME_FILES:
            continue
        for number, line in enumerate(path.read_text(encoding="utf-8").splitlines(), 1):
            if hex_color.search(line) or system_color.search(line):
                errors.append(f"Color outside the theme files: {path.name}:{number}: {line.strip()}")


def check_no_network(errors):
    """Kodiak Cleaner never goes online by itself: no networking code anywhere but UpdateCheck.swift (Check for Updates,
    2026-12-10: only on click or the once-a-day switch, only kodiakcleaner.app) and UsageReport.swift (Send Usage Report /
    Send Log Report, 2026-12-11: only after the person reads the report and presses Send). Links open in the person's browser.
    NetworkTest.swift (2026-12-15) only pings and looks up one name, on click, through /sbin/ping and getaddrinfo."""
    banned = re.compile(r"\b(URLSession|URLRequest|NWConnection|NWPathMonitor|CFNetwork|WKWebView|Data\(contentsOf: URL\(string)")
    for path in swift_files():
        if path.name in ("UpdateCheck.swift", "UsageReport.swift"):
            continue
        for number, line in enumerate(path.read_text(encoding="utf-8").splitlines(), 1):
            if banned.search(line):
                errors.append(f"Network code: {path.name}:{number}: {line.strip()}")


def check_features_sorted(errors):
    core = (SOURCES / "KodiakCleaner" / "HomeAbout.swift").read_text(encoding="utf-8")
    block = core[core.index("let features"):core.index("struct HomeView")]
    names = re.findall(r'^\s*\("([^"]+)", "', block, flags=re.M)
    if names != sorted(names, key=str.lower):
        errors.append(f"Getting Started features aren't A to Z: {names}")


def check_settings_sorted(errors):
    """Settings cards A to Z on every page with Reset last, and switches A to Z inside each card (Ted, 0.8.3).
    Supporter's Free and Supporter cards sit side by side as one comparison, placed by "Free"."""
    text = (SOURCES / "KodiakCleaner" / "SettingsView.swift").read_text(encoding="utf-8")
    pages = re.split(r"^private struct (\w+Settings): View \{", text, flags=re.M)
    checked = 0
    for name, body in zip(pages[1::2], pages[2::2]):
        cards = re.findall(r'\bCard\(title: "([^"]+)"', body)
        if name == "SupporterSettings" and cards[:2] == ["Free", "Supporter"]:
            cards = cards[:1] + cards[2:]
        resets = [card for card in cards if card.lower().startswith("reset")]
        if resets and cards[-1] != resets[-1]:
            errors.append(f"{name}: the Reset card must be last: {cards}")
        cards = [card for card in cards if card not in resets]
        # Sidebar sits last on the Tools page, as on Windows and Linux (Ted, 2026-12-16).
        if name == "ToolsSettings" and cards and cards[-1] == "Sidebar":
            cards = cards[:-1]
        if cards != sorted(cards, key=str.lower):
            errors.append(f"{name}: cards aren't A to Z: {cards}")
        for chunk in re.split(r"\bCard\(title: ", body):
            rows = re.findall(r'\bSwitchRow\(title: "([^"]+)"', chunk)
            # A card's own on/off switch, named like the card (Game Mode, Night Light), leads; its sub-settings follow A to Z.
            card = re.match(r'"([^"]+)"', chunk)
            if rows and card and rows[0] == card.group(1):
                rows = rows[1:]
            if rows != sorted(rows, key=str.lower):
                errors.append(f"{name}: switches aren't A to Z: {rows}")
        checked += 1
    if checked < 6:
        errors.append(f"Settings order check found only {checked} pages; the pattern may be out of date")


def check_docs(errors):
    for name in ("CHANGELOG.md", "PRIVACY.md", "terms-of-use.md", "LICENSE", "packaging/ReadMe.md", "README.md", "CLAUDE.md"):
        if not (ROOT / name).is_file():
            errors.append(f"Missing {name}")
    for name in ("README.md", "PRIVACY.md", "terms-of-use.md", "packaging/ReadMe.md", "CHANGELOG.md"):
        path = ROOT / name
        if path.is_file():
            text = path.read_text(encoding="utf-8")
            for dash in ("\u2013", "\u2014"):
                if dash in text:
                    errors.append(f"{name} has an en or em dash; use a plain hyphen")


def check_no_email(errors):
    """Ted's email address is never in the app or its docs; contact goes through the website's contact form."""
    address = ("ttabakagroup" + "@").encode()
    for path in sorted(ROOT.rglob("*")):
        parts = set(path.relative_to(ROOT).parts)
        if not path.is_file() or parts & {".git", ".build", "dist"}:
            continue
        try:
            data = path.read_bytes().lower()
        except OSError:
            continue
        if address in data:
            errors.append(f"Email address in {path.relative_to(ROOT)}; use the contact form link instead")


def check_button_room(errors):
    """Room between buttons (Ted, 2026-12-20, as Windows' SpacingTests): a row holding two or more buttons sits 12 apart, and About
    offers Report a Problem right under Check for Updates."""
    import re
    for path in swift_files():
        text = path.read_text()
        for m in re.finditer(r"HStack\((?:alignment: [.\w]+, )?spacing: ([1-9]|1[01])\) \{", text):
            i, depth = m.end(), 1
            while depth and i < len(text):
                depth += (text[i] == "{") - (text[i] == "}")
                i += 1
            inner = re.sub(r"(VStack|HStack|Menu|ForEach)[^{]*\{(?:[^{}]|\{[^{}]*\})*\}", "", text[m.end():i])
            if len(re.findall(r"\bButton\(|\bButton \{", inner)) >= 2:
                line = text[:m.start()].count("\n") + 1
                errors.append(f"{path.name}:{line}: buttons side by side sit 12 apart (HStack(spacing: 12))")
    about = (ROOT / "Sources" / "KodiakCleaner" / "HomeAbout.swift").read_text()
    body = about[about.index("struct AboutView"):]
    if not (body.index("UpdateButtonView()") < body.index("ReportProblemCard()") < body.index('Card(title: "Your Plan")')):
        errors.append("About: Report a Problem goes right under Check for Updates")


def main():
    errors = []
    check_button_room(errors)
    labels = check_title_case(errors)
    check_colors(errors)
    check_no_network(errors)
    check_features_sorted(errors)
    check_settings_sorted(errors)
    check_docs(errors)
    check_no_email(errors)
    # Search Settings' index must list what SettingsView.swift shows (tools/make_settings_index.py).
    import os, subprocess
    tool = os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))), "tools", "make_settings_index.py")
    if subprocess.run([sys.executable, tool, "--check"]).returncode != 0:
        errors.append("SettingsIndex.swift is out of date: run python3 tools/make_settings_index.py")
    if errors:
        print("\n".join(errors))
        print(f"{len(errors)} problem(s)")
        return 1
    print(f"Source checks passed ({labels} labels in Title Case, colors only in the theme files, no network code).")
    return 0


if __name__ == "__main__":
    sys.exit(main())
