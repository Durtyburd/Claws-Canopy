"""Generate Docs/HudReview.html offline. Requires Pillow. Never writes to updates/.

Run python Tools/Build/hud_review.py --tracked-only for the shared report.
Omit the flag for a local review including untracked files. For existing captures with
nonstandard names, repeat --tag truck=filename.png using the actual context.
Only explicitly tagged photos or *_hud-{foot,truck,pod,f5}.png names count.
"""
import argparse
import subprocess
from html import escape
from pathlib import Path
from urllib.parse import quote
from PIL import Image

ROOT = Path(__file__).resolve().parents[2]
SIZES = ((1280, 720), (1920, 1080))
CHECKS = {
    "foot": ("On foot", "Check health, stamina, visibility, quota and low light. Aim at cargo and check drag feedback."),
    "truck": ("Driving", "Check battery, brake and exit hints. Verify winch feedback and a clear road view."),
    "pod": ("Pod seat", "Hold E and check progress and departure warnings. Open Escape during the hold and verify cancellation."),
    "f5": ("F5 panel", "Check host controls, client restrictions and pointer recovery. Confirm ordinary launches hide F5."),
}
REFERENCES = {
    "trail-hud": "Staged trail HUD",
    "field-menu": "Escape menu",
    "pod": "Pod inspection with HUD hidden",
}
# Pin this comparison so a later capture cannot silently replace either view.
DRIVER_PAIRS = {
    (1280, 720): ("22:59:04.622", "23:19:00.816"),
    (1920, 1080): ("22:59:18.428", "23:19:16.895"),
}


def collect(folder, tags, tracked=None):
    """Inspect exact capture labels. Report bad images rather than trusting a filename."""
    groups, problems = {}, []
    for path in sorted(folder.iterdir()):
        if not path.is_file() or (tracked is not None and path.name not in tracked):
            continue
        name = path.stem.lower()
        key = tags.get(path.name)
        if not key:
            key = next((k for k in CHECKS if name.endswith("_hud-" + k)), None)
        if not key:
            key = next(("ref-" + k for k in REFERENCES
                        if name.endswith("_standalone-environment-" + k)), None)
        if not key:
            continue
        try:
            with Image.open(path) as image:
                if image.format != "PNG":
                    raise ValueError("Expected PNG")
                size = image.size
                image.verify()
        except (OSError, ValueError, SyntaxError) as error:
            problems.append(f"{path.name} — {error}")
            continue
        groups.setdefault((key, size), []).append(path)
    return groups, problems


def card(label, size, paths):
    title = f"{label} · {size[0]} × {size[1]}"
    if not paths:
        return f'<div class="missing">{title} · Missing</div>'
    path = paths[-1]
    url = "../updates/" + quote(path.name)
    return (f'<figure><figcaption>{title}</figcaption><a href="{url}">'
            f'<img src="{url}" alt="{label}"></a><small>{escape(path.name)}</small></figure>')


def driver_comparison(groups):
    yield '<h2 id="driver-camera">Driver camera · 13 December 2026</h2>'
    yield ("<p>Both views are stationary. Compare the road visible below the center dot "
           "and the top edge of the cab. Turns and slopes still need a driving test.</p>")
    for size, times in DRIVER_PAIRS.items():
        yield "<section>"
        captures = groups.get(("truck", size), [])
        for label, time in zip(("Before", "After"), times):
            stamp = time.replace(":", "-").replace(".", "-")
            name = f"2026-12-13_{stamp}_UTC_hud-truck.png"
            yield card(f"{label} · {time} UTC", size, [p for p in captures if p.name == name])
        yield "</section>"


def report(groups, problems):
    count = sum((key, size) in groups for key in CHECKS for size in SIZES)
    parts = ["""<!doctype html><html lang="en"><meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<title>HUD capture review</title><style>
body{background:#091517;color:#f2f1e7;font:16px/1.5 system-ui;margin:4% auto;padding:0 4%;max-width:1440px}
h1,h2,figcaption{color:#ffb548}h1{margin:0}h2{margin:32px 0 10px}
section{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,380px),1fr));gap:16px}
section+section{margin-top:16px}
figure,.missing{margin:0;background:#122628;padding:14px;overflow-wrap:anywhere}
img{width:100%;display:block;margin:10px 0}small,p{color:#b7c9c5}
.missing{border-left:3px solid #f9a290;color:#f9b7a9}label{display:block;margin:10px 0}
</style><body><h1>HUD capture review</h1>""",
             f"<p>{count} of 8 requested captures labeled. Open any image to inspect the original. "
             "Labels describe capture context only. Verify the build and contents manually. "
             "Context tiles use the last filename alphabetically for each size. "
             'The <a href="#driver-camera" style="color:#ffb548">driver comparison</a> uses fixed timestamps.</p>',
             "<h2>Reference captures · excluded from coverage</h2><section>"]
    for key, title in REFERENCES.items():
        for (tag, size), paths in groups.items():
            if tag == "ref-" + key:
                parts.append(card(title, size, paths))
    parts.append("</section><h2>Required captures</h2><section>")
    for key, (title, _) in CHECKS.items():
        for size in SIZES:
            parts.append(card(title, size, groups.get((key, size))))
    parts.append("</section>")
    parts.extend(driver_comparison(groups))
    for (key, size), paths in groups.items():
        if key in CHECKS and size not in SIZES:
            parts.append(card(CHECKS[key][0] + " · additional size", size, paths))
    for problem in problems:
        parts.append('<p class="missing">' + escape(problem) + '</p>')
    parts.append("<h2>Manual QA · check at both sizes</h2>")
    for title, check in CHECKS.values():
        parts.append(f'<label><input type="checkbox"> <b>{title}</b> — {check}</label>')
    parts.append("</body></html>")
    return "\n".join(parts), count


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--tracked-only", action="store_true", help="Only link captures in the Git index")
    parser.add_argument("--tag", action="append", default=[], metavar="CONTEXT=FILENAME")
    args = parser.parse_args()
    folder = ROOT / "updates"
    tags = {}
    for item in args.tag:
        key, _, name = item.partition("=")
        if key not in CHECKS or Path(name).name != name or not (folder / name).is_file() or name in tags:
            parser.error(f"Invalid or duplicate capture tag {item}")
        tags[name] = key
    tracked = None
    if args.tracked_only:
        files = subprocess.check_output(
            ["git", "--git-dir=.git", "--work-tree=.", "ls-files", "-z", "--", "updates"],
            cwd=ROOT, encoding="utf-8")
        tracked = {Path(name).name for name in files.split("\0") if name and Path(name).parent == Path("updates")}
        if tags.keys() - tracked:
            parser.error("Tagged captures must be tracked for the shared report")
    groups, problems = collect(folder, tags, tracked)
    html, count = report(groups, problems)
    output = ROOT / "Docs/HudReview.html"
    output.write_text(html, encoding="utf-8")
    print(f"{output} — {count}/8 labeled, {len(problems)} unreadable")
    for key in CHECKS:
        for size in SIZES:
            if (key, size) not in groups:
                print("Missing", key, *size)


if __name__ == "__main__":
    main()
