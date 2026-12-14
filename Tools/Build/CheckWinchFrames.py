"""Offline guest --hook PNG review, calibrated on 6dcb86a8 at 960x540.

python -B Tools/Build/CheckWinchFrames.py <closed driver-pair-UUID folder> --self-test

Requires Pillow. Checks row layout and visible ink, not spelling, key identity
or animation. A straight gold line near the aim point is visual evidence only.
The paired metadata check independently validates the actual cable endpoints.
Loose and released layouts are equivalent. File hashes protect recorded order,
but pixels alone cannot distinguish those two phases or authenticate a capture.
"""
import argparse
import json
from pathlib import Path
import sys

from PIL import Image

sys.dont_write_bytecode = True
sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "Multiplayer"))
import driver_pair


SIZE = (960, 540)
# Prompt y=581,620,659 in the 1280x720 HUD. Top-left PNG coordinates.
ROWS = {"winch": 436, "grip": 465, "release": 494}
WORLD = (0, 75, 960, 418)  # exclude fixed HUD bands, never assume truck placement


def require(ok, reason):
    if not ok:
        raise ValueError(reason)


def check_row(image, row, expected):
    pixels = image.load()
    y = ROWS[row]
    stripe = 0
    ink = []
    for x in range(253, 700):
        for j in range(y, y + 25):
            r, g, b = pixels[x, j]
            if x < 256 and r >= 230 and 150 <= g <= 196 and 32 <= b <= 80:
                stripe += 1
            if x >= 265 and min(r, g, b) >= 120 and 0 <= r-b <= 50 and abs(r-g) <= 20:
                ink.append(x)
    if not expected:
        require(stripe < 6 and len(ink) < 20, f"stale {row} row")
        return
    # The current mono face advances ~6.95 pixels at the 15-point prompt size.
    # Refuse the alternate font sizes instead of misclassifying them as clipping.
    require(len(expected) <= 66, f"unsupported smaller font in {row}")
    require(stripe >= 28 and len(ink) >= 5 * len(expected), f"missing {row} stripe or ink")
    require(ink[0] <= 270 and abs(ink[-1] - 264 - len(expected)*6.95) <= 8,
            f"wrong {row} span")
    # Require visible ink in each expected word, including the trailing release
    # binding. This does not compare glyph shapes or approve the wording.
    for i, char in enumerate(expected):
        if not char.isspace():
            left = 265 + i * 6.95
            require(any(left-1 <= x <= left+7 for x in ink), f"missing {row} ink near column {i}")


def gold_points(image):
    pixels = image.load()
    points = []
    x0, y0, x1, y1 = WORLD
    for y in range(y0, y1):
        for x in range(x0, x1):
            r, g, b = pixels[x, y]
            if r > 170 and .67*r < g < .80*r and .13*r < b < .26*r:
                points.append((x, y))
    return points


def cable(image, expected):
    # Fit along the larger image-space axis. Either slope and either direction
    # work. A blob, disconnected fragments or HUD amber must not pass as cable.
    points = gold_points(image)
    if not expected:
        require(len(points) < 60, "unexpected cable-colored pixels")
        return 0, len(points)
    require(len(points) >= 300, "missing cable")
    require(min((x-480)**2 + (y-270)**2 for x, y in points) < 120**2, "cable misses aimed area")
    xs, ys = zip(*points)
    if max(ys)-min(ys) > max(xs)-min(xs):
        xs, ys = ys, xs
    span = max(xs)-min(xs)+1
    require(span >= 150 and len(set(xs)) >= .98*span, "short or broken cable")
    require(1.5 <= len(points)/span <= 18, "unexpected cable thickness")
    mx, my = sum(xs)/len(xs), sum(ys)/len(ys)
    slope = sum((x-mx)*(y-my) for x, y in zip(xs, ys))/sum((x-mx)**2 for x in xs)
    require(max(abs(y-my-slope*(x-mx)) for x, y in zip(xs, ys)) < 12, "scattered cable pixels")
    return span, len(points)


def operation(frame, keys):
    if frame["gap"] <= 3.5:
        return keys["secure"] + " Secure when stopped"
    return "Hold " + keys["reel"] + " Reel when stopped"


def inspect(image, frame, keys):
    require(image.size == SIZE, "only aimed 960x540 guest captures supported")
    hooked = frame["phase"] == "hooked"
    action = operation(frame, keys)
    check_row(image, "winch", "WINCH   /   " + frame["status"] if hooked else "")
    check_row(image, "grip", frame["prompt"] if not hooked else "")
    check_row(image, "release", action + "   " + keys["release"] + " Release hook" if hooked else "")
    return cable(image, hooked)


def negatives(images, frames, keys):
    # Work on copies after verifying the closed manifest so failures exercise
    # the pixel predicates, not just a changed file digest.
    count = 0

    def reject(image, phase, name):
        nonlocal count
        try:
            inspect(image, frames[phase], keys)
        except ValueError:
            count += 1
            return
        raise ValueError("negative control passed: " + name)

    for phase in images:
        reject(Image.new("RGB", SIZE), phase, "blank " + phase)
        other = "loose" if phase == "hooked" else "hooked"
        reject(images[other], phase, "swap " + phase)
    for row, y in ROWS.items():
        phase = "loose" if row == "grip" else "hooked"
        other = "hooked" if phase == "loose" else "unhooked"
        edited = images[other].copy()
        box = (253, y, 706, y+25)
        edited.paste(images[phase].crop(box), box)
        reject(edited, other, "stale " + row)
        for left in (253, 265):
            edited = images[phase].copy()
            edited.paste((8, 19, 21), (left, y, 706, y+25))
            reject(edited, phase, "missing " + row)
    edited = images["hooked"].copy()
    cut = 265 + round(len(operation(frames["hooked"], keys)) * 6.95)
    edited.paste((8, 19, 21), (cut, 494, 706, 519))
    reject(edited, "hooked", "missing release half")
    for dest, src in (("hooked", "loose"), ("unhooked", "hooked")):
        edited = images[dest].copy()
        edited.paste(images[src].crop(WORLD), WORLD)
        reject(edited, dest, "wrong cable " + dest)
    edited = images["hooked"].copy()
    edited.paste(images["loose"].crop(WORLD), WORLD)
    edited.paste((232, 171, 43), (450, 240, 510, 300))
    reject(edited, "hooked", "gold blob")
    edited = images["hooked"].copy()
    points = gold_points(edited)
    axis = max(zip(*points), key=lambda coords: max(coords)-min(coords))
    middle = (min(axis)+max(axis))/2
    for point, value in zip(points, axis):
        if abs(value-middle) < 12:
            edited.putpixel(point, (0, 0, 0))
    reject(edited, "hooked", "broken cable")
    print(f"PASS {count} in-memory negative controls")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("folder", type=Path)
    parser.add_argument("--self-test", action="store_true")
    args = parser.parse_args()
    root = args.folder.resolve()
    driver_pair.verify(root, require_hook=True)  # read-only closed evidence route
    keys = json.loads((root / "guest.json").read_bytes())["hook"]
    frames = {r["phase"]: r for r in keys["frames"]}  # last settled frame per phase
    images = {}
    for phase in driver_pair.HOOK_PHASES:
        with Image.open(root / f"guest.{phase}.png") as image:
            images[phase] = image.convert("RGB")
        span, area = inspect(images[phase], frames[phase], keys)
        rows = "winch + operation/release" if phase == "hooked" else "grip/hook"
        print(f"PASS {phase} frame {frames[phase]['frame']} {rows}, cable span {span}px, area {area}px")
    if args.self_test:
        negatives(images, frames, keys)
    print("Visual structure only. Review exact text and key labels separately.")


if __name__ == "__main__":
    try:
        main()
    except (OSError, KeyError, ValueError, TypeError) as error:
        sys.exit(f"FAIL: {error}")
