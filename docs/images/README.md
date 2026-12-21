# README images

## `without-auto-compute-*.png` and `with-auto-compute-*.png`

The two images at the top of the [README](../../README.md), each in a dark and a light version (`-dark.png`, `-light.png`).
The README uses `<picture>` with `prefers-color-scheme`, so GitHub shows the one that matches the theme of whoever is
reading. They are shown side by side on a wide page and one below the other
on a narrow one (a phone, for example): the README gives both `<img>` the same fixed width, so they wrap when they do
not fit on one line.

They are not screenshots of a real app: they are generated from
[`generate-before-after.py`](generate-before-after.py), which renders the example (code samples, titles, captions and the
"for free" card) as HTML. The code samples are shown as a diff: lines starting with `-` are red, `+` are green and a space
is context.

### To update them

1. **Edit the constants** at the top of `generate-before-after.py` (`LEFT`, `RIGHT`, the titles, captions and `CARD_ITEMS`).
   If the example changes, also update the `alt` texts in the README, and keep the example in line with the README text.

2. **One-time setup** (needs Python 3 and Chrome; the images are rendered with Playwright):

   ```bash
   python3 -m venv /tmp/pw && /tmp/pw/bin/pip install playwright
   ```

   Without Chrome, run `/tmp/pw/bin/playwright install chromium` and drop `--chrome` below.

3. **Generate the PNGs.** They are rendered at 2x with a **transparent background** and no outer margin (and GitHub's own
   dark and light colors, see `THEMES` in the script). Each is `PAGE_WIDTH` x `SCALE` pixels wide; the README shows them with
   `width="<PAGE_WIDTH>"`, so change them together. Keep two times `PAGE_WIDTH` below the width of the README column
   (about 830 px), or the images stop fitting side by side.

   ```bash
   /tmp/pw/bin/python docs/images/generate-before-after.py --png-dir docs/images --chrome
   ```

   Both images come out with the same height (the "for free" card stretches), because the browser aligns inline images
   by their bottom edge and a shorter one would sit lower. To look at the HTML itself, run it without `--png-dir`: it prints the paths of the files it wrote (in the temp directory).

4. **Update the text version.** The `alt` of the images holds the same content as text (the code samples as diffs, the
   usage and the "for free" list), so it can be read by screen readers and by agents, which cannot see images. The script
   writes the whole `<p>` block of the README, with the `<picture>` elements and their `alt`, from the same constants:

   ```bash
   python3 docs/images/generate-before-after.py --markdown
   ```

   Replace the `<p align="center">` block of the README with the output. It has no blank lines on purpose: in Markdown a
   blank line ends the HTML block.

5. **Look at the result** before committing, the dark images on a dark background and the light ones on a white one: nothing cut off, and the text readable at the size the README shows them (the code is about 10 px, so do not make it
   smaller).

The generated HTML is not committed; only the PNGs and the script are.
