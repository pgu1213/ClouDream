"""Sample both public trailers at exact two-second frame intervals and preserve timestamp provenance."""

from pathlib import Path
import json
import subprocess
import sys

HERE = Path(__file__).resolve().parent
ROOT = Path('D:/AI/Codex/CloudSceneResearch_2026-11-11')
sys.path.insert(0, str(HERE.parents[1] / '.utmp/cloud-media'))
import imageio_ffmpeg
from make_boards import sheet


def extract(folder):
    """Inspect all sampled shots; this is not an exhaustive frame-by-frame or temporal stability test."""
    metadata = json.loads((folder / 'metadata.json').read_text(encoding='utf-8'))
    output = folder / 'Frames_2s'
    output.mkdir(exist_ok=True)
    every = int(metadata['fps'] * 2)
    args = [imageio_ffmpeg.get_ffmpeg_exe(), '-hide_banner', '-loglevel', 'error', '-i', metadata['local_video'],
            '-vf', r'select=not(mod(n\,' + str(every) + '))', '-fps_mode', 'passthrough', '-start_number', '0', '-y', str(output / 'frame_%03d.png')]
    subprocess.run(args, check=True)
    paths = sorted(output.glob('frame_*.png'))
    records = [dict(path=str(path), seconds=index * 2, source_frame=index * every, source_url=metadata['webpage_url']) for index, path in enumerate(paths)]
    (folder / 'frame_index.json').write_text(json.dumps(records, indent=2), encoding='utf-8')
    for begin in range(0, len(paths), 24):
        sheet(paths[begin:begin + 24], ROOT / '02_Analysis' / (folder.name + '_Frames_' + str(begin // 24 + 1) + '.jpg'), 4, 480, 300)
    print(folder.name, len(paths), flush=True)


if __name__ == '__main__':
    for directory in sorted((ROOT / '01_References/Videos').iterdir()):
        if (directory / 'metadata.json').is_file():
            extract(directory)
