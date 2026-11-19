#!/usr/bin/env python3
"""Adds tabular digits (the OpenType 'tnum' feature) to a Fredoka face, in place.

Fredoka's own digits are proportional: "1" is about two thirds as wide as "0", so counters, sizes and times jump
sideways while they change. This adds zero.tf ... nine.tf, each a copy of the digit centered in the width of the
widest digit, and a 'tnum' feature that swaps them in. The app asks for it with Typography.NumeralAlignment="Tabular"
on every window, the website with font-variant-numeric: tabular-nums. Ordinary digits are unchanged.
The OFL allows modified versions; Fredoka declares no Reserved Font Name.

    python3 tools/design/add_tabular_digits.py src/KodiakCleaner.App/Assets/Fonts/Fredoka-Regular.ttf ...
"""
import sys
from fontTools.ttLib import TTFont
from fontTools.ttLib.tables import _g_l_y_f
from fontTools.ttLib.tables import otTables as ot

NAMES = ["zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine"]


def add(path):
    font = TTFont(path)
    cmap = font.getBestCmap()
    digits = [cmap[ord("0") + i] for i in range(10)]
    if any(g.endswith(".tf") for g in font.getGlyphOrder()):
        print(f"{path}: already has tabular digits")
        return
    hmtx, glyf = font["hmtx"], font["glyf"]
    width = max(hmtx[g][0] for g in digits)
    order = list(font.getGlyphOrder())
    new = []
    for name, g in zip(NAMES, digits):
        adv, lsb = hmtx[g]
        shift = round((width - adv) / 2)
        comp = _g_l_y_f.GlyphComponent()
        comp.glyphName, comp.x, comp.y = g, shift, 0
        comp.flags = 0x0004  # ROUND_XY_TO_GRID
        glyph = _g_l_y_f.Glyph()
        glyph.numberOfContours = -1
        glyph.components = [comp]
        tf = f"{name}.tf"
        glyf[tf] = glyph
        hmtx[tf] = (width, lsb + shift)
        new.append((g, tf))
    full = list(order) + [tf for _, tf in new if tf not in order]
    font.setGlyphOrder(full)
    glyf.glyphOrder = full
    for _, tf in new:
        glyf[tf].recalcBounds(glyf)
    if "hdmx" in font: del font["hdmx"]
    if "LTSH" in font: del font["LTSH"]
    font["maxp"].numGlyphs = len(font.getGlyphOrder())
    if "post" in font and font["post"].formatType == 2.0:
        font["post"].extraNames = getattr(font["post"], "extraNames", [])
    add_tnum(font, dict(new))
    font.save(path)
    print(f"{path}: tabular width {width}")


def add_tnum(font, mapping):
    """Appends a single-substitution lookup and a 'tnum' feature to the existing GSUB, keeping every other feature."""
    gsub = font["GSUB"].table
    sub = ot.SingleSubst()
    sub.Format = 2
    sub.mapping = mapping
    lookup = ot.Lookup()
    lookup.LookupType, lookup.LookupFlag, lookup.SubTable = 1, 0, [sub]
    lookup.SubTableCount = 1
    gsub.LookupList.Lookup.append(lookup)
    gsub.LookupList.LookupCount = len(gsub.LookupList.Lookup)
    feature = ot.Feature()
    feature.FeatureParams = None
    feature.LookupListIndex = [len(gsub.LookupList.Lookup) - 1]
    feature.LookupCount = 1
    record = ot.FeatureRecord()
    record.FeatureTag, record.Feature = "tnum", feature
    records = gsub.FeatureList.FeatureRecord
    assert all(r.FeatureTag < "tnum" for r in records), "feature list must stay sorted; insert and remap instead"
    records.append(record)
    gsub.FeatureList.FeatureCount = len(records)
    index = len(records) - 1
    for script in gsub.ScriptList.ScriptRecord:
        systems = [script.Script.DefaultLangSys] + [l.LangSys for l in script.Script.LangSysRecord]
        for ls in systems:
            if ls is None: continue
            ls.FeatureIndex.append(index)
            ls.FeatureCount = len(ls.FeatureIndex)


if __name__ == "__main__":
    for p in sys.argv[1:]:
        add(p)
