"""Measure paired captures of the same moving camera. Requires Pillow and NumPy."""

import argparse
from pathlib import Path

import numpy as np
from PIL import Image


def load_png(path):
    with Image.open(path) as im:
        return np.asarray(im.convert("RGB"), dtype=np.float32)


def grid_signal(image, pitches):
    """Relative first harmonic of the gradient at the interleave cell pitch."""
    h, w = image.shape
    crop = image[int(.14*h):int(.92*h), int(.15*w):int(.87*w)]
    signals = []
    for plane, pitch in zip((crop.T, crop), pitches):
        if pitch > plane.shape[0] // 2:
            raise ValueError("Not enough complete cells in the crop.")
        phase = np.exp(2j * np.pi * np.arange(pitch) / pitch)
        profile = np.abs(np.diff(plane, axis=0)).mean(axis=1)
        count = len(profile) // pitch
        period = profile[:count*pitch].reshape(-1, pitch).mean(axis=0)
        signals.append(abs(period @ phase) / max(1e-8, period.sum()) * 100)
    return np.mean(signals)


def luma_comparison(paths, candidate, pitch=0):
    """Compare motion against the same moving reference, including single-frame residuals."""
    rows, pulses = [], []
    older = previous = None
    older_ref = previous_ref = None
    grids, trails = [], []
    for i, path in enumerate(paths):
        if int(path.stem) != int(paths[0].stem) + i:
            raise ValueError("Luma pulse measurement requires consecutive frames.")
        with Image.open(path) as a, Image.open(candidate / path.name) as b:
            if a.size != b.size:
                raise ValueError(f"{path.name} has different dimensions.")
            ref = np.asarray(a.convert("L"), dtype=np.float32)
            sample = np.asarray(b.convert("L"), dtype=np.float32)
        error = sample - ref
        if pitch:
            grids.append((grid_signal(ref, pitch), grid_signal(sample, pitch)))
        gradient = np.abs(np.diff(ref, axis=1))
        edge = gradient > 4
        rows.append([np.abs(error).mean(), (np.abs(error) > 12).mean() * 100,
                     np.abs(error[:, :-1][edge]).mean() if edge.any() else np.nan,
                     np.abs(np.diff(sample, axis=1)).mean() / gradient.mean() if gradient.any() else np.nan])
        if older is not None:
            pulse = ((np.abs(error - older) <= 5) & (np.abs(previous - older) > 15)
                     & (np.abs(previous - error) > 15))
            pulses.append(pulse.mean() * 1e6)
            # The reference just changed and then settled. Count large errors
            # towards its old value. Real silhouette timing errors also count.
            settled = (np.abs(ref-previous_ref) < 4) & (np.abs(previous_ref-older_ref) > 20)
            if settled.any():
                stale = (error[settled] * (older_ref[settled] - ref[settled]) > 0)
                trails.append(np.mean(stale & (np.abs(error[settled]) > 10)) * 100)
        older, previous = previous, error
        older_ref, previous_ref = previous_ref, ref
    print(f"{candidate.name} vs {paths[0].parent.name}, {len(paths)} frames, 0-255 luma")
    for key, column in zip(("MAE", "over 12 (%)", "edge MAE", "contrast ratio"), zip(*rows)):
        if np.isfinite(column).any():
            print(f"{key} {np.nanmean(column):.3f}")
    if pulses:
        print(f"residual pulses/M {np.mean(pulses):.2f}")
    if grids:
        a, b = np.mean(grids, axis=0)
        print(f"grid signal at {pitch[0]}x{pitch[1]}px: reference {a:.3f}%, candidate {b:.3f}%")
    if trails:
        print(f"stale luma after transition {np.mean(trails):.3f}%")


def compare(reference, candidate, luma=False, pitch=0):
    paths = sorted(reference.glob("[0-9]*.png"))
    if not paths or [p.name for p in paths] != sorted(p.name for p in candidate.glob("[0-9]*.png")):
        raise ValueError("Supply two folders with the same numbered captures.")
    if luma:
        return luma_comparison(paths, candidate, pitch)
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
    parser.add_argument("--luma", action="store_true", help="Measure luma, edge detail and residual pulses.")
    parser.add_argument("--pitch", type=int, nargs="+", help="Horizontal and optional vertical pitch, e.g. 12 or 21 18.")
    args = parser.parse_args()
    if args.pitch and (not args.luma or min(args.pitch) < 2 or len(args.pitch) > 2):
        parser.error("--pitch requires --luma and one or two integers >= 2.")
    pitch = (args.pitch[0], args.pitch[-1]) if args.pitch else None
    compare(args.reference, args.candidate, args.luma, pitch)
