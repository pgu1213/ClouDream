"""Archive final MCP checks, inspect exported package structure and locate engine differences."""

from pathlib import Path
import hashlib
import json
import shutil
import tarfile
import numpy as np
from PIL import Image, ImageFilter, ImageDraw, ImageFont
from mcp_client import UnityMcp

ROOT = Path('D:/AI/Codex/CloudUnityTransfer_2026-11-11')
HERE = Path(__file__).resolve().parent


def save_json(path, value):
    """Keep complete native tool results and compact derived metrics as UTF-8 evidence."""
    path.write_text(json.dumps(value, ensure_ascii=False, indent=2), encoding='utf-8')


def archive_checks():
    """Read the real final scene/shader/console state through the pinned Unity MCP server."""
    client = UnityMcp(instance='testCloud@11e57f70ccad0136')
    for name in ['reload-validate', 'shader-messages', 'status']:
        code = (HERE / 'Requests' / (name + '.cs.txt')).read_text(encoding='utf-8')
        value = client.call('execute_code', dict(action='execute', code=code))
        save_json(ROOT / '05_Validation' / (name + '.mcp.json'), value)
    console = client.call('read_console', dict(action='get', types=['error', 'warning'], count=15, include_stacktrace=True))
    save_json(ROOT / '05_Validation/console.mcp.json', console)


def inspect_package():
    """Check the completed native Unity export's tar structure without reimporting or touching the project."""
    package = ROOT / 'CloudVolumeTransfer.unitypackage'
    with tarfile.open(package, 'r:gz') as archive:
        paths = []
        for entry in archive:
            if entry.name.endswith('/pathname'):
                paths.append(archive.extractfile(entry).read().decode('utf-8'))
    expected = ['Assets/CloudVolumeTransfer/Scenes/CloudVolumeTransferTest.unity',
                'Assets/CloudVolumeTransfer/Shaders/CloudTransfer.compute',
                'Assets/CloudVolumeTransfer/Shaders/CloudTransferDisplay.shader']
    for path in expected:
        if path not in paths:
            raise RuntimeError('Export missing ' + path)
    if not all(path.startswith('Assets/CloudVolumeTransfer') for path in paths):
        raise RuntimeError('Unexpected exported project content')
    save_json(ROOT / '05_Validation/package.json', dict(bytes=package.stat().st_size,
        sha256=hashlib.file_digest(package.open('rb'), 'sha256').hexdigest(),
        entries=paths, note='Native Unity export inspected to tar EOF. Independent reimport/build was not tested.'))


def inspect_boundaries():
    """Test whether high pixel differences occur in the source silhouette band or internal tone boundaries."""
    records = json.loads((ROOT / '05_Validation/pixel_comparison.json').read_text())
    result = []
    for item in records:
        before = np.asarray(Image.open(item['blender']).convert('RGB'), dtype=np.float32)
        after = np.asarray(Image.open(item['unity']).convert('RGB'), dtype=np.float32)
        foreground = np.max(abs(before - before[0, 0]), axis=2) > 5
        mask = Image.fromarray(foreground.astype(np.uint8) * 255)
        inner = np.asarray(mask.filter(ImageFilter.MinFilter(7))) > 0
        outer = np.asarray(mask.filter(ImageFilter.MaxFilter(7))) > 0
        band = outer & ~inner
        difference = abs(before - after)
        high = difference.max(axis=2) > 16
        result.append(dict(id=item['id'], view=item['view'], sun=item['sun'],
            band_width='3px inside/outside threshold-derived silhouette, not physical alpha',
            band_mean_rgb=float(difference[band].mean()), interior_mean_rgb=float(difference[inner].mean()),
            high_pixels=int(high.sum()), high_pixels_in_band=int((high & band).sum()),
            fraction_high_in_band=float((high & band).sum() / max(1, high.sum()))))
    save_json(ROOT / '05_Validation/silhouette_differences.json', result)
    item = next(row for row in records if row['id'] == 'L02' and row['view'] == 'Side')
    before = Image.open(item['blender']).convert('RGB')
    after = Image.open(item['unity']).convert('RGB')
    error = np.max(abs(np.asarray(before, dtype=np.float32) - np.asarray(after, dtype=np.float32)), axis=2)
    heat = np.stack([np.minimum(error * 6, 255), np.minimum(error * 2, 255), np.zeros_like(error)], axis=2).astype(np.uint8)
    board = Image.new('RGB', (1536, 455), '#111c29')
    draw = ImageDraw.Draw(board)
    font = ImageFont.truetype('C:/Windows/Fonts/arial.ttf', 18)
    for index, (label, picture) in enumerate([('Blender L02 Side', before), ('Unity normal Play', after), ('Max-channel absolute error x6/x2', Image.fromarray(heat))]):
        draw.text((index * 512 + 8, 8), label, fill='white', font=font)
        board.paste(picture.resize((512, 410)), (index * 512, 40))
    board.save(ROOT / 'Blender_Unity_Difference.jpg', quality=97)


def archive_sources():
    """Freeze the exact implementation and orchestration used for these captures, without caches or credentials."""
    for source in HERE.rglob('*'):
        if not source.is_file() or '__pycache__' in source.parts:
            continue
        target = ROOT / '06_Source' / source.relative_to(HERE)
        target.parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(source, target)


if __name__ == '__main__':
    archive_checks()
    inspect_package()
    inspect_boundaries()
    archive_sources()
    print('Final MCP checks, native package inspection, difference localization and source archive saved.')
