"""Report 8-bit PNG saturation in fixed EnvironmentChecks windows, without a quality gate.

Run with Python and Pillow. Coordinates are half-open on the 960x540 reference.
Windows include background, so percentages describe screen area, not surface coverage.
"""
import argparse
from pathlib import Path

from PIL import Image, ImageChops


DEFAULT = Path(__file__).resolve().parents[2] / "Builds/RecoveryPrototype/EnvironmentChecks"
PROP = (550, 315, 760, 460)  # above trail HUD, excludes left lamp and watermark
LEAVES = (345, 265, 600, 440)
GROUPS = (
    ("right prop", PROP, ("dark-off", "dark-lit", "underwater-off", "underwater-lit",
                          "shore", "trail-hud")),
    ("left lamp", (210, 345, 380, 460), ("dark-off", "dark-lit")),
    ("foreground", LEAVES, ("night-ferns", "ambush", "grove")),
    ("same frame left", (60, 265, 315, 440), ("night-ferns", "ambush", "grove")),
    ("road control", LEAVES, ("beam-off", "beam-red", "beam-white")),
)


def measure(region):
    red, green, blue = region.convert("RGB").split()
    low = ImageChops.darker(ImageChops.darker(red, green), blue)
    high = ImageChops.lighter(ImageChops.lighter(red, green), blue)
    white = low.point([0] * 255 + [255])
    return white, sum(low.histogram()[250:]), high.histogram()[255], green.histogram()[255]


def main(folder):
    size = None
    prop_masks = {}
    for label, rect, names in GROUPS:
        for name in names:
            path = folder / f"environment-{name}.png"
            with Image.open(path) as frame:
                size = size or frame.size
                w, h = frame.size
                if size != frame.size or w * 9 != h * 16 or frame.format != "PNG":
                    raise ValueError(f"Expected matching 16:9 PNGs, got {path} {frame.size}")
                box = tuple(round(v * w / 960) for v in rect)
                region = frame.crop(box)
            if name == names[0]:
                area = region.width * region.height
                print(f"{label} at {size}, {box}, {area} px")
            white, near, any_max, green = measure(region)
            count = white.histogram()[255]
            print(f"  {name:16} RGB=255 {count:5} ({count/area:6.2%})  "
                  f"RGB>=250 {near:5}  any=255 {any_max:5} ({any_max/area:6.2%})  G=255 {green:5}")
            if rect == PROP:
                prop_masks[name] = white

    common = prop_masks["dark-lit"]
    for name in ("shore", "trail-hud", "underwater-lit"):
        common = ImageChops.darker(common, prop_masks[name])
    off = ImageChops.lighter(prop_masks["dark-off"], prop_masks["underwater-off"])
    print("Right window RGB=255 at identical coordinates in all four lit views and neither off view:",
          ImageChops.subtract(common, off).histogram()[255])


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("folder", type=Path, nargs="?", default=DEFAULT)
    main(parser.parse_args().folder)
