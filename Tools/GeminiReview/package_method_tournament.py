"""Assemble readable comparison evidence and preserve unselected routes as records."""

from pathlib import Path
from PIL import Image, ImageDraw, ImageFont
import json
import shutil
import hashlib

ROOT = Path('D:/AI/Codex/CloudMethodTournament_2026-11-07')
METHODS = ['A_SurfaceField', 'B_CurvedBrush', 'C_TrueVolume', 'D_HybridBoundary', 'E_ScreenPaint']
FONT = 'C:/Windows/Fonts/arial.ttf'


def font(size):
    """Use a local font with consistent evidence-board labels."""
    return ImageFont.truetype(FONT, size)


def fit(image, width, height):
    """Preserve aspect ratio while placing a capture in its labelled comparison cell."""
    image = image.convert('RGB')
    image.thumbnail((width, height), Image.Resampling.LANCZOS)
    result = Image.new('RGB', (width, height), '#17212e')
    result.paste(image, ((width-image.width)//2, (height-image.height)//2))
    return result


def overview(revision='R1', overrides=None):
    """Show every built method at the same three registered views, without cropping away defects."""
    overrides = overrides or {}
    board = Image.new('RGB', (2200, 1210), '#111b27')
    draw = ImageDraw.Draw(board)
    draw.text((25, 15), 'FIVE ACTUALLY BUILT METHODS / '+revision, font=font(30), fill='white')
    draw.text((25, 58), 'Shared guide / registered cameras / same sun and exposure / no composition matching score', font=font(19), fill='#bfd2e8')
    for column, method in enumerate(METHODS):
        source = overrides.get(method, revision)
        x = column*440
        draw.text((x+10, 105), method, font=font(23), fill='#f2d6a6')
        for row, view in enumerate(['Front', 'Close', 'Edge']):
            path = ROOT/'02_Renders'/source/(method+'_'+view+'_L0.png')
            board.paste(fit(Image.open(path), 430, 325), (x+5, 142+row*352))
            draw.text((x+12, 469+row*352), view+' / '+source, font=font(18), fill='#c5d6e9')
    label = revision
    if overrides:
        label = 'SelectedVariants'
    path = ROOT/'07_Trials_Record'/('Comparison_'+label+'.jpg')
    board.save(path, quality=95)
    return path


def selected_boards(method, revision):
    """Show the selected asset, reference principles, and the remaining close-up gap side by side."""
    canvas = Image.new('RGB', (1800,1200), '#111b27')
    draw = ImageDraw.Draw(canvas)
    draw.text((24,16), 'SELECTED RELATIVE BEST / '+method+' / '+revision, font=font(30), fill='white')
    draw.text((24,59), 'Still below target: broad paint fragments and 2D value grouping remain incomplete.', font=font(22), fill='#f0c9a0')
    items = [
        ('USER REFERENCE / design principles, not composition score', ROOT/'01_Reference/Reference-original.png'),
        ('SELECTED / front', ROOT/'02_Renders'/revision/(method+'_Front_L0.png')),
        ('REFERENCE / broken light-shadow boundary', ROOT/'01_Reference/upper-emphasis.png'),
        ('SELECTED / close-up exposes remaining limitations', ROOT/'02_Renders'/revision/(method+'_Close_L0.png')),
    ]
    # Prepared input copies retain their ID as filename; fall back to original copied references.
    for index, (label, path) in enumerate(items):
        if not path.exists():
            if index==0:path = Path('D:/AI/Codex/CloudLightingMechanism_2026-11-06/01_Reference/Reference_original.png')
            if index==2:path = Path('D:/AI/Codex/CloudLightingMechanism_2026-11-06/01_Reference/upper-emphasis.png')
        x = (index%2)*900
        y = 110+(index//2)*535
        draw.text((x+16,y),label,font=font(20),fill='#c5d6e9')
        canvas.paste(fit(Image.open(path),875,490),(x+12,y+31))
    canvas.save(ROOT/'06_Final/Selected_Review_Board.jpg',quality=95)
    frames = []
    for index in range(8):
        path = ROOT/'02_Renders/FinalCandidate'/(method+'_Orbit_'+str(index).zfill(2)+'.png')
        if path.exists():
            frames.append(fit(Image.open(path),800,640))
    if frames:
        frames[0].save(ROOT/'06_Final/Orbit_8_Samples.gif',save_all=True,append_images=frames[1:],duration=450,loop=0)


def preserve_sources():
    """Copy the implementation and field generator used by GPT into the reviewable output."""
    source = Path(__file__).parent
    for name in ['build_method_tournament.py', 'prepare_tournament_fields.py', 'prepare_method_tournament.py',
                 'package_method_tournament.py', 'refine_method_tournament.py', 'finalize_method_tournament.py', 'selected_cloud_lighting.py']:
        path = source/name
        if path.exists():
            shutil.copy2(path, ROOT/'05_Source'/name)


def verify_inputs():
    """Rehash the supplied native assets to prove previous iterations were preserved."""
    records = json.loads((ROOT/'04_Validation/input_hashes.json').read_text())
    for record in records:
        with Path(record['path']).open('rb') as stream:
            record['sha256_after'] = hashlib.file_digest(stream, 'sha256').hexdigest()
        record['unchanged'] = record['sha256_after'] == record['sha256']
    (ROOT/'04_Validation/input_preservation.json').write_text(json.dumps(records, indent=2), encoding='utf-8')
    if not all(record['unchanged'] for record in records):
        raise RuntimeError('Original asset hash changed.')


if __name__ == '__main__':
    print(overview())
    preserve_sources()
    verify_inputs()
