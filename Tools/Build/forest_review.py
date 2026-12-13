"""Compare one Windows environment checkpoint to the supplied reference images."""
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
VIEWS = {
    "night-trail": ("Logging road", "01_ForestTrail.jpg", "Check the bend, shoulder heights and open truck lane."),
    "night-ferns": ("Forest floor", "03_DenseGroundcover.jpg", "Check mixed clumps between the road and tree roots."),
    "night-river": ("River crossing", "04_TerrainAndCanopy.jpg", "Look for distinct banks, crossing and distant ridge."),
    "neutral-inspection": ("Inspection lighting", "02_GrassAndRuins.jpg", "Check material colours, scale and repetition."),
}


def inspect(path):
    """Locate unusually bright magenta for manual review without assuming a shader fault."""
    try:
        from PIL import Image, ImageChops
    except ImportError:
        return "Pixel scan unavailable. Inspect manually or install Pillow."
    with Image.open(path) as image:
        red, green, blue = image.convert("RGB").split()
        high = ImageChops.darker(red, blue).point(lambda v: 255 if v >= 225 else 0)
        mask = ImageChops.darker(high, green.point(lambda v: 255 if v <= 35 else 0))
        count = mask.histogram()[255]
        if count >= 16:
            return f"Review {count} bright magenta pixels within {mask.getbbox()} from the upper left."
        return "No substantial bright magenta region detected."


def review(paths):
    """Use explicit artifacts so missing views cannot silently reuse older captures."""
    lines = ["# Forest review", "", "Compare composition across lighting conditions. "
             "Record decisions in [the tracker](PROJECT_TRACKER.md).", ""]
    for key, (title, reference, question) in VIEWS.items():
        shot, = [ROOT / p for p in paths if str(p).endswith(f"_standalone-environment-{key}.png")]
        result = inspect(shot)
        print(title, result)
        lines.extend([f"## {title}", "", question, "", result, "",
                      "| Windows capture | Style reference |", "|---|---|",
                      f"| ![{title}](../updates/{shot.name}) | ![Reference](ArtReferences/LowPolyForestStyle/{reference}) |",
                      "", f"[Full capture · {shot.name}](../updates/{shot.name})", ""])
    target = ROOT / "Docs/ForestReview.md"
    temp = target.with_suffix(".md.tmp")
    temp.write_text("\n".join(lines), encoding="utf-8")
    temp.replace(target)


if __name__ == "__main__":
    review(sorted((ROOT / "updates").glob("*_UTC_standalone-environment-*.png"))[-4:])
