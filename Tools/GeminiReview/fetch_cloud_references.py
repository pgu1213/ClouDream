"""Download the user's three public reference videos for timestamped local visual analysis."""

import concurrent.futures
import json
from pathlib import Path
import sys

ROOT = Path("D:/AI/Codex/CloudPaint_Rebuild_2026-11-04")
sys.path.insert(0, str(Path(__file__).resolve().parents[2] / ".utmp/cloud-media"))
import yt_dlp

VIDEO_IDS = ["BaPdpTnHPSU", "QyhDqCu4ERU", "gO6crfvY7mM"]


def fetch(video_id):
    """Preserve a public visual stream and concise provenance without account cookies."""
    directory = ROOT / "01_References" / video_id
    directory.mkdir(parents=True, exist_ok=True)
    options = {
        "format": "bestvideo[height<=1080][ext=mp4]/best[height<=1080]/best",
        "outtmpl": str(directory / "source.%(ext)s"),
        "noplaylist": True,
        "quiet": True,
        "no_warnings": True,
    }
    with yt_dlp.YoutubeDL(options) as downloader:
        info = downloader.extract_info("https://www.youtube.com/watch?v=" + video_id, download=True)
        metadata = {key: info.get(key) for key in [
            "id", "title", "description", "duration", "uploader", "channel_url",
            "webpage_url", "upload_date", "width", "height", "fps", "format_id", "ext",
        ]}
        metadata["local_video"] = downloader.prepare_filename(info)
    (directory / "metadata.json").write_text(json.dumps(metadata, ensure_ascii=False, indent=2), encoding="utf-8")
    return {key: metadata[key] for key in ["id", "title", "duration", "width", "height", "local_video"]}


if __name__ == "__main__":
    with concurrent.futures.ThreadPoolExecutor(max_workers=3) as executor:
        results = list(executor.map(fetch, VIDEO_IDS))
    print(json.dumps(results, ensure_ascii=False, indent=2))
