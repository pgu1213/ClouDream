"""Make labeled reference contact sheets; these are visual research artifacts, not implemented game results."""

from pathlib import Path
from PIL import Image, ImageDraw, ImageFont

ROOT = Path('D:/AI/Codex/CloudSceneResearch_2026-11-11')
FONT = ImageFont.truetype('C:/Windows/Fonts/arial.ttf', 19)


def sheet(paths, output, columns, width, height, captions=None):
    """Fit source frames without changing their composition and retain a filename label per tile."""
    rows = (len(paths) + columns - 1) // columns
    board = Image.new('RGB', (columns * width, rows * height), '#0c1927')
    draw = ImageDraw.Draw(board)
    for index, path in enumerate(paths):
        x = (index % columns) * width
        y = (index // columns) * height
        picture = Image.open(path).convert('RGB')
        picture.thumbnail((width - 8, height - 33))
        caption = path.stem
        if captions is not None:
            caption = captions[index]
        draw.text((x + 7, y + 3), caption, fill='white', font=FONT)
        board.paste(picture, (x + 4, y + 29))
    board.save(output, quality=94)


if __name__ == '__main__':
    folder = ROOT / '02_Analysis'
    folder.mkdir(parents=True, exist_ok=True)
    for name in ['Sky', 'LostSkies']:
        sheet(sorted((ROOT / '01_References' / name).glob('Screenshot_*.jpg')), folder / (name + '_Store_Contact.jpg'), 3, 560, 350)
    slides = sorted((ROOT / '01_References/Sky_ArtOfSky_GDC2020').glob('Slide-*.jpg'))
    for index in range(0, len(slides), 35):
        sheet(slides[index:index + 35], folder / ('Sky_Art_Slides_' + str(index // 35 + 1) + '.jpg'), 5, 350, 225)
