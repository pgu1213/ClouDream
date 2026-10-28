"""Measure every adjacent 30Hz image pair without adding GPU diagnostic targets."""
import argparse
import json
from pathlib import Path

import numpy as np
from PIL import Image


def analyze(directory):
    """Use bounded local block matching to reduce normal camera translation; keep every outlier."""
    paths = sorted(directory.glob("*.png"))
    assert len(paths) == 181
    records = []
    previous = None
    for index, path in enumerate(paths):
        # PNG display values, not linear radiance. Ocean fills this crop in the recorded path.
        frame = np.asarray(Image.open(path).convert("RGB").resize((240, 135)), dtype=np.float32) / 255
        frame = frame[50:135]
        if previous is not None:
            a = previous[2:82, 2:222]
            best = np.full((4, 11), np.inf, dtype=np.float32)
            for dy in range(-2, 3):
                for dx in range(-2, 3):
                    b = frame[2 + dy:82 + dy, 2 + dx:222 + dx]
                    difference = np.abs(a - b).mean(axis=2)
                    blocks = difference.reshape(4, 20, 11, 20).mean(axis=(1, 3))
                    best = np.minimum(best, blocks)
            records.append({"frame": index, "seconds": index / 30,
                            "rawMean": float(np.abs(frame - previous).mean()),
                            "matchedBlockMean": float(best.mean()),
                            "matchedBlockP95": float(np.quantile(best, .95)),
                            "matchedBlockMaximum": float(best.max())})
        previous = frame
    return {"meaning": "All 180 adjacent 30Hz pairs. LDR display RGB absolute differences after local integer block matching (+/- 8 original stored pixels). Normal disocclusion, lighting and real shape change remain; this is evidence, not a visual pass/fail score.",
            "frames": len(paths), "pairs": len(records), "records": records,
            "meanMatched": float(np.mean([r["matchedBlockMean"] for r in records])),
            "p95Matched": float(np.quantile([r["matchedBlockMean"] for r in records], .95)),
            "maximumMatched": max(r["matchedBlockMean"] for r in records),
            "worstFrames": sorted(records, key=lambda r: r["matchedBlockMean"], reverse=True)[:10]}


def main():
    """Compare same-build before/after and preserve the complete time series."""
    parser = argparse.ArgumentParser()
    parser.add_argument("before", type=Path)
    parser.add_argument("after", type=Path)
    parser.add_argument("output", type=Path)
    args = parser.parse_args()
    result = {"before": analyze(args.before / "Moving-Frozen"),
              "after": analyze(args.after / "Moving-Frozen")}
    args.output.write_text(json.dumps(result, indent=2), encoding="utf-8")
    print(json.dumps({label: {key: r[key] for key in ("pairs", "meanMatched", "p95Matched", "maximumMatched")}
                      for label, r in result.items()}, indent=2))


if __name__ == "__main__":
    main()
