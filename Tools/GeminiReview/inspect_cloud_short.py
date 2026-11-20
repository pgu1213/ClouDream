"""Archive and inspect every decoded frame of the user's public cloud-making short."""

import argparse
import hashlib
import json
from pathlib import Path
import subprocess
import sys

from PIL import Image, ImageDraw, ImageFont, ImageOps, ImageChops, ImageStat

WORKSPACE = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(WORKSPACE / '.utmp/cloud-media'))
import yt_dlp
import imageio_ffmpeg

ROOT = Path('D:/AI/Codex/CloudVideo_76auVTgiiaw_2026-11-05')
VIDEO_ID = '76auVTgiiaw'


def write_json(path, value):
    """Save provenance and frame coverage in UTF-8."""
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(json.dumps(value, ensure_ascii=False, indent=2), encoding='utf-8')


def fetch():
    """Download a public visual stream for analysis without cookies, account login, or DRM bypass."""
    folder = ROOT / '01_Source'
    folder.mkdir(parents=True, exist_ok=True)
    options = {'format': 'bestvideo[height<=1080][ext=mp4]/best[height<=1080]/best',
               'outtmpl': str(folder / 'source.%(ext)s'), 'noplaylist': True, 'quiet': True,
               'no_warnings': True}
    with yt_dlp.YoutubeDL(options) as downloader:
        info = downloader.extract_info('https://www.youtube.com/watch?v=' + VIDEO_ID, download=True)
        metadata = {key: info.get(key) for key in ['id', 'title', 'description', 'duration', 'uploader',
                    'channel_url', 'webpage_url', 'upload_date', 'width', 'height', 'fps', 'format_id', 'ext']}
        metadata['local_video'] = downloader.prepare_filename(info)
        metadata['subtitle_languages'] = list(info.get('subtitles', {}))
        metadata['automatic_caption_languages'] = list(info.get('automatic_captions', {}))
    write_json(folder / 'metadata.json', metadata)
    print(json.dumps(metadata, ensure_ascii=False))


def decode_all():
    """Decode native frames once with presentation timestamps; do not substitute periodic screenshots."""
    metadata = json.loads((ROOT / '01_Source/metadata.json').read_text(encoding='utf-8'))
    destination = ROOT / '02_AllFrames'
    destination.mkdir(parents=True, exist_ok=True)
    if list(destination.glob('frame_*.png')):
        raise RuntimeError('Native frames already exist; reuse their index or choose a new ROOT instead of overwriting evidence.')
    command = [imageio_ffmpeg.get_ffmpeg_exe(), '-hide_banner', '-i', metadata['local_video'],
               '-an', '-vf', 'showinfo', '-fps_mode', 'passthrough', '-compression_level', '2',
               str(destination / 'frame_%06d.png')]
    result = subprocess.run(command, capture_output=True, text=True, encoding='utf-8', errors='replace')
    (ROOT / '01_Source/decode.log').write_text(result.stderr, encoding='utf-8')
    result.check_returncode()
    import re
    times = [float(value) for value in re.findall(r'\bn:\s*\d+\s+pts:.*?\bpts_time:([\d.+-]+)', result.stderr)]
    paths = sorted(destination.glob('frame_*.png'))
    assert len(paths) == len(times), (len(paths), len(times))
    frames = []
    previous = None
    previous_hash = None
    for index, (path, seconds) in enumerate(zip(paths, times), 1):
        with Image.open(path) as image:
            raw_hash = hashlib.sha256(image.tobytes()).hexdigest()
            thumbnail = image.convert('RGB').resize((96, 170))
        delta = 0.0
        if previous:
            delta = sum(ImageStat.Stat(ImageChops.difference(previous, thumbnail)).mean) / 3
        frames.append({'frame_number': index, 'pts_seconds': seconds, 'path': str(path),
                       'pixel_sha256': raw_hash, 'identical_to_previous': raw_hash == previous_hash,
                       'thumbnail_mean_RGB_delta': delta})
        previous = thumbnail
        previous_hash = raw_hash
    write_json(ROOT / '02_AllFrames/index.json', {'frame_count': len(frames), 'native_fps_metadata': metadata['fps'],
        'first_pts': times[0], 'last_pts': times[-1], 'all_native_frames_decoded': True, 'frames': frames})
    print('DECODED ALL', len(frames), 'frames', times[0], times[-1])


def boards(stride=1, label='all', per_board=24):
    """Keep sequential frame coverage visible; all originals remain available for full-size node inspection."""
    index = json.loads((ROOT / '02_AllFrames/index.json').read_text(encoding='utf-8'))
    selected = index['frames'][::stride]
    folder = ROOT / '03_Boards' / label
    folder.mkdir(parents=True, exist_ok=True)
    font = ImageFont.truetype('C:/Windows/Fonts/segoeui.ttf', 16)
    cell_w, cell_h = 270, 506
    columns = 4
    rows = (per_board + columns - 1) // columns
    result = []
    for offset in range(0, len(selected), per_board):
        group = selected[offset:offset + per_board]
        sheet = Image.new('RGB', (columns * cell_w, rows * cell_h + 32), '#152033')
        draw = ImageDraw.Draw(sheet)
        draw.text((8, 4), f'{VIDEO_ID} / {label} / source frame numbers and PTS', font=font, fill='white')
        for position, frame in enumerate(group):
            x = position % columns * cell_w
            y = position // columns * cell_h + 32
            draw.text((x + 5, y + 2), f"F{frame['frame_number']:04d} / {frame['pts_seconds']:.3f}s", font=font, fill='#ffe1a1')
            with Image.open(frame['path']) as source:
                reduced = ImageOps.contain(source.convert('RGB'), (cell_w, cell_h - 27))
                sheet.paste(reduced, (x + (cell_w - reduced.width) // 2, y + 27))
        path = folder / f'sheet_{offset // per_board:03d}.png'
        sheet.save(path)
        result.append({'path': str(path), 'first_frame': group[0]['frame_number'], 'last_frame': group[-1]['frame_number'],
                       'first_pts': group[0]['pts_seconds'], 'last_pts': group[-1]['pts_seconds'],
                       'frame_numbers': [frame['frame_number'] for frame in group]})
    write_json(folder / 'index.json', {'stride': stride, 'per_board': per_board, 'boards': result})
    print(label, len(result), 'boards')


if __name__ == '__main__':
    parser = argparse.ArgumentParser()
    parser.add_argument('action', choices=['fetch', 'decode', 'boards'])
    parser.add_argument('--stride', type=int, default=1)
    parser.add_argument('--label', default='all')
    args = parser.parse_args()
    if args.action == 'fetch':
        fetch()
    elif args.action == 'decode':
        decode_all()
    else:
        boards(args.stride, args.label)
