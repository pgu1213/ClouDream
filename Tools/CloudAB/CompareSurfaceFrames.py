"""Compare final same-pose Surface/Full PNGs (bundled Pillow, no Unity dependency)."""

import argparse
import json
from pathlib import Path
from PIL import Image, ImageChops, ImageStat


def compare(root, name):
    """Measure display RGB differences without treating image equality as artistic approval."""
    values = []
    identical = 0
    source = root / f"A-{name}-SurfaceOnly"
    for path in sorted(source.glob("*.png")):
        with Image.open(path) as first, Image.open(root / f"A-{name}-Full" / path.name) as second:
            delta = ImageChops.difference(first.convert("RGB"), second.convert("RGB"))
            values.append(sum(ImageStat.Stat(delta).mean) / (3 * 255))
            if delta.getbbox() is None:
                identical += 1
    values.sort()
    return {"mode": name, "frames": len(values), "identicalDisplayFrames": identical,
            "displayRgbMeanDifference": sum(values) / max(1, len(values)),
            "maximumFrameMeanDifference": max(values, default=-1),
            "meaning": "Same camera pose, separate Surface/Full recordings. Streaming/LOD can differ; use boundary same-pose controls for causal interpretation."}


def main():
    """Write the three within-resolution comparisons to a reviewable JSON artifact."""
    parser = argparse.ArgumentParser()
    parser.add_argument("directory", type=Path)
    parser.add_argument("output", type=Path)
    args = parser.parse_args()
    result = [compare(args.directory, mode) for mode in ("Legacy50", "Resolution75", "Exterior75")]
    args.output.parent.mkdir(parents=True, exist_ok=True)
    args.output.write_text(json.dumps(result, indent=2), encoding="utf-8")
    print(json.dumps(result, indent=2))


if __name__ == "__main__":
    main()
