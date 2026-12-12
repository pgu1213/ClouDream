"""Bake the tree-style cloud library (Docs/CloudArtStyle).

blender -b --factory-startup --python tree_forms.py -- [tower] [sea] [isle] [--preview]

Hierarchy of the trees: formation -> pads (bushes) -> puffs (leaf clusters) -> heads (leaves). Heads live on about half
of the surface, the rest stays calm. Near atlas: R8 signed distance. Far atlas (half resolution) RGBA8:
R distance, G distance blurred over a puff, B distance blurred over a mass, A random per puff.
"""
import math
import os
from pathlib import Path
import struct
import subprocess
import sys

import numpy as np

HERE = Path(__file__).resolve().parent
PROJECT = HERE.parents[1]
OUTPUT = PROJECT / 'Assets/ClouDream/LayeredClouds/Textures/Resources/ClouDreamSdf'
BUILD = PROJECT / 'Tools/CloudStyle/_build'
BAND, PUFF_BAND, MASS_BAND = .4, .8, 1.6
PUFF_SIGMA, MASS_SIGMA = .15, .60


def blur(a, sigma):
    r = int(math.ceil(2.6 * sigma))
    x = np.arange(-r, r + 1)
    k = np.exp(-x * x / (2 * sigma * sigma))
    k = (k / k.sum()).astype(np.float32)
    for ax in range(3):
        n = a.shape[ax]
        pad = [(0, 0)] * 3
        pad[ax] = (r, r)
        b = np.pad(a, pad, 'edge')
        size = n + 2 * r
        shape = [1, 1, 1]
        fk = np.fft.rfft(k, size + len(k))
        shape[ax] = -1
        fb = np.fft.rfft(b, size + len(k), axis=ax) * fk.reshape(shape)
        b = np.fft.irfft(fb, size + len(k), axis=ax).astype(np.float32)
        s = [slice(None)] * 3
        s[ax] = slice(2 * r, 2 * r + n)
        a = b[tuple(s)]
    return a


def sphere_directions(n, rng):
    i = np.arange(n) + .5
    z = 1 - 2 * i / n
    a = math.pi * (1 + 5 ** .5) * i + rng.uniform(0, math.tau)
    s = np.sqrt(1 - z * z)
    return np.stack([s * np.cos(a), s * np.sin(a), z], 1) + rng.normal(0, .10, (n, 3))


def kids(parents, everything, rng, ratio, n, push, keep, zmin, up=.35, sep=.8, rest=None, down=-.30):
    """Puffs on the open side of their parents. A puff keeps `sep` of the sum of radii away from its siblings."""
    A = np.asarray(everything)
    out = np.zeros((0, 4))
    for i in np.argsort(-parents[:, 3]):
        x, y, z, r = parents[i]
        dirs = sphere_directions(n, rng)
        rng.shuffle(dirs)
        for d in dirs:
            d = d + np.array([0, 0, up])
            d /= np.linalg.norm(d)
            if d[2] < down:
                continue
            q = r * rng.uniform(*ratio) * (1 + .22 * max(d[2], 0))
            c = np.array([x, y, z]) + d * r * rng.uniform(*push)
            if c[2] - q * .25 < zmin or rng.random() > keep:
                continue
            if rest is not None and rest(c) < rng.random() * .9:
                continue
            q *= rng.choice((.72, 1, 1.18), p=(.3, .45, .25))
            o = np.linalg.norm(A[:, :3] - c, axis=1) < A[:, 3] - q * .45
            o &= ~(np.abs(A[:, :3] - np.array([x, y, z])).sum(1) < 1e-6)
            if o.any():
                continue
            if len(out) and (np.linalg.norm(out[:, :3] - c, axis=1) < (out[:, 3] + q) * sep).any():
                continue
            out = np.vstack([out, [*c, q]])
    return out


def formation(seed, pads, zmin, heads=.88, down=-.30, big=1.0, push=(.80, 1.0)):
    rng = np.random.default_rng(seed)
    P0 = np.asarray(pads, float)
    phase = rng.uniform(0, math.tau, 3)

    def rest(c):
        v = math.sin(c[0] * .75 + phase[0]) + math.sin(c[1] * .8 + phase[1]) + math.sin(c[2] * .85 + phase[2] + c[0] * .3)
        return .5 + .42 * v

    P1 = kids(P0, P0, rng, (.34 * big, .56 * big), 46, push, .97, zmin, sep=.54, down=down)
    # The second size of puffs closes the round gaps between the first, so a gap reads as a crease and not as a hole.
    F1 = kids(P0, np.vstack([P0, P1]), rng, (.20 * big, .33 * big), 70, (.84, .98), .80, zmin, sep=.50, down=down)
    L1 = np.vstack([P1, F1]) if len(F1) else P1
    P2 = kids(P1, np.vstack([P0, L1]), rng, (.30, .50), 30, (.70, .93), heads, zmin + .10, up=.45, sep=.58, rest=rest, down=down)
    levels = [P0, L1, P2]
    if len(P2):
        levels.append(kids(P2, np.vstack(levels), rng, (.34, .55), 16, (.72, .94), .60, zmin + .2, up=.5, sep=.62, rest=rest, down=down))
    return np.vstack([p for p in levels if len(p)]), [len(p) for p in levels]


# ---- towers: (seed, spines). A spine is (x, y, height, half width) from the foot to the crown.
TOWERS = (
    # one dominant dome with a low lee shoulder
    (11, (((-.7, .1, .8, 2.3), (-.5, .1, 2.3, 2.3), (-.2, -.2, 4.1, 2.0), (.3, -.4, 5.7, 1.6)), ((1.9, .8, 1.1, 1.5), (1.8, .9, 2.7, 1.5), (1.5, .9, 3.6, 1.2)))),
    # wide, rising to the west, quiet low skirt in the east
    (23, (((.7, -.3, .9, 2.2), (.2, -.1, 2.5, 2.2), (-.7, .2, 4.2, 2.0), (-1.3, .4, 5.5, 1.5)), ((2.1, .6, .9, 1.3), (2.2, .7, 2.0, 1.3)))),
    # high slender turret, crown heavier than its neck
    (37, (((-.5, .2, .9, 2.4), (-.5, -.1, 2.5, 2.0), (.0, -.2, 4.3, 1.8), (.3, .1, 6.0, 1.9), (.2, .5, 7.1, 1.4)),)),
    # crooked turret leaning over
    (41, (((.5, .2, .9, 2.4), (.6, .5, 2.4, 2.1), (.4, .1, 4.3, 1.8), (-.4, -.5, 5.9, 2.0), (-.9, -.7, 6.8, 1.4)),)),
    # high left turret, clearly lower right one
    (53, (((-1.3, -.3, .9, 2.0), (-1.4, -.4, 2.7, 1.8), (-1.8, -.5, 4.4, 1.8), (-1.8, -.4, 6.2, 1.5)), ((1.0, .3, 1.1, 1.8), (1.2, .5, 2.6, 1.7), (1.4, .5, 4.1, 1.4)))),
    # diagonal twin
    (67, (((-1.5, -1.0, .9, 1.7), (-1.7, -1.1, 2.1, 1.5), (-1.7, -1.1, 3.0, 1.1)), ((.6, .6, .9, 2.1), (.6, .7, 2.9, 2.0), (.9, .8, 4.9, 1.9), (1.0, .8, 6.6, 1.5)))),
    # rises diagonally from a broad flank
    (71, (((-1.6, -.4, .8, 2.2), (-.9, -.4, 2.3, 2.1), (.2, -.5, 3.9, 2.0), (1.3, -.6, 5.6, 1.7), (1.9, -.4, 6.3, 1.2)), ((-2.0, 1.2, .9, 1.3), (-1.5, 1.3, 2.0, 1.3)))),
    # low broad anvil-less mass, two close crowns
    (83, (((1.1, .6, .9, 2.3), (.9, .4, 2.3, 2.2), (.7, -.2, 3.7, 1.8), (.5, -.6, 4.9, 1.5)), ((-1.5, -.3, .9, 1.9), (-1.6, -.2, 2.4, 1.7), (-1.5, .0, 3.6, 1.3)))),
)


def tower_pads(seed, spines):
    rng = np.random.default_rng(seed * 101)
    out = []
    for s, spine in enumerate(spines):
        k = np.asarray(spine)
        z, top = k[0, 2], k[-1, 2]
        turn = rng.uniform(0, math.tau)
        while z <= top + .01:
            at = [np.interp(z, k[:, 2], k[:, j]) for j in (0, 1, 3)]
            w = at[2]
            out.append((at[0], at[1], z, w * rng.uniform(.76, .86)))
            t = (z - k[0, 2]) / max(.1, top - k[0, 2])
            # two or three bushes lean out of this level, one side stays calm
            count = int(rng.integers(2, 4)) if t < .85 else int(rng.integers(1, 3))
            for j in range(count):
                a = turn + j * math.tau / (count + 1) + rng.uniform(-.4, .4)
                size = rng.choice((.40, .52, .66), p=(.35, .4, .25)) * w
                reach = w * rng.uniform(.62, .84) * (1 - .25 * t)
                out.append((at[0] + math.cos(a) * reach, at[1] + math.sin(a) * reach, z + rng.uniform(-.10, .35) * w, size))
            turn += math.tau * .382 + rng.uniform(-.3, .3)
            z += w * rng.uniform(.62, .78)
    return np.array(out)


# ---- isles. Rafts have a flat torn underside; ridges and the arch stand in the sea.
RAFTS = (
    (41, [(-2.6, .1, .60, 1.10), (-.9, -.3, .85, 1.45), (.9, .2, .80, 1.35), (2.6, -.1, .55, 1.0), (-3.9, .1, .38, .65), (3.8, .1, .32, .58),
          (-1.1, .5, 1.40, 1.0), (.5, 1.3, .55, 1.0), (-1.7, -1.4, .55, .9), (1.6, -1.2, .50, .9), (-2.2, 1.3, .45, .75), (2.6, 1.2, .4, .7)]),
    (53, [(-1.8, .0, .75, 1.35), (.2, .1, .85, 1.45), (2.1, -.1, .60, 1.10), (-3.4, .1, .50, .9), (3.6, .1, .36, .65), (-.3, 1.2, .65, 1.15),
          (.5, -1.2, .65, 1.05), (-1.3, .1, 1.40, 1.15), (.9, .2, 1.15, .95), (-1.7, -1.3, .50, .8), (2.0, 1.1, .45, .8), (-2.6, 1.2, .40, .7)]),
    (67, [(-3.1, .0, .50, .95), (-1.6, .3, .62, 1.2), (.0, -.2, .65, 1.25), (1.6, .2, .70, 1.25), (3.0, .0, .48, .9), (4.1, .0, .28, .5),
          (-4.2, .0, .30, .52), (.4, 1.1, .50, .95), (-.6, -1.2, .50, .9), (-2.4, -1.0, .42, .7), (2.4, 1.0, .45, .8), (1.9, .2, 1.15, .95)]),
)


def ridge_pads(seed, length, crest, bend):
    rng = np.random.default_rng(seed)
    out = []
    n = 7
    peak = rng.uniform(.35, .65)
    for i in range(n):
        t = i / (n - 1)
        x = (t - .5) * length
        y = bend * (4 * t * (1 - t) - .5) + rng.uniform(-.15, .15)
        hump = math.exp(-((t - peak) / .30) ** 2)
        r = 1.05 + .62 * hump + rng.uniform(-.1, .1)
        out.append((x, y, .4, r * 1.05))
        if hump > .3:
            out.append((x, y, .5 + crest * hump * .55, r))
        if hump > .6:
            out.append((x + rng.uniform(-.2, .2), y, .6 + crest * hump, r * .85))
        side = 1 if i % 2 else -1
        out.append((x + rng.uniform(-.4, .4), y + side * r * .95, .45 + .35 * crest * hump, r * rng.uniform(.55, .75)))
        if rng.random() < .6:
            out.append((x + rng.uniform(-.4, .4), y - side * r * .95, .35 + .2 * crest * hump, r * rng.uniform(.42, .6)))
    return np.array(out)


def arch_pads(seed, span, rise):
    rng = np.random.default_rng(seed)
    out = []
    n = 11
    for i in range(n):
        a = math.pi * (1 - i / (n - 1))
        r = 1.28 - .42 * math.sin(a) + rng.uniform(-.12, .12)
        out.append((span * .5 * math.cos(a), .25 * math.sin(a) ** 2 + rng.uniform(-.12, .12), .35 + rise * math.sin(a), r))
    for side in (-1, 1):
        for _ in range(3):
            a = rng.uniform(0, math.tau)
            out.append((side * span * .5 + math.cos(a) * 1.1, math.sin(a) * 1.1, .25, rng.uniform(.8, 1.1)))
    out.append((-.5, .1, .35 + rise + .45, .75))
    return np.array(out)


# ---- sea: two calm sheets of cushions and four pads that stand on the sheets in families.
def sheet_pads(seed, rx, ry, count):
    """Wide, low caps of three sizes that lean on each other. The rim tucks under the next sheet."""
    rng = np.random.default_rng(seed)
    swell = rng.uniform(0, math.tau, 4)
    out, caps = [], []
    for i in range(count):
        ring = math.sqrt((i + .5) / count)
        a = i * 2.39996 + rng.uniform(-.35, .35)
        x, y = math.cos(a) * rx * ring, math.sin(a) * ry * ring
        wide = rng.choice((1.35, 1.85, 2.45), p=(.40, .38, .22))
        if any(math.hypot(x - u, y - v) < (wide + w) * .42 for u, v, w in caps):
            continue
        caps.append((x, y, wide))
        roll = .5 + .28 * math.sin(x * .62 + swell[0]) + .24 * math.sin(y * .70 + swell[1] + x * .25)
        top = (.42 + .88 * roll + .14 * (wide - 1.35)) * (1 - .62 * ring ** 2.4) + rng.uniform(-.06, .10)
        depth = wide * rng.uniform(.38, .50)
        r = (wide * wide + depth * depth) / (2 * depth)
        out.append((x, y, top - r, r))
    # the body under the caps closes every gap
    body = np.array([(0, 0, .28, 5.2), (rx * .42, 0, .16, 4.2), (-rx * .42, .3, .16, 4.2), (0, ry * .40, .14, 4.0), (0, -ry * .40, .14, 4.0)])
    for x, y, top, r in body:
        out.append((x, y, top - r * 1.6, r * 1.6))
    return np.array(out)


# A broad foot, a second course over the larger pads and a crown pushed to one side, so a pad stands about
# .45 of its width above the sheet. Flat pads were lit all over under a 45 degree sun: only a slope steeper
# than the sun leaves the light, and the sea from above showed no lee side (Docs/CloudArtStyle, 10).
SEA_PADS = (
    (101, [(-1.4, .2, .25, 1.55), (.6, -.1, .30, 1.75), (2.3, .3, .10, 1.2), (-3.0, -.2, .0, 1.05), (.2, 1.4, .05, 1.2), (-.6, -1.5, .05, 1.1), (3.5, -.4, -.1, .8), (1.7, -1.4, -.05, .9),
           (-.7, .1, 1.45, 1.35), (1.0, .2, 1.30, 1.15), (-1.9, .0, .95, .95), (-.3, .2, 2.45, 1.05)]),
    (113, [(-.9, .0, .30, 1.8), (1.1, .3, .15, 1.45), (.0, -1.3, .05, 1.2), (-2.5, .7, .0, 1.1), (2.6, -.5, -.05, .95), (.2, 1.6, .0, 1.05),
           (.1, .2, 1.40, 1.40), (-1.6, .3, 1.05, 1.0), (1.5, .1, 1.05, .95), (-.4, .0, 2.40, 1.1)]),
    (127, [(-2.3, .2, .10, 1.2), (-.7, -.2, .20, 1.35), (1.0, .2, .15, 1.3), (2.6, -.1, .0, 1.05), (3.8, .2, -.1, .7), (-3.6, .1, -.1, .75), (.2, 1.1, -.05, .8),
           (-1.5, .1, 1.15, 1.05), (.2, .0, 1.35, 1.2), (1.8, .1, 1.0, .9), (-.5, .1, 2.25, .95)]),
    (139, [(0, 0, .25, 1.6), (1.4, .6, .05, 1.1), (-1.3, -.6, .05, 1.15), (.4, -1.4, -.05, .9), (-.5, 1.4, -.05, .95), (2.4, -.5, -.15, .6), (-2.5, .4, -.15, .65),
           (.2, .1, 1.45, 1.3), (1.3, .5, 1.0, .9), (-1.2, -.3, 1.0, .9), (.5, .3, 2.5, 1.05)]),
)


def fit(points, width, height):
    lo = (points[:, :3] - points[:, 3:]).min(0)
    hi = (points[:, :3] + points[:, 3:]).max(0)
    points[:, :2] -= (lo[:2] + hi[:2]) * .5
    points *= min(1, width / max((hi - lo)[:2]), height / hi[2])
    return points


def library(name):
    """list of (points, base height, base rounding, crease width, noise)"""
    out = []
    if name == 'Tower':
        for seed, spines in TOWERS:
            p, n = formation(seed, tower_pads(seed, spines), .10)
            print(name, seed, n, flush=True)
            out.append((fit(p, 8.42, 8.6), .04, .30, .035, 1.0))
    elif name == 'Sea':
        for seed, rx, ry, count in ((211, 4.9, 4.5, 34), (223, 5.2, 4.1, 32)):
            p = sheet_pads(seed, rx, ry, count)
            print(name, seed, len(p), flush=True)
            out.append((p, -.45, .22, .085, .80))
        for seed, pads in SEA_PADS:
            p, n = formation(seed, pads, -.10, heads=.92, push=(.70, .88))
            print(name, seed, n, flush=True)
            out.append((fit(p, 9.6, 5.0), -.23, .18, .050, 1.0))
    else:
        for seed, pads in RAFTS:
            p, n = formation(seed, pads, .06, down=-.18, push=(.74, .92))
            print(name, seed, n, flush=True)
            out.append((fit(p, 9.2, 5.6), .04, .24, .035, 1.0))
        for seed, length, crest, bend in ((9419, 6.8, 2.3, .9), (9521, 6.6, 3.0, -1.3)):
            p, n = formation(seed, ridge_pads(seed, length, crest, bend), .0)
            print(name, seed, n, flush=True)
            out.append((fit(p, 9.2, 5.6), -.23, .20, .035, 1.0))
        p, n = formation(9631, arch_pads(9631, 5.8, 4.1), .0, down=-.95, heads=.80)
        print(name, 'arch', n, flush=True)
        out.append((fit(p, 9.2, 5.6), -.23, .20, .035, 1.0))
    return out


def bake(points, low, dims, voxel, base, round_base, crease, noise, seed):
    """signed distance, puff blur, mass blur, random per puff"""
    d = np.full(tuple(dims[::-1]), MASS_BAND + .3, np.float32)
    puff_id = np.full(d.shape, .5, np.float32)
    rng = np.random.default_rng(seed)
    reach = MASS_BAND + .05
    for x, y, z, r in points[np.argsort(-points[:, 3])]:
        c = np.array([x, y, z])
        # small puffs only need a narrow shell, the large ones carry the wide band
        R = r + (reach if r > .5 else .65)
        a = np.maximum(np.floor((c - R - low) / voxel).astype(int), 0)
        b = np.minimum(np.ceil((c + R - low) / voxel).astype(int) + 1, dims)
        if (b <= a).any():
            continue
        X, Y, Z = (low[k] + np.arange(a[k], b[k], dtype=np.float32) * voxel - c[k] for k in range(3))
        q = np.sqrt(Z[:, None, None] ** 2 + Y[None, :, None] ** 2 + X[None, None, :] ** 2) - r
        s = (slice(a[2], b[2]), slice(a[1], b[1]), slice(a[0], b[0]))
        k = crease * min(1, r / .5) * 2.2
        h = np.maximum(k - np.abs(d[s] - q), 0) / k
        m = q < d[s]
        w = rng.random()
        puff_id[s] = np.where(m, w, puff_id[s])
        d[s] = np.minimum(d[s], q) - h * h * k * .25
    z = (low[2] + np.arange(dims[2], dtype=np.float32) * voxel)[:, None, None]
    q = base - z
    h = np.maximum(round_base - np.abs(d - q), 0) / round_base
    d = np.maximum(d, q) + h * h * round_base * .25
    nz = np.random.default_rng(seed + 1)
    for sigma, amp in ((.30, .035), (.13, .030), (.065, .016)):
        n = blur(nz.standard_normal(d.shape).astype(np.float32), sigma / voxel)
        # only around the surface: the far field stays clean and the faces of the slice stay empty
        d = d + n * (amp * noise / n.std()) * np.clip((.55 - d) / .2, 0, 1)
    return d, blur(np.clip(d, -PUFF_BAND, PUFF_BAND), PUFF_SIGMA / voxel), blur(np.clip(d, -MASS_BAND, MASS_BAND), MASS_SIGMA / voxel), puff_id


def to_byte(a, band):
    return np.rint(np.clip(a / (2 * band) + .5, 0, 1) * 255).astype(np.uint8)


def check_faces(volume, name):
    for axis in range(3):
        for side in (0, -1):
            if np.take(volume, side, axis=axis).min() < 250:
                raise ValueError(f'{name}: the narrow band reaches the atlas face, axis {axis} side {side}')


def bake_atlas(name, voxel, preview):
    shapes = library(name)
    points = np.concatenate([s[0] for s in shapes])
    pad = BAND + voxel * 2 + .20
    # a sphere that is sunk under the flat base only counts with the part above it
    wide = np.concatenate([np.sqrt(np.maximum(s[0][:, 3] ** 2 - np.maximum(s[1] - s[0][:, 2], 0) ** 2, .01)) for s in shapes])[:, None]
    low = (points[:, :3] - np.hstack([wide, wide, points[:, 3:]])).min(0) - pad
    high = (points[:, :3] + np.hstack([wide, wide, points[:, 3:]])).max(0) + pad
    low[2] = min(s[1] for s in shapes) - pad
    dims = 2 * np.ceil((high - low) / (2 * voxel)).astype(int) + 1
    high = low + (dims - 1) * voxel
    far = (dims + 1) // 2
    if max(dims[0], dims[1], dims[2] * len(shapes)) > 2048:
        raise ValueError(f'{name} atlas is too large: {dims}')
    near_path, far_path = BUILD / (name + 'Near.cloudsdf'), BUILD / (name + 'Far.cloudsdf')
    BUILD.mkdir(parents=True, exist_ok=True)
    bounds, views = [], []
    with near_path.open('wb') as ns, far_path.open('wb') as fs:
        ns.write(struct.pack('<4i7f', *dims, len(shapes), *low, *high, BAND))
        fs.write(struct.pack('<4i7f', *far, len(shapes), *low, *high, BAND))
        for i, (p, base, rb, crease, noise) in enumerate(shapes):
            d, puff, mass, rid = bake(p, low, dims, voxel, base, rb, crease, noise, 5 + i)
            # keep the outer shell empty even where the noise lifts a distant field
            near = to_byte(d, BAND)
            check_faces(near, name)
            near.tofile(ns)
            e = (slice(None, None, 2),) * 3
            dd = blur(np.clip(d, -BAND * 1.6, BAND * 1.6), .55)[e]
            texel = np.stack([to_byte(dd, BAND), to_byte(puff[e], PUFF_BAND), to_byte(mass[e], MASS_BAND), np.rint(rid[e] * 255).astype(np.uint8)], -1)
            check_faces(texel[..., 0], name)
            texel.tofile(fs)
            used = near < 252
            lo = np.array([low[k] + np.where(used.any(axis=tuple(j for j in range(3) if j != 2 - k)))[0][0] * voxel for k in range(3)])
            hi = np.array([low[k] + np.where(used.any(axis=tuple(j for j in range(3) if j != 2 - k)))[0][-1] * voxel for k in range(3)])
            bounds.append((*lo, *hi))
            if preview:
                views.append(np.stack([np.clip(d, -MASS_BAND, MASS_BAND) / (2 * MASS_BAND) + .5, np.clip(puff, -MASS_BAND, MASS_BAND) / (2 * MASS_BAND) + .5,
                                       mass / (2 * MASS_BAND) + .5, rid], -1).astype(np.float16))
            print(name, i, dims, 'solid', round(float((d < 0).mean()), 3), 'bounds', np.round(bounds[-1], 2), flush=True)
        for stream in (ns, fs):
            np.asarray(bounds, '<f4').tofile(stream)
    if preview:
        np.savez(BUILD / f'u_{name.lower()}.npz', v=np.stack(views), lo=low, hi=high)
    print(name, 'near', near_path.stat().st_size, 'far', far_path.stat().st_size, flush=True)


if __name__ == '__main__':
    args = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
    names = [a for a in args if not a.startswith('-')] or ['tower', 'sea', 'isle']
    voxels = dict(tower=.048, sea=.050, isle=.060)
    for n in names:
        bake_atlas(n.capitalize(), float(os.environ.get('VOXEL', voxels[n])), '--preview' in args)
    if '--install' in args:
        OUTPUT.mkdir(parents=True, exist_ok=True)
        for n in names:
            for suffix in ('Near', 'Far'):
                path = OUTPUT / (n.capitalize() + suffix + '.cloudsdf')
                path.write_bytes((BUILD / path.name).read_bytes())
                if os.name == 'nt':
                    subprocess.run(['icacls', str(path), '/reset'], check=True, stdout=subprocess.DEVNULL)
