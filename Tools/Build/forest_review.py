"""Compare one Windows environment checkpoint to the supplied reference images."""
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
VIEWS = {
    "night-trail": ("Logging road", "01_ForestTrail.jpg", "Check the bend, shoulder heights and open truck lane."),
    "night-ferns": ("Forest floor", "03_DenseGroundcover.jpg", "Check mixed clumps between the road and tree roots."),
    "night-river": ("River crossing", "04_TerrainAndCanopy.jpg", "Look for distinct banks, crossing and distant ridge."),
    "ridge-neutral": ("Mixed redwoods in neutral inspection light", "01_ForestTrail.jpg", "Compare the two supplied models along the climb."),
    "ridge-rise": ("Ridge ascent", "01_ForestTrail.jpg", "Follow the curve uphill between redwoods."),
    "ridge-fall": ("Ridge descent", "01_ForestTrail.jpg", "Check visibility beyond the crest."),
    "east-bend": ("Eastern climb", "01_ForestTrail.jpg", "Check the approach from the bridge."),
    "ridge-overview": ("Elevated alignment inspection", "04_TerrainAndCanopy.jpg", "Check the contours from above."),
    "ambush": ("Ambush bed", "03_DenseGroundcover.jpg", "Check the edge of the actual concealment patch."),
    "grove": ("Split grove floor", "03_DenseGroundcover.jpg", "Check the transition from grass to broad leaves and fern clusters."),
    "north-loop": ("North logging loop", "01_ForestTrail.jpg", "Can you follow the worn tracks through regrowth?"),
    "bank": ("South bank", "03_DenseGroundcover.jpg", "Check the slope, plant roots and visible river approach."),
    "trail-hud": ("Driver approach on foot", "01_ForestTrail.jpg", "Check the open road and silhouettes with the prototype HUD."),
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
    pair = sorted(ROOT / p for p in paths if "environment-split-" in str(p))
    if len(pair) == 2:
        lines.extend(["## Split redwood", "", "| Flashlight off | White beam |", "|---|---|",
            f"| ![Off](../updates/{pair[0].name}) | ![On](../updates/{pair[1].name}) |", ""])
        for shot in pair:
            lines.append(shot.stem + " — " + inspect(shot))
    west = sorted((ROOT / p for p in paths if "environment-west-" in str(p)), key=lambda p: p.name.endswith("-gate.png"))
    if len(west) == 2:
        lines.extend(["", "## Western logging spur", "", "| Narrow drive | Walk-in entrance |", "|---|---|",
            f"| ![Drive](../updates/{west[0].name}) | ![Gate](../updates/{west[1].name}) |", ""])
        for shot in west:
            lines.append(shot.stem + " — " + inspect(shot))
    for path in paths:
        if str(path).endswith("-environment-bend.png"):
            lines.extend(["", "## River grove", "", "| Riverbank | Redwood concept |", "|---|---|",
                          f"| ![Grove](../updates/{Path(path).name}) | ![Concept](ArtReferences/RedwoodForestConcept.jpg) |",
                          "", inspect(ROOT / path), ""])
    beams = [next((Path(p).name for p in paths if str(p).endswith(f"-beam-{mode}.png")),None)
             for mode in ("off","red","white")]
    if all(beams):
        lines.extend(["", "## Flashlight comparison", "", "| Off | Red | White |", "|---|---|---|",
                      "| " + " | ".join(f"![Beam](../updates/{name})" for name in beams) + " |", ""])
    focus = [next((Path(p).name for p in paths if str(p).endswith(f"-focus-{angle}.png")),None)
             for angle in ("wide","medium","narrow")]
    if all(focus):
        lines.extend(["", "## Beam focus", "", "| Wide | Medium | Narrow |", "|---|---|---|",
                      "| " + " | ".join(f"![Focus](../updates/{name})" for name in focus) + " |", ""])
    sites = [next((Path(p).name for p in paths if str(p).endswith(f"-{site}.png")),None)
             for site in ("shop","pod","pad","console","launch")]
    if all(sites):
        lines.extend(["", "## Orbital recovery", ""])
        for name in sites:
            result = inspect(ROOT / "updates" / name)
            if result.startswith("Review "):
                raise RuntimeError(f"{name} {result}")
            lines.append(f"![{name}](../updates/{name})")
    water = [next((Path(p).name for p in paths if str(p).endswith(f"-{site}.png")),None)
             for site in ("shore","underwater-off","underwater-lit","dark-off","dark-lit")]
    if all(water):
        lines.extend(["", "## River and darkness", "", f"![Bank](../updates/{water[0]})",
                      "", "| Location | Off | White |","|---|---|---|",
                      f"| Underwater | ![Off](../updates/{water[1]}) | ![On](../updates/{water[2]}) |",
                      f"| Moonless road | ![Off](../updates/{water[3]}) | ![On](../updates/{water[4]}) |"])
    target = ROOT / "Docs/ForestReview.md"
    temp = target.with_suffix(".md.tmp")
    temp.write_text("\n".join(lines), encoding="utf-8")
    temp.replace(target)


if __name__ == "__main__":
    files = sorted((ROOT / "updates").glob("*_UTC_standalone-environment-*.png"))
    start = max(i for i, path in enumerate(files) if "environment-night-trail" in path.name)
    review(files[start:])
