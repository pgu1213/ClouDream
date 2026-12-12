"""OKLab for palettes: display sRGB 0..1 <-> OKLab (numpy arrays, last axis = 3)"""
import numpy as np

M1 = np.array([[.4122214708, .5363325363, .0514459929], [.2119034982, .6806995451, .1073969566], [.0883024619, .2817188376, .6299787005]])
M2 = np.array([[.2104542553, .7936177850, -.0040720468], [1.9779984951, -2.4285922050, .4505937099], [.0259040371, .7827717662, -.8086757660]])


def to_lin(c):
    c = np.asarray(c, float)
    return np.where(c <= .04045, c / 12.92, ((c + .055) / 1.055) ** 2.4)


def to_srgb(c):
    c = np.clip(c, 0, None)
    return np.where(c <= .0031308, c * 12.92, 1.055 * c ** (1 / 2.4) - .055)


def lab(srgb):
    return np.cbrt(to_lin(srgb) @ M1.T) @ M2.T


def lin_of(ok):
    return (np.asarray(ok, float) @ np.linalg.inv(M2).T) ** 3 @ np.linalg.inv(M1).T


def rgb(ok):
    return np.clip(to_srgb(lin_of(ok)), 0, 1)


def hexa(c):
    return "#" + "".join(f"{int(round(float(np.clip(v, 0, 1)) * 255)):02x}" for v in c)


def unhex(h):
    h = h.lstrip("#")
    return np.array([int(h[i:i + 2], 16) / 255 for i in (0, 2, 4)])


def lch(h):
    """hex -> (lightness, chroma, hue in degrees)"""
    l, a, b = lab(unhex(h))
    return np.array([l, np.hypot(a, b), np.degrees(np.arctan2(b, a)) % 360])


def _fit(l, h, c):
    """largest share of the chroma that fits the screen"""
    r = np.radians(h)
    for k in np.linspace(1, 0, 41):
        raw = lin_of([l, c * k * np.cos(r), c * k * np.sin(r)])
        if raw.min() >= -1e-4 and raw.max() <= 1.0001:
            return k, raw
    return 0.0, lin_of([l, 0, 0])


def from_lch(l, c, h):
    """(lightness, chroma, hue) -> hex. A colour that does not fit the screen gets a little darker first (max .06), then greyer: no chalky lights"""
    l = min(max(float(l), 0.0), 1.0)
    best = None
    for d in np.linspace(0, .06, 7):
        k, raw = _fit(l - d, h, c)
        if best is None or k > best[0] + .02:
            best = k, raw
        if k > .97:
            break
    return hexa(to_srgb(best[1]))


def shift(h, dl=0.0, kc=1.0, dh=0.0):
    """move one colour: lightness + dl, chroma x kc, hue + dh degrees"""
    l, c, hue = lch(h)
    return from_lch(l + dl, c * kc, hue + dh)


def mix(h1, h2, t):
    return hexa(rgb(lab(unhex(h1)) * (1 - t) + lab(unhex(h2)) * t))
