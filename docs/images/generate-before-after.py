#!/usr/bin/env python3
"""Generates the images at the top of the README: without-auto-compute and with-auto-compute, each in a dark and a
light theme (-dark.png and -light.png), which the README switches between with <picture> and prefers-color-scheme.

Python 3 standard library only to write the HTML. To also render the PNGs (transparent background) it needs the
Playwright package. See docs/images/README.md.

    python3 docs/images/generate-before-after.py [output-directory]
    python3 docs/images/generate-before-after.py --png-dir docs/images [--chrome]
    python3 docs/images/generate-before-after.py --markdown

Edit the constants below to change the example or the texts. Lines of the code samples start with
"-" (removed, red), "+" (added, green) or " " (context).
"""
import html
import re
import sys
import tempfile
from pathlib import Path

# Each image is PAGE_WIDTH css px wide and rendered at SCALE x, so each PNG is PAGE_WIDTH * SCALE px wide. The README
# shows both images with width="PAGE_WIDTH": side by side when the page is wide enough, one below the other otherwise.
PAGE_WIDTH = 408
SCALE = 2

TITLE_LEFT = "Cart.cs without Auto Compute"
TITLE_RIGHT = "Cart.cs with Auto Compute"

CAPTION_LEFT = "<b>Five members</b> whose only job is to keep the total in sync."

LEFT = """\
-public void AddItem(Product product, int quantity)
-{
-    Items.Add(new CartItem(product, quantity));
-    UpdateTotal();
-}
-
-public void UpdateQuantity(CartItem item, int quantity)
-{
-    item.Quantity = quantity;
-    UpdateTotal();
-}
-
-public void RemoveItem(CartItem item)
-{
-    Items.Remove(item);
-    UpdateTotal();
-}
-
-public void ApplyCoupon(Coupon coupon)
-{
-    Coupon = coupon;
-    UpdateTotal();
-}
-
-private void UpdateTotal() =>
-    Total = Items.Sum(i => i.Quantity * i.Product.Price)
-        * (1 - (Coupon != null ? Coupon.Discount : 0m));"""

RIGHT = """\
+[AutoCompute(FromMember = nameof(CalculateTotal))]
 public decimal Total { get; protected set; }

+[Expressive]
+decimal CalculateTotal() =>
+    Items.Sum(i => i.Quantity * i.Product.Price)
+        * (1 - (Coupon != null ? Coupon.Discount : 0m));"""

TITLE_USAGE = "Total is updated after any operation"
USAGE = """\
 cart.Items.Add(new CartItem(product, 2));
 item.Quantity = 3;
 cart.Coupon = coupon;"""

CARD_TITLE = "And you get, for free"
# (bold lead, rest, kind): kind is "" or "experimental" or "more"
CARD_ITEMS = [
    ("Automatic updates", " on every SaveChanges: anything the calculation reads, related entities included", ""),
    ("Incremental updates", " for huge collections", ""),
    ("Consistency checker and fixer", ", with a web UI", ""),
    ("Migration backfill", ": SQL that fills the existing rows when a calculation changes", "experimental"),
    ("Recompute on access", ": reading a value right after a change returns the new one, before you save", "experimental"),
    ("", "Observers, deferred updates, computed navigations...", "more"),
]

# Everything below only renders the constants above.
KEYWORDS = {"void", "public", "private", "protected", "set", "get", "new", "decimal", "int", "nameof", "null"}
TYPES = {"Cart", "CartItem", "Product", "Coupon"}
TOKEN = re.compile(r"(//.*)|(\[[A-Za-z]+(?:\([^\]]*\))?\])|([A-Za-z_]\w*)|(\d+\.?\d*m?)|(.)", re.S)


def highlight(code):
    out = []
    for m in TOKEN.finditer(code):
        comment, attribute, word, number, other = m.groups()
        if comment:
            out.append(f'<span class="c">{html.escape(comment)}</span>')
        elif attribute:
            escaped = re.sub("nameof", '<span class="k">nameof</span>', html.escape(attribute))
            out.append(f'<span class="a">{escaped}</span>')
        elif word:
            is_call = code[m.end():m.end() + 1] == "(" and word[0].isupper()
            if word in KEYWORDS:
                out.append(f'<span class="k">{word}</span>')
            elif word in TYPES:
                out.append(f'<span class="t">{word}</span>')
            elif is_call:
                out.append(f'<span class="m">{word}</span>')
            else:
                out.append(html.escape(word))
        elif number:
            out.append(f'<span class="n">{number}</span>')
        else:
            out.append(html.escape(other))
    return "".join(out)


def rows(source):
    result = []
    for line in source.split("\n"):
        kind = {"-": "del", "+": "add"}.get(line[:1], "")
        sign = {"del": "−", "add": "+", "": " "}[kind]
        result.append(
            f'<div class="ln {kind}"><span class="g">{sign}</span>'
            f'<span class="code">{highlight(line[1:]) or "&nbsp;"}</span></div>')
    return "\n".join(result)


def card():
    items = []
    for lead, rest, kind in CARD_ITEMS:
        text = (f"<b>{lead}</b>" if lead else "") + html.escape(rest) + (" <em>(experimental)</em>" if kind == "experimental" else "")
        items.append(f'<li class="{"more" if kind == "more" else ""}">{text}</li>')
    return f'<div class="covered"><h3>{CARD_TITLE}</h3><ul>{"".join(items)}</ul></div>'


# GitHub's own dark and light palettes.
THEMES = {
    "dark": {
        "panel": "#0d1117", "line": "#2a3140", "bar": "#10151f", "sep": "#222a38", "text": "#e6edf3", "muted": "#9aa4b2",
        "soft": "#b4bdc9", "gutter": "#6e7681", "red": "#ff8b87", "green": "#6ee787",
        "del-bg": "rgba(248,81,73,.16)", "del-g": "rgba(248,81,73,.22)", "del-sign": "#ff7b72",
        "add-bg": "rgba(63,185,80,.16)", "add-g": "rgba(63,185,80,.24)", "add-sign": "#56d364",
        "kw": "#ff7b72", "type": "#79c0ff", "method": "#d2a8ff", "comment": "#8b949e", "attr": "#ffa657", "num": "#79c0ff",
        "check-bg": "rgba(63,185,80,.2)", "check": "#56d364",
    },
    "light": {
        "panel": "#ffffff", "line": "#d0d7de", "bar": "#f6f8fa", "sep": "#d8dee4", "text": "#1f2328", "muted": "#57606a",
        "soft": "#424a53", "gutter": "#6e7781", "red": "#cf222e", "green": "#1a7f37",
        "del-bg": "rgba(255,129,130,.2)", "del-g": "rgba(255,129,130,.32)", "del-sign": "#cf222e",
        "add-bg": "rgba(74,194,107,.2)", "add-g": "rgba(74,194,107,.32)", "add-sign": "#1a7f37",
        "kw": "#cf222e", "type": "#0550ae", "method": "#8250df", "comment": "#6e7781", "attr": "#953800", "num": "#0550ae",
        "check-bg": "rgba(26,127,55,.14)", "check": "#1a7f37",
    },
}

STYLE = """
*{box-sizing:border-box;margin:0}
html{zoom:__SCALE__}
html,body{margin:0}
body{background:transparent;font-family:-apple-system,BlinkMacSystemFont,"Segoe UI",Helvetica,Arial,sans-serif;padding:0;width:__WIDTH__px}
.col{display:flex;flex-direction:column;gap:10px}
.panel{background:var(--panel);border:1px solid var(--line);border-radius:8px;overflow:hidden}
.bar{padding:9px 14px;border-bottom:1px solid var(--sep);background:var(--bar);font-weight:600;font-size:14px;letter-spacing:.2px}
.left .bar{color:var(--red)} .right .bar{color:var(--green)}
.body{padding:8px 0;font-family:ui-monospace,"SF Mono",Menlo,Consolas,monospace;font-size:10.5px;line-height:1.6}
.ln{display:flex;padding:0 6px 0 0;min-height:17px;white-space:pre}
.g{width:20px;text-align:center;color:var(--gutter);flex:none}
.code{color:var(--text);padding-left:8px}
.del{background:var(--del-bg)} .del .g{color:var(--del-sign);background:var(--del-g)}
.add{background:var(--add-bg)} .add .g{color:var(--add-sign);background:var(--add-g)}
.k{color:var(--kw)} .t{color:var(--type)} .m{color:var(--method)} .c{color:var(--comment)} .a{color:var(--attr)} .n{color:var(--num)}
.cap{padding:11px 14px;border-top:1px solid var(--sep);color:var(--muted);font-size:13px;line-height:1.4;background:var(--bar)}
.cap b{color:var(--text)}
.cap code{font-family:ui-monospace,"SF Mono",Menlo,Consolas,monospace;font-size:12px;color:var(--text)}
.covered{background:var(--panel);border:1px solid var(--line);border-radius:8px;padding:12px 14px;display:flex;flex-direction:column}
.covered ul{padding:0;flex:1;display:flex;flex-direction:column;justify-content:space-evenly}
.covered.usage .body{padding:2px 0 4px}
.covered.usage .g{display:none}
.covered.usage .code{padding-left:0}
.covered.usage .ln{padding:0}
.covered h3{font-size:14px;color:var(--text);font-weight:600;margin-bottom:6px}
.covered li{list-style:none;color:var(--soft);font-size:12.5px;line-height:1.45;padding:3px 0 3px 26px;position:relative}
.covered li:before{content:"\u2713";position:absolute;left:0;top:3px;width:17px;height:17px;border-radius:50%;background:var(--check-bg);color:var(--check);font-size:11px;font-weight:700;text-align:center;line-height:17px}
.covered li.more{color:var(--comment);font-style:italic}
.covered li b{color:var(--text);font-weight:600}
.covered li em{color:var(--comment);font-size:11px}
"""


def page(inner, theme):
    variables = "".join(f"--{name}:{value};" for name, value in THEMES[theme].items())
    style = STYLE.replace("__SCALE__", str(SCALE)).replace("__WIDTH__", str(PAGE_WIDTH))
    return f'<!doctype html><html><head><meta charset="utf-8"><style>:root{{{variables}}}{style}</style></head><body>{inner}</body></html>'


def pages():
    """name -> html. The names are the file names of the PNGs, without extension."""
    left = (f'<div class="col"><div class="panel left"><div class="bar">{html.escape(TITLE_LEFT)}</div>'
            f'<div class="body">{rows(LEFT)}</div><div class="cap">{CAPTION_LEFT}</div></div></div>')
    right = (f'<div class="col"><div class="panel right"><div class="bar">{html.escape(TITLE_RIGHT)}</div>'
             f'<div class="body">{rows(RIGHT)}</div></div>'
             f'<div class="covered usage"><h3>{html.escape(TITLE_USAGE)}</h3>'
             f'<div class="body">{rows(USAGE)}</div></div>{card()}</div>')
    return {f"{name}-{theme}": page(inner, theme)
            for theme in THEMES for name, inner in (("without-auto-compute", left), ("with-auto-compute", right))}


def png_height(png):
    import struct
    return struct.unpack(">II", png.read_bytes()[16:24])[1]


def alt_texts():
    """The text version of the images, for their alt attribute: images cannot be read by screen readers or by agents,
    and this is the same content as the images (the code samples as diffs, as drawn)."""
    left = "\n".join([
        f"{TITLE_LEFT}: four methods that only exist to call UpdateTotal(), plus UpdateTotal() itself, "
        "all marked as removed (lines starting with -):", "", *LEFT.split("\n")])
    free = "\n".join(f"- {lead}{rest}" if lead else f"- {rest}" for lead, rest, kind in CARD_ITEMS)
    right = "\n".join([
        f"{TITLE_RIGHT}: the same behavior, declared once (added lines start with +):", "", *RIGHT.split("\n"), "",
        f"{TITLE_USAGE}:", "", *(line[1:] for line in USAGE.split("\n")), "",
        f"{CARD_TITLE}:", free])
    # No blank lines: in Markdown a blank line ends the HTML block that holds the alt attribute.
    keep = lambda text: "\n".join(line for line in text.split("\n") if line.strip())
    return keep(left), keep(right)


def markdown():
    """The block of the README with the two images (dark and light versions) and their alt text."""
    left, right = alt_texts()

    def picture(name, alt):
        escaped = html.escape(alt, quote=True)
        return (f'  <picture>\n    <source media="(prefers-color-scheme: dark)" srcset="docs/images/{name}-dark.png">\n'
                f'    <img src="docs/images/{name}-light.png" alt="{escaped}" width="{PAGE_WIDTH}" align="top">\n  </picture>')

    return ('<p align="center">\n' + picture("without-auto-compute", left) + "\n"
            + picture("with-auto-compute", right) + "\n</p>")


def render_pngs(html_files, png_dir, use_chrome):
    """Renders each page at SCALE x with a transparent background, cropped to its content.

    The README puts the images in one line, where the browser aligns them by their bottom edge, so a shorter image
    would sit lower. Both are rendered a second time with the height of the taller one (the "for free" card and the
    code panel stretch)."""
    from playwright.sync_api import sync_playwright

    with sync_playwright() as playwright:
        browser = playwright.chromium.launch(channel="chrome") if use_chrome else playwright.chromium.launch()

        def shoot(name, html_path, min_height=None):
            page = browser.new_page(viewport={"width": PAGE_WIDTH * SCALE, "height": 1000})
            page.goto(html_path.resolve().as_uri())
            if min_height:
                page.add_style_tag(content=f".col{{min-height:{min_height}px}}.covered{{flex:1}}.left{{flex:1;display:flex;flex-direction:column}}.left .body{{flex:1}}")
            png = png_dir / f"{name}.png"
            page.screenshot(path=str(png), full_page=True, omit_background=True)
            page.close()
            return png

        pngs = {name: shoot(name, path) for name, path in html_files.items()}
        tallest = max(png_height(png) for png in pngs.values()) / SCALE
        for name, path in html_files.items():
            png = shoot(name, path, tallest)
            print(png)
        browser.close()


if __name__ == "__main__":
    args = sys.argv[1:]
    if "--markdown" in args:
        print(markdown())
        sys.exit()
    use_chrome = "--chrome" in args
    png_dir = Path(args[args.index("--png-dir") + 1]) if "--png-dir" in args else None
    positional = [a for i, a in enumerate(args) if not a.startswith("--") and (i == 0 or args[i - 1] != "--png-dir")]
    out_dir = Path(positional[0]) if positional else Path(tempfile.gettempdir()) / "auto-compute-before-after"
    out_dir.mkdir(parents=True, exist_ok=True)
    files = {}
    for name, content in pages().items():
        files[name] = out_dir / f"{name}.html"
        files[name].write_text(content, encoding="utf-8")
        print(files[name])
    if png_dir:
        render_pngs(files, png_dir, use_chrome)
