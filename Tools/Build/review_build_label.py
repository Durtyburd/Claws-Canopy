"""Inspect an existing 720p lobby capture set with Pillow, without launching Unity.

python Tools/Build/review_build_label.py path/to/prefix_menu-start.png [--crop review.png]
Compare the displayed timestamp and ID manually with the build that produced the
frames. Matching pixels alone cannot establish the characters or package identity.
"""

import argparse
from collections import Counter
from pathlib import Path

from PIL import Image


# SessionMenus.Lobby.Draw reference coordinates. Right and bottom are exclusive.
LABEL = (810, 615, 1210, 645)
FOOTER = (48, 560, 1280, 720)
SUFFIX = "_menu-start.png"


def luminance(rgb):
    def linear(byte):
        v = byte / 255
        return v / 12.92 if v <= 0.04045 else ((v + 0.055) / 1.055) ** 2.4

    return sum(linear(v) * weight for v, weight in zip(rgb, (0.2126, 0.7152, 0.0722)))


def describe(region):
    # The label sits on a flat dark silhouette. Use the two dominant exact
    # colors, excluding antialiasing from the foreground/background estimate.
    colors = Counter({rgb: n for n, rgb in region.getcolors(region.width * region.height)})
    if len(colors) < 2:
        raise ValueError("uniform label region")
    (bg, count), (ink, _) = colors.most_common(2)
    if count <= region.width * region.height / 2 or luminance(ink) <= luminance(bg):
        raise ValueError("no dominant dark background with lighter text")
    ratio = (luminance(ink) + 0.05) / (luminance(bg) + 0.05)
    cutoff = (bg[1] + ink[1]) / 2
    bounds = region.getchannel("G").point(lambda v: 255 if v > cutoff else 0).getbbox()
    if not bounds:
        raise ValueError("no detectable foreground")
    left, top, right, bottom = bounds
    print(f"  ink {ink} on {bg}, estimated contrast {ratio:.2f}:1, "
          f"bounds x={LABEL[0]+left}..{LABEL[0]+right-1} y={LABEL[1]+top}..{LABEL[1]+bottom-1}")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("start", type=Path)
    parser.add_argument("--crop", type=Path, help="New PNG of original footer pixels in Start/Join/Back order")
    args = parser.parse_args()
    if not args.start.name.endswith(SUFFIX):
        parser.error("supply a timestamped _menu-start.png")
    prefix = args.start.name[:-len(SUFFIX)]
    footers = []
    first = None
    issues = []
    for page in ("start", "join", "back"):
        path = args.start.with_name(f"{prefix}_menu-{page}.png")
        print(path)
        try:
            with Image.open(path) as frame:
                if frame.size != (1280, 720):
                    raise ValueError(f"expected native 1280x720, found {frame.size}")
                region = frame.crop(LABEL).convert("RGB")
                describe(region)
                if first is None:
                    first = region.tobytes()
                elif first != region.tobytes():
                    issues.append(f"{page}: label pixels changed")
                footers.append(frame.crop(FOOTER).convert("RGB"))
        except (OSError, ValueError) as error:
            issues.append(f"{page}: {error}")
    if args.crop and len(footers) == 3:
        width, height = footers[0].size
        sheet = Image.new("RGB", (width, height * 3))
        for row, footer in enumerate(footers):
            sheet.paste(footer, (0, row * height))
        with args.crop.open("xb") as output:
            sheet.save(output, format="PNG")
    if issues:
        raise SystemExit("\n".join(issues))
    print("Identical label pixels across three pages. Verify text and ID visually.")


if __name__ == "__main__":
    main()
