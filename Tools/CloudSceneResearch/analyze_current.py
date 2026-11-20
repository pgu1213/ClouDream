"""Measure only the current flat-background capture; do not invent reference-game segmentation or physical alpha."""

from pathlib import Path
import json
import numpy as np
from PIL import Image, ImageDraw, ImageFont
from make_boards import sheet

ROOT = Path('D:/AI/Codex/CloudSceneResearch_2026-11-11')


def analyze():
    """Estimate visible non-background pixels and label the large empty lower region in this one current view."""
    path = ROOT / '01_References/CurrentField/Overview_Final.png'
    image = Image.open(path).convert('RGB')
    rgb = np.asarray(image)
    top = 112
    roi = rgb[top:]
    packed = roi[..., 0].astype(np.int32) * 65536 + roi[..., 1].astype(np.int32) * 256 + roi[..., 2]
    values, counts = np.unique(packed, return_counts=True)
    mode = int(values[counts.argmax()])
    background = np.array([mode // 65536, (mode // 256) % 256, mode % 256])
    distance = abs(roi.astype(np.int16) - background).max(axis=2)
    occupancy = distance > 8
    records = dict(source=str(path), background_rgb=background.tolist(), excluded_top_pixels=top,
        method='Approximate visible RGB departure from modal flat background by max-channel difference>8. Not physical alpha or visibility segmentation for reference games.',
        visible_pixel_fraction=float(occupancy.mean()), sensitivity={str(t):float((distance > t).mean()) for t in [4, 8, 12]}, bands=[])
    result = image.copy()
    draw = ImageDraw.Draw(result)
    font = ImageFont.truetype('C:/Windows/Fonts/arial.ttf', 21)
    for index, band in enumerate(np.array_split(occupancy, 3, axis=0)):
        y = top + (index * occupancy.shape[0]) // 3
        ratio = float(band.mean())
        records['bands'].append(dict(index=index, visible_fraction=ratio))
        draw.line((0, y, image.width, y), fill='#ffb76b', width=2)
        label = 'Current field / band' + str(index + 1) + ': ' + format(ratio * 100, '.1f') + '% non-background'
        draw.rectangle((10, y + 7, 560, y + 40), fill='#102335')
        draw.text((18, y + 12), label, font=font, fill='white')
    result.save(ROOT / '02_Analysis/Current_Field_EmptySpace.jpg', quality=96)
    (ROOT / '02_Analysis/current_screen_occupancy.json').write_text(json.dumps(records, indent=2), encoding='utf-8')
    print(records)
    refs = ROOT / '01_References/Videos'
    paths = [ROOT / '01_References/CurrentField/Overview_Final.png',
        refs / 'Sky_Flight/Frames_2s/frame_010.png', refs / 'LostSkies_Gameplay/Frames_2s/frame_009.png',
        ROOT / '01_References/CurrentField/Side_F3.png',
        refs / 'Sky_Flight/Frames_2s/frame_040.png', refs / 'LostSkies_Gameplay/Frames_2s/frame_037.png']
    captions = ['CURRENT / 60-cloud field / overview', 'SKY / Flight trailer 00:20 / cloud wall and window',
        'LOST SKIES / gameplay trailer 00:18 / cloud sea', 'CURRENT / same field / side view',
        'SKY / Flight trailer 01:20 / vertical cloud room', 'LOST SKIES / gameplay trailer 01:14 / ship and sea']
    sheet(paths, ROOT / '02_Analysis/Current_Sky_Lost_Comparison.jpg', 3, 640, 425, captions)


if __name__ == '__main__':
    analyze()
