"""Screen-space checks for moving clouds. Run on a single numbered PNG sequence."""

import argparse
from pathlib import Path

import numpy as np
from PIL import Image


def measure(folder):
    files = sorted(folder.glob("[0-9]*.png"))
    if len(files) < 3:
        raise ValueError("Need at least three consecutive frames.")
    first = int(files[0].stem)
    prev = older = None
    flashes = []
    spread = []
    for i, path in enumerate(files):
        if int(path.stem) != first + i:
            raise ValueError(f"Missing frame before {path}")
        with Image.open(path) as image:
            frame = np.asarray(image.convert("L"), dtype=np.int16)
        if prev is not None and frame.shape != prev.shape:
            raise ValueError("Mixed resolutions.")
        hist = np.bincount(frame.ravel(), minlength=256).cumsum()
        lo, hi = np.searchsorted(hist, np.array([.1, .9]) * frame.size)
        spread.append(int(hi - lo))
        if older is not None:
            # A short light or dark pulse that returns to nearly the same value.
            # A fast real wisp passing this pixel also counts. Compare like paths.
            pulse = (np.abs(older - frame) <= 5) & (np.abs(prev - older) > 15) & (np.abs(prev - frame) > 15)
            flashes.append(np.count_nonzero(pulse) * 1e6 / frame.size)
        older, prev = prev, frame
    print(f"{folder.name} frames={len(files)}, mean pulses/M={np.mean(flashes):.2f}, "
          f"peak={max(flashes):.2f} at {files[np.argmax(flashes)+1].name}, "
          f"median Y90-Y10={np.median(spread):.1f}, frames below 20={sum(x < 20 for x in spread)}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("folders", nargs="+", type=Path)
    for directory in parser.parse_args().folders:
        measure(directory)
