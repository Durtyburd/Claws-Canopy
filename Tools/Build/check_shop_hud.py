"""Read-only ShopHudCheck regression. Run python -B Tools/Build/check_shop_hud.py
[ShopHudChecks folder] [--self-test] with Pillow. Uses only the PASS run named
by result.txt. Reference: CrewPreview 2026-12-14_06-17-14-347_UTC_, 1280x720.

Exact threshold masks compare the visible shape of default-bound labels, not OCR.
Changed fonts, bindings, antialiasing or framing require manual review. Edge probes
check kiosk framing at the display height, not every surface or possible occlusion.
"""
import argparse
import hashlib
from pathlib import Path
import re

from PIL import Image, ImageStat


DEFAULT = Path(__file__).resolve().parents[2] / "Builds/CrewPreview/ShopHudChecks"
STAGES = {
    "standard": (100, 40, "Buy 25 health ($40)"),
    "partial": (149, 40, "Buy 1 health ($40)"),
    "full": (150, 40, "Health full"),
    "low-cash": (149, 39, "Need $40 for health"),
    "full-low-cash": (150, 39, "Health full"),
}
# Half-open pixel bounds. Use red >=150 for both warm HUD text and cool sign
# lettering. No dependence on PNG compression or background noise below cutoff.
BOXES = {
    "prompt": (470, 620, 934, 653), "service": (350, 620, 470, 653),
    "hp": (180, 611, 222, 636), "cash": (76, 49, 125, 70),
    "medical": (310, 310, 466, 373), "power": (816, 310, 970, 373),
}
# SHA-256 prefixes of row-major 0/255 mask bytes. Both full states must
# match the same prompt but must differ in the independently sampled cash HUD.
PROMPT = {
    "Buy 25 health ($40)": "0de6108c27415612", "Buy 1 health ($40)": "49ce19d2fc94c900",
    "Health full": "36718dfea99b18cb", "Need $40 for health": "c8758dfacfc3c22f",
}
HP = {100: "b58f4f9f58b92a0c", 149: "d4f35f4a0695ddc3", 150: "9d0cc176ee3a96c3"}
CASH = {40: "8e80dfbc3575dda0", 39: "1dbf19aeb5fa8740"}
FIXED = {"service": "47ac76c998fddb2b", "medical": "5ce05eb631952295", "power": "6ffaa095aad8f6e8"}


def sample(frame):
    if frame.size != (1280, 720) or frame.format != "PNG" or frame.mode not in ("RGB", "RGBA"):
        raise ValueError(f"Expected 1280x720 RGB(A) PNG: {frame.filename}")
    red = frame.getchannel("R")
    masks = {key: red.crop(box).point([0]*150 + [255]*106).tobytes() for key, box in BOXES.items()}
    # At each outer display edge the dark metal rim sits between a brighter
    # bulkhead and display. Average tall strips to tolerate individual noisy pixels.
    edges = {}
    for label, xs in (("medical", (258, 266, 277)), ("power", (1021, 1013, 1002))):
        outside, rim, inside = (ImageStat.Stat(red.crop((x-1, 310, x+2, 365))).mean[0] for x in xs)
        edges[label] = min(outside, inside) - rim
    return masks, edges


def read(folder):
    lines = (folder / "result.txt").read_text(encoding="utf-8-sig").splitlines()
    header = re.fullmatch(r"PASS (\d{4}-\d\d-\d\d_\d\d-\d\d-\d\d-\d{3}_UTC_)", lines[0] if lines else "")
    if not header:
        raise ValueError("Missing or incomplete ShopHudCheck PASS run")
    prefix = header[1]
    print("ShopHudChecks", prefix)
    samples = {}
    for stage, (hp, cash, label) in STAGES.items():
        name = prefix + stage + ".png"
        expected = f"{name} 1280x720 HP={hp} cash={cash} deploy=True service=True expected={label}"
        if lines.count(expected) != 1 or sum(line.startswith(name + " ") for line in lines) != 1:
            raise ValueError(f"Missing, duplicate or inconsistent manifest row: {name}")
        with Image.open(folder / name) as frame:
            samples[stage] = sample(frame)
    return samples


def issues(samples):
    for stage, (hp, cash, label) in STAGES.items():
        if stage not in samples:
            yield f"{stage}: missing"
            continue
        masks, edges = samples[stage]
        expected = dict(FIXED, prompt=PROMPT[label], hp=HP[hp], cash=CASH[cash])
        for key, digest in expected.items():
            pixels = masks[key]
            if hashlib.sha256(pixels).hexdigest()[:16] != digest:
                reason = "blank" if not any(pixels) else "reference mismatch"
                yield f"{stage}: {key} {reason}"
        for key, contrast in edges.items():
            if contrast < 5:
                yield f"{stage}: {key} edge missing or clipped"


def self_test(samples):
    # Mutate copied measurements only. Never write images or replace real inputs.
    def reject(test, message):
        if message not in list(issues(test)):
            raise RuntimeError("Negative control missed: " + message)
        print("Rejected", message)

    missing = samples.copy()
    del missing["standard"]
    reject(missing, "standard: missing")
    reject(dict(samples, partial=samples["standard"]), "partial: prompt reference mismatch")
    reject({**samples, "full-low-cash": samples["full"]}, "full-low-cash: cash reference mismatch")
    stage = "full-low-cash"
    masks, edges = samples[stage]
    poor = samples["low-cash"][0]["prompt"]
    reject({**samples, stage: (dict(masks, prompt=poor), edges)}, stage + ": prompt reference mismatch")
    for key in ("prompt", "medical", "power"):
        blank = {**masks, key: bytes(len(masks[key]))}
        reject({**samples, stage: (blank, edges)}, f"{stage}: {key} blank")
    for key in ("medical", "power"):
        clipped = bytearray(masks[key])
        left, top, right, bottom = BOXES[key]
        width = right - left
        for offset in range(0, width * (bottom-top), width):
            start = offset if key == "medical" else offset + width//2
            clipped[start:start+width//2] = bytes(width//2)
        reject({**samples, stage: ({**masks, key: clipped}, edges)}, f"{stage}: {key} reference mismatch")
        reject({**samples, stage: (masks, {**edges, key: 0})}, f"{stage}: {key} edge missing or clipped")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("folder", nargs="?", type=Path, default=DEFAULT)
    parser.add_argument("--self-test", action="store_true")
    args = parser.parse_args()
    try:
        samples = read(args.folder)
    except (OSError, ValueError) as error:
        parser.error(str(error))
    errors = list(issues(samples))
    if errors:
        print(*errors, sep="\n")
        return 1
    if args.self_test:
        self_test(samples)
    print("PASS five shop HUD reference matches at 1280x720. Pixel masks only, no OCR.")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
