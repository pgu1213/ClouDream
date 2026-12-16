"""Measure paired captures of the same moving camera. Requires Pillow and NumPy."""

import argparse
from pathlib import Path

import numpy as np
from PIL import Image


def load_png(path):
    with Image.open(path) as im:
        return np.asarray(im.convert("RGB"), dtype=np.float32)


def compare(reference, candidate):
    paths = sorted(reference.glob("[0-9]*.png"))
    if not paths or [p.name for p in paths] != sorted(p.name for p in candidate.glob("[0-9]*.png")):
        raise ValueError("Supply two folders with the same numbered captures.")
    previous = previous_expected = None
    means = []
    tails = []
    changes = []
    jumps = []
    stable_pixels = 0
    for path in paths:
        expected = load_png(path)
        actual = load_png(candidate / path.name)
        if expected.shape != actual.shape:
            raise ValueError(f"{path.name} has different dimensions.")
        residual = actual - expected
        error = np.abs(residual).mean(axis=2)
        means.append(float(error.mean()))
        tails.append(float(np.percentile(error, 95)))
        if previous is not None:
            # Disagreement in change over time at the same screen pixels.
            # Includes displacement and AA differences, not a ghosting score.
            changes.append(float(np.abs(residual - previous).mean()))
            # Large changes at screen pixels that stayed still in the reference.
            # This includes differences in silhouette timing and reconstruction.
            expected_delta = expected - previous_expected
            stable = np.max(np.abs(expected_delta), axis=2) <= 3
            delta = np.max(np.abs(expected_delta + residual - previous), axis=2)
            stable_pixels += np.count_nonzero(stable)
            jumps.append(np.count_nonzero(stable & (delta > 20)))
        previous = residual
        previous_expected = expected
    worst = int(np.argmax(means))
    print(f"{candidate.name} vs {reference.name}, {len(paths)} frames, 0-255 RGB")
    print(f"mean absolute difference {np.mean(means):.3f}, "
          f"mean of frame p95 {np.mean(tails):.3f}, "
          f"worst mean {means[worst]:.3f} ({paths[worst].name})")
    if changes:
        print(f"mean absolute difference of temporal changes {np.mean(changes):.3f}")
        if stable_pixels:
            i = int(np.argmax(jumps))
            print(f"large jumps per million stable pixels {1e6 * sum(jumps) / stable_pixels:.2f}, "
                  f"peak count {jumps[i]} ({paths[i+1].name})")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("reference", type=Path)
    parser.add_argument("candidate", type=Path)
    args = parser.parse_args()
    compare(args.reference, args.candidate)
