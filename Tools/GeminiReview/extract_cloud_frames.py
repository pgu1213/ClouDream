"""Extract time-indexed source frames and lossless contact sheets for Gemini visual analysis."""

import argparse
import json
from pathlib import Path
import subprocess
import sys
from PIL import Image, ImageDraw, ImageFont, ImageOps

sys.path.insert(0, str(Path(__file__).resolve().parents[2] / ".utmp/cloud-media"))
import imageio_ffmpeg

ROOT = Path("D:/AI/Codex/CloudPaint_Rebuild_2026-11-04/01_References")


def extract(video_id, interval=1.0, start=0.0, end=None, label="overview"):
    """Keep source pixels unchanged and place time labels only on separate overview sheets."""
    directory = ROOT / video_id
    metadata = json.loads((directory / "metadata.json").read_text(encoding="utf-8"))
    if end is None:
        end = metadata["duration"] - .15
    destination = directory / label
    destination.mkdir(parents=True, exist_ok=True)
    frames = []
    time = start
    while time <= end:
        path = destination / f"frame_{time:07.3f}.png"
        command = [imageio_ffmpeg.get_ffmpeg_exe(), "-hide_banner", "-loglevel", "error",
                   "-ss", str(time), "-i", metadata["local_video"], "-frames:v", "1", "-y", str(path)]
        subprocess.run(command, check=True, capture_output=True)
        frames.append({"seconds": round(time, 3), "path": str(path)})
        time += interval
    boards = []
    font = ImageFont.truetype("C:/Windows/Fonts/segoeui.ttf", 20)
    cell_w, cell_h = 480, 300
    if metadata["width"] < metadata["height"]:
        cell_w, cell_h = 240, 455
    for offset in range(0, len(frames), 12):
        group = frames[offset:offset + 12]
        sheet = Image.new("RGB", (cell_w * 4, cell_h * 3 + 42), "#152030")
        draw = ImageDraw.Draw(sheet)
        draw.text((8, 5), f"{video_id} | {metadata['title']} | {label}", font=font, fill="white")
        for index, entry in enumerate(group):
            x = (index % 4) * cell_w
            y = (index // 4) * cell_h + 42
            with Image.open(entry["path"]) as frame:
                reduced = ImageOps.contain(frame.convert("RGB"), (cell_w, cell_h - 28))
                sheet.paste(reduced, (x + (cell_w - reduced.width) // 2, y + 28))
            draw.text((x + 5, y + 1), f"t={entry['seconds']:06.2f}s", font=font, fill="#ffddaa")
        board = destination / f"sheet_{offset // 12:02d}.png"
        sheet.save(board)
        boards.append({"path": str(board), "first_seconds": group[0]["seconds"], "last_seconds": group[-1]["seconds"]})
    result = {"video_id": video_id, "title": metadata["title"], "interval_seconds": interval,
              "extraction": "ffmpeg timestamp seek; source pixels unmodified; labels only on contact sheets",
              "frames": frames, "boards": boards}
    (destination / "index.json").write_text(json.dumps(result, ensure_ascii=False, indent=2), encoding="utf-8")
    return result


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--video")
    parser.add_argument("--interval", type=float, default=1)
    parser.add_argument("--start", type=float, default=0)
    parser.add_argument("--end", type=float)
    parser.add_argument("--label", default="overview")
    args = parser.parse_args()
    ids = ["BaPdpTnHPSU", "QyhDqCu4ERU", "gO6crfvY7mM"]
    if args.video:
        ids = [args.video]
    for video_id in ids:
        result = extract(video_id, args.interval, args.start, args.end, args.label)
        print(f"{video_id}: {len(result['frames'])} source frames, {len(result['boards'])} sheets")
