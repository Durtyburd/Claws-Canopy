"""Offline 960x540 guest delivery HUD regression. Requires Pillow.

python -B Tools/Build/CheckDeliveryFrames.py <delivery-pair-folder> [...] --self-test

Uses the closed pair verifier for provenance and accounting. Balance references
are thresholded text masks from 05cbae7f (contract) and aeec3f50 (base).
Prompt checks measure stripes, ink and extent. They do not approve wording.
Different fonts, balances, binding or screen size require separate review.
"""
import argparse
from hashlib import sha256
import json
from pathlib import Path
import sys

from PIL import Image

sys.dont_write_bytecode = True
sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "Multiplayer"))
import delivery_pair


SIZE = (960, 540)
CASH = (28, 36, 106, 54)
QUOTA = (115, 18, 265, 36)
CASH_MASKS = {100: "6185ef46a413612f", 190: "92e66c85b06a9e0c", 212: "fa247d0459ba3a25"}
QUOTA_MASKS = {0: "ea961595a988bd7a", 90: "611a0880a90082b8", 112: "1b6a2dc2a5674151"}
# Reference HUD rows at logical y=503,542,620, scaled by 0.75.
HAZARD, RESULT, ACTION = 377, 407, 465
AMBER, CORAL = (255, 174, 56), (249, 162, 144)


def require(condition, reason):
    if not condition:
        raise ValueError(reason)


def light(r, g, b):
    return min(r, g, b) > 120 and max(r, g, b) - min(r, g, b) < 50


def pixels(region):
    if hasattr(region, "get_flattened_data"):
        return region.get_flattened_data()
    return region.getdata()


def balance(image, box, expected, masks, name):
    require(expected in masks, f"unsupported {name} reference {expected}")
    region = image.crop(box)
    mask = bytes(r > 155 and 45 < g < 160 and b < 75 if box == CASH else light(r, g, b)
                 for r, g, b in pixels(region))
    require(sha256(mask).hexdigest()[:16] == masks[expected], f"{name} mismatch, expected {expected}")


def row(image, y, name, span, area):
    color = CORAL if y == HAZARD else AMBER
    stripe = sum(all(abs(v-ref) <= 12 for v, ref in zip(pixel, color))
                 for pixel in pixels(image.crop((253, y, 256, y+25))))
    ink = []
    region = image.crop((265, y, 700, y+25))
    for i, (r, g, b) in enumerate(pixels(region)):
        visible = r > 155 and g < 140 and b < 110 if y == HAZARD else light(r, g, b)
        if visible:
            ink.append(i % region.width)
    if not span:
        require(stripe < 6 and len(ink) < 12, f"stale {name}")
        return
    require(stripe >= 32 and .88*area <= len(ink) <= 1.12*area, f"missing or wrong {name}")
    columns = sorted(set(ink))
    require(columns[0] <= 3 and abs(columns[-1]+1-span) <= 4 and
            max(b-a for a, b in zip(columns, columns[1:])) <= 24, f"clipped or broken {name}")


def inspect(image, record):
    phase = record["phase"]
    require(image.size == SIZE, "requires 960x540")
    balance(image, CASH, record["cash"], CASH_MASKS, "cash")
    balance(image, QUOTA, record["credit"], QUOTA_MASKS, "quota")
    row(image, HAZARD, "pad hazard", 381, 740)
    result = {"before": (0, 0), "success": (131, 326), "cleared": (0, 0), "empty1": (354, 785)}
    row(image, RESULT, "result", *result[phase])
    if phase == "success":
        row(image, ACTION, "launch busy", 124, 309)
    else:
        row(image, ACTION, "launch action", 104, 217)


def negatives(images, records):
    # Operate on decoded copies only, after manifest validation. Check the
    # failure reason so stale-state controls cannot pass via unrelated errors.
    count = 0

    def reject(phase, image, case, reason=""):
        nonlocal count
        try:
            inspect(image, records[phase])
        except ValueError as error:
            require(reason in str(error), f"{case} failed unexpectedly: {error}")
            count += 1
            return
        raise ValueError("negative control accepted: " + case)

    for phase in images:
        reject(phase, Image.new("RGB", SIZE), "blank " + phase, "cash")
        for other in images:
            if phase != other:
                reject(phase, images[other], f"{other} as {phase}")

    def replace(dest, src, box, case, reason):
        image = images[dest].copy()
        image.paste(images[src].crop(box) if src else (0, 0, 0), box)
        reject(dest, image, case, reason)

    for box, name in ((CASH, "cash"), (QUOTA, "quota"), ((28, 18, 265, 54), "cash")):
        replace("success", "before", box, "unchanged balance", name)
    replace("cleared", "success", (253, RESULT, 706, RESULT+25), "missed expiry", "stale result")
    replace("cleared", "success", (253, ACTION, 706, ACTION+25), "still busy", "launch action")
    replace("success", "before", (253, ACTION, 706, ACTION+25), "early action", "launch busy")
    wrong = images["before"].copy()
    wrong.paste(images["empty1"].crop((253, RESULT, 706, RESULT+25)), (253, ACTION))
    reject("before", wrong, "long unrelated prompt", "launch action")
    replace("before", None, (265, ACTION, 700, ACTION+25), "missing initial action", "launch action")
    for phase, y, name in (("before", HAZARD, "pad hazard"), ("success", RESULT, "result"),
                           ("empty1", RESULT, "result"), ("cleared", ACTION, "launch action")):
        replace(phase, None, (265, y, 700, y+25), "blank text with intact stripe", name)
    print(f"PASS {count} in-memory negative controls")


def verify(folder, self_test, *, base=False, held_drag=False):
    root = folder.resolve()
    delivery_pair.verify(root, "base" if base else None, held_drag=held_drag)
    guest = json.loads((root / "guest.json").read_bytes())
    require(guest["binding"] == "E", "unsupported Use binding")
    records = {r["phase"]: r for r in guest["rows"]}
    images = {}
    for phase in delivery_pair.SHOTS:
        record = records[phase]
        with Image.open(root / f"guest.{phase}.png") as image:
            images[phase] = image.convert("RGB")
        try:
            inspect(images[phase], record)
        except ValueError as error:
            raise ValueError(f"{root.name} {phase}: {error}") from error
        print(f"PASS {guest['arm']} {phase} frame {record['frame']} cash {record['cash']} "
              f"quota {record['credit']}/500, hazard/result/action")
    if self_test:
        negatives(images, records)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("folders", type=Path, nargs="+")
    parser.add_argument("--self-test", action="store_true")
    parser.add_argument("--base", action="store_true")
    parser.add_argument("--held-drag", action="store_true")
    args = parser.parse_args()
    if args.held_drag and not args.base:
        parser.error("--held-drag requires --base")
    try:
        for folder in args.folders:
            verify(folder, args.self_test, base=args.base, held_drag=args.held_drag)
        print("Review exact wording and key labels visually.")
    except (OSError, ValueError, KeyError, TypeError) as error:
        sys.exit(f"FAIL: {error}")
