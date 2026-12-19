"""Copies the guides' in-game screenshots into the handbook (Wiki/Export lists them in <site>/guide-shots.txt).

    python Wiki/capture/guide-shots.py <site> <shots folder>

Each listed PNG in the shots folder becomes <site>/guides/<name>.webp (at most 1280 px wide) and <site>/guide-shots.js
indexes them for site/guides.js. The screenshots are in-game captures of the release (docs/releasing.md "Handbook
pictures"): they live outside git, only in the build output and on Pages. A missing screenshot is reported and left out
of the page.
"""
import json
import pathlib
import sys

from PIL import Image

MAX_WIDTH = 1280


def main(site: pathlib.Path, shots: pathlib.Path) -> int:
    listed = [l.strip() for l in (site / "guide-shots.txt").read_text(encoding="utf-8").splitlines() if l.strip()]
    out = site / "guides"
    out.mkdir(exist_ok=True)
    index, missing, total = {}, [], 0
    for name in listed:
        source = shots / name
        if not source.is_file():
            missing.append(name)
            continue
        with Image.open(source) as picture:
            picture = picture.convert("RGB")
            if picture.width > MAX_WIDTH:
                picture = picture.resize((MAX_WIDTH, round(picture.height * MAX_WIDTH / picture.width)), Image.LANCZOS)
            target = out / (pathlib.Path(name).stem + ".webp")
            picture.save(target, "WEBP", quality=82, method=6)
            index[name] = {"f": "guides/" + target.name, "w": picture.width, "h": picture.height}
            total += target.stat().st_size
    (site / "guide-shots.js").write_text("window.VOYAGE_GUIDE_SHOTS=" + json.dumps(index, sort_keys=True) + ";\n", encoding="utf-8")
    print(f"guide screenshots: {len(index)} of {len(listed)} ({total / 1e6:.1f} MB)")
    for name in missing:
        print("  missing:", name)
    return 0


if __name__ == "__main__":
    if len(sys.argv) != 3:
        sys.exit(__doc__)
    sys.exit(main(pathlib.Path(sys.argv[1]), pathlib.Path(sys.argv[2])))
