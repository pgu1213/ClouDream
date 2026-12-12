import bpy, numpy as np, sys, json, os
# usage: blender -b --python palette.py -- Day.png Sunset.png Night.png
args = sys.argv[sys.argv.index('--') + 1:]
def load(p, W=800):
    im = bpy.data.images.load(p); w, h = im.size
    a = np.array(im.pixels[:], dtype=np.float32).reshape(h, w, 4)[::-1, :, :3]
    H = int(h * W / w); ys = (np.arange(H) * h / H).astype(int); xs = (np.arange(W) * w / W).astype(int)
    return a[ys][:, xs]
def srgb2lin(c): return np.where(c <= 0.04045, c / 12.92, ((c + 0.055) / 1.055) ** 2.4)
def lab(c):
    l = srgb2lin(np.clip(c, 0, 1)); M = np.array([[0.4124, 0.3576, 0.1805], [0.2126, 0.7152, 0.0722], [0.0193, 0.1192, 0.9505]])
    xyz = l @ M.T / np.array([0.95047, 1.0, 1.08883]); f = np.where(xyz > 0.008856, np.cbrt(xyz), 7.787 * xyz + 16 / 116)
    return np.stack([116 * f[..., 1] - 16, 500 * (f[..., 0] - f[..., 1]), 200 * (f[..., 1] - f[..., 2])], -1)
def desc(L, rgb):
    if len(L) == 0: return None
    m = L.mean(0); c = rgb.mean(0)
    return {'L': round(float(m[0]), 1), 'a': round(float(m[1]), 1), 'b': round(float(m[2]), 1),
            'h': round(float((np.degrees(np.arctan2(m[2], m[1])) + 360) % 360)), 'C': round(float(np.hypot(m[1], m[2])), 1),
            'srgb': '#%02x%02x%02x' % tuple(int(np.clip(v, 0, 1) * 255) for v in c),
            'lin': [round(float(v), 4) for v in srgb2lin(c)]}
imgs = {os.path.splitext(os.path.basename(p))[0]: load(p) for p in args}
labs = {k: lab(v) for k, v in imgs.items()}
out = {}
# cloud mask: sunset image -> clouds are low-chroma-ish/high L relative to sky? use sunset: sky region is upper band with hue 230-260 OR saturated orange.
# Robust approach: manual region masks. Sunset & Night share composition -> use sunset luminance zones on left/bottom cumulus region (x<0.42 or y>0.55).
for k, L in labs.items():
    H, W, _ = L.shape; yy, xx = np.mgrid[0:H, 0:W] / np.array([H, W])[:, None, None]
    if k.lower().startswith('day'):
        C = np.hypot(L[..., 1], L[..., 2])
        cloud = (L[..., 2] > -10)       # day sky is saturated cyan (b* << 0)
        sky = (L[..., 2] < -17)
        skyTop = sky & (yy < 0.25); skyHor = sky & (yy > 0.40) & (yy < 0.70)
    else:
        # foreground cumulus mass in shared composition: left 40% of frame + lower 45%
        cloud = (xx < 0.40) | (yy > 0.62)
        skyTop = (yy < 0.08) & (xx > 0.30) & (xx < 0.60)
        skyHor = (yy > 0.36) & (yy < 0.42) & (xx > 0.62) & (xx < 0.72)
        sky = skyTop | skyHor
    print(k, 'px', L.shape, 'cloud', cloud.mean(), 'skyTop', skyTop.mean(), 'skyHor', skyHor.mean(), 'Lrange', L[...,0].min(), L[...,0].max(), 'b*', np.percentile(L[...,2],[5,50,95]))
    cl = L[cloud]; rg = imgs[k][cloud]; lum = cl[:, 0]
    qs = np.percentile(lum, [0, 10, 30, 50, 70, 90, 100])
    bands = {}
    for i, name in enumerate(['shadow_0_10', 'shade_10_30', 'mid_30_50', 'mid_50_70', 'light_70_90', 'lit_90_100']):
        sel = (lum >= qs[i]) & (lum <= qs[i + 1])
        bands[name] = desc(cl[sel], rg[sel])
    out[k] = {'zones': bands, 'sky_top': desc(L[skyTop], imgs[k][skyTop]), 'sky_horizon': desc(L[skyHor], imgs[k][skyHor]),
              'cloud_minus_skytop_dL': round(float(lum.mean() - L[skyTop][:, 0].mean()), 1),
              'lit_minus_shadow_dL': round(bands['lit_90_100']['L'] - bands['shadow_0_10']['L'], 1)}
print('JSON' + json.dumps(out, indent=1, ensure_ascii=False))
