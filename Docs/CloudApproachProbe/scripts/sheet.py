import bpy, numpy as np, sys
# usage: blender -b --python sheet.py -- out.png cols cellW img1 img2 ...
a = sys.argv[sys.argv.index('--') + 1:]
out, cols, cw = a[0], int(a[1]), int(a[2]); files = a[3:]
cells = []
for f in files:
    im = bpy.data.images.load(f); w, h = im.size
    px = np.array(im.pixels[:], dtype=np.float32).reshape(h, w, 4)
    import os
    if os.environ.get('CROP'):
        x0,y0,x1,y1=[float(v) for v in os.environ['CROP'].split(',')]
        px = px[::-1][int(y0*h):int(y1*h), int(x0*w):int(x1*w)][::-1]; h, w = px.shape[:2]
    ch = int(h * cw / w)
    ys = (np.arange(ch) * h / ch).astype(int); xs = (np.arange(cw) * w / cw).astype(int)
    cells.append(px[ys][:, xs])
ch = max(c.shape[0] for c in cells); rows = (len(cells) + cols - 1) // cols
canvas = np.ones((rows * ch, cols * cw, 4), np.float32)
for i, c in enumerate(cells):
    r, k = divmod(i, cols); r = rows - 1 - r
    canvas[r * ch + (ch - c.shape[0]):(r + 1) * ch, k * cw:(k + 1) * cw] = c
img = bpy.data.images.new('sheet', cols * cw, rows * ch, alpha=True)
img.pixels = canvas.ravel(); img.filepath_raw = out; img.file_format = 'PNG'; img.save()
