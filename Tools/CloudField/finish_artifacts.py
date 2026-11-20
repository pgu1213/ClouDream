"""Archive the field explorer sources, input checks, native package audit and a screenshot gallery."""

from pathlib import Path
import hashlib
import json
import shutil
import tarfile
from PIL import Image, ImageDraw, ImageFont

ROOT = Path('D:/AI/Codex/CloudFieldExplore_2026-11-11')
HERE = Path(__file__).resolve().parent


def summarize_input():
    """Compute observed camera speed from independently recorded elapsed time and travelled distance."""
    data = json.loads((ROOT / '02_Validation/input_probe.json').read_text())
    if not data['Complete'] or not data['InputSettingsRestored'] or not data['ReleasedThroughGameFrames']:
        raise RuntimeError('Final input/cleanup proof incomplete')
    results = []
    for item in data['Phases']:
        record = dict(name=item['Name'], measured_speed=item['Distance'] / item['Duration'],
            requested_speed=item['ExpectedSpeed'], movement_frames=item['MoveFrames'],
            rendered_frames=item['RenderFrames'], yaw_change=item['YawChange'])
        results.append(record)
    (ROOT / '02_Validation/input_summary.json').write_text(json.dumps(results, indent=2), encoding='utf-8')
    print(results)


def gallery():
    """Present actual normal Play screenshots without painting or generating substitute cloud imagery."""
    labels = [('Overview_Final', 'Overview / default35m/s'), ('Near_F2', 'F2 / near inspection'),
              ('Side_F3', 'F3 / side and upper layer'), ('W_default35', 'Actual W movement / history reset'),
              ('Fast_1', '1 / Fast'), ('Quality_3', '3 / Quality')]
    board = Image.new('RGB', (1920, 900), '#0c1927')
    font = ImageFont.truetype('C:/Windows/Fonts/arial.ttf', 20)
    draw = ImageDraw.Draw(board)
    for index, (label, title) in enumerate(labels):
        image = Image.open(ROOT / '01_Captures' / (label + '.png')).convert('RGB')
        image.thumbnail((630, 410))
        left = (index % 3) * 640
        top = (index // 3) * 450
        draw.text((left + 8, top + 6), title, fill='white', font=font)
        board.paste(image, (left + 5, top + 35))
    board.save(ROOT / 'CloudField_Play_Gallery.jpg', quality=96)


def package_audit():
    """Verify native export completion and exclude the user's before-field backup scene from distribution."""
    package = ROOT / 'CloudFieldExplore.unitypackage'
    if not package.exists():
        return
    paths = []
    with tarfile.open(package, 'r:gz') as archive:
        for entry in archive:
            if entry.name.endswith('/pathname'):
                paths.append(archive.extractfile(entry).read().decode('utf-8'))
    if 'Assets/CloudVolumeField/Scenes/CloudFieldExplore.unity' not in paths:
        raise RuntimeError('Missing field scene')
    if any('BeforeField_' in path for path in paths):
        raise RuntimeError('User backup must remain local, outside the exported package')
    with package.open('rb') as stream:
        digest = hashlib.file_digest(stream, 'sha256').hexdigest()
    result = dict(bytes=package.stat().st_size, sha256=digest, paths=paths,
        note='Native Unity export read through gzip/tar EOF; separate clean-project import and standalone build not tested.')
    (ROOT / '02_Validation/package.json').write_text(json.dumps(result, indent=2), encoding='utf-8')


def archive():
    """Preserve only implementation and orchestration, without local executables, credentials or caches."""
    for source in HERE.rglob('*'):
        if not source.is_file() or '__pycache__' in source.parts:
            continue
        target = ROOT / '04_Source' / source.relative_to(HERE)
        target.parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(source, target)
    shutil.copy2(HERE / 'README.md', ROOT / 'README.md')


if __name__ == '__main__':
    summarize_input()
    gallery()
    package_audit()
    archive()
