"""Bake ClouDream's Blender Z-up, narrow-band, hierarchical puff library."""
import math
import os
from pathlib import Path
import shutil
import struct
import subprocess
import sys
from tempfile import TemporaryDirectory

from mathutils import Vector, kdtree
import numpy as np


# Control points are (x, y, height, radius). Each spine has its own
# width curve and drift; secondary spines lean into the same cloud body.
TOWERS = (
    # Low, broad mass with a dominant dome and a buried shoulder.
    (((-.70, .10, .76, 2.37), (-.47, .08, 2.21, 2.52), (-.16, -.28, 3.93, 2.12), (.34, -.51, 5.35, 1.61)),
     ((1.74, .90, 1.17, 1.58), (1.64, 1.04, 2.84, 1.72), (1.28, .97, 4.07, 1.33))),
    # Wide rising shoulder to the west, with a quieter lower eastern skirt.
    (((.70, -.38, .91, 2.38), (.18, -.15, 2.44, 2.47), (-.71, .18, 4.08, 2.26), (-1.31, .37, 5.20, 1.57)),
     ((1.91, .60, .91, 1.36), (2.05, .74, 2.16, 1.57), (1.88, .54, 3.27, 1.31))),
    # High, slender single turret with a broad concave-to-convex shoulder.
    (((-.71, .21, .89, 2.66), (-.64, -.15, 2.40, 2.29), (-.08, -.25, 4.27, 2.12), (.21, .15, 5.91, 1.83), (.05, .65, 7.00, 1.41)),),
    # Tall crooked turret that swells to one side before rounding over.
    (((.42, .24, .88, 2.68), (.57, .60, 2.27, 2.37), (.35, .08, 4.40, 2.00), (-.44, -.67, 5.92, 2.13), (-.94, -.79, 6.62, 1.49)),),
    # A high left turret joined to a clearly lower rounded right turret.
    (((-1.15, -.32, .93, 2.22), (-1.29, -.40, 2.69, 2.01), (-1.75, -.51, 4.36, 1.97), (-1.76, -.35, 6.14, 1.49)),
     ((1.19, .31, 1.21, 1.78), (1.47, .36, 2.83, 1.76), (1.65, .41, 4.31, 1.47))),
    # Diagonal twin turrets, with the tall head over the back of the base.
    (((-.50, -1.19, 1.07, 2.01), (-.78, -1.53, 2.64, 1.86), (-1.18, -1.47, 4.45, 1.54)),
     ((.81, 1.01, .83, 2.00), (.83, 1.11, 2.94, 2.03), (1.16, 1.34, 4.75, 1.72), (1.33, 1.48, 5.78, 1.51))),
    # Leeward side rises diagonally from a low broad, uneven flank.
    (((-1.52, -.39, .71, 2.45), (-.90, -.44, 2.21, 2.23), (.13, -.53, 3.88, 2.16), (1.24, -.61, 5.57, 1.79), (1.97, -.37, 6.08, 1.29)),
     ((-1.91, 1.27, .89, 1.25), (-1.35, 1.36, 2.04, 1.47))),
    # Low upwind skirt into a taller oblique dome on the far side.
    (((1.10, .93, .94, 2.46), (.73, .46, 2.31, 2.56), (.11, -.48, 3.73, 2.04), (-.27, -1.50, 5.34, 1.99), (-.33, -1.94, 6.07, 1.52)),
     ((1.49, 1.60, .74, 1.33), (1.39, 1.99, 2.25, 1.40))),
)
SHOALS = (
    ((-3, -.35, 1.32, 1.4), (-1.52, .25, 1.65, 1.62), (.25, -.3, 1.78, 1.8), (2.0, .1, 1.55, 1.61), (3.35, .5, 1.3, 1.22), (.6, 1.6, 1.46, 1.37), (-.8, -1.5, 1.35, 1.34)),
    ((-2.6, -.9, 1.33, 1.30), (-1.75, .6, 1.82, 1.65), (-.4, 1.1, 1.67, 1.67), (1.2, .92, 1.62, 1.55), (2.55, -.25, 1.36, 1.46), (2.92, -1.6, 1.16, 1.07), (-.25, -.63, 1.31, 1.17)),
    ((-2.8, .15, 1.36, 1.42), (-1.45, -.3, 1.5, 1.6), (.32, .12, 2.0, 1.94), (2.18, -.3, 1.64, 1.50), (2.35, 1.45, 1.4, 1.28), (-.1, -1.8, 1.45, 1.34), (-.5, 1.9, 1.51, 1.26)),
    ((-2.95, .85, 1.51, 1.47), (-1.4, .46, 1.81, 1.76), (.25, -.56, 1.72, 1.65), (1.9, -1, 1.76, 1.63), (3.2, -.5, 1.27, 1.22), (.95, 1.2, 1.3, 1.24), (-1.25, -1.43, 1.3, 1.25)),
)
BAND = .4
VOXEL = .045

# Isle library: set pieces for the multi-level layout. Each entry is
# (kind, roots). 'raft' pieces float: their base is the tower bevel at z=.04,
# so a player below sees a flat, rim-rounded underside. 'ground' pieces sit in
# the sea like shoals (flat cut at z=-.23) and rise well above it.
ISLE_VOXEL = .064


def raft_roots(seed, length, width, crest):
    rng = np.random.default_rng(seed)
    result = []
    # Two staggered rows of body puffs, tallest a little off-centre.
    for row, y in enumerate((-width * .22, width * .24)):
        count = 5 + row
        for i in range(count):
            t = (i + .5) / count
            x = (t - .5) * length + rng.uniform(-.25, .25)
            hump = math.exp(-((t - .42 - .14 * row) / .34) ** 2)
            radius = .92 + .42 * hump + rng.uniform(-.08, .1)
            z = .82 + crest * hump + rng.uniform(-.1, .1)
            result.append((x, y + rng.uniform(-.25, .25), z, radius))
    # Rim puffs keep the outline lobed when seen from below.
    for i in range(11):
        angle = (i + rng.uniform(-.2, .2)) * math.tau / 11
        result.append((math.cos(angle) * length * .47, math.sin(angle) * width * .43,
                       .78 + rng.uniform(-.08, .12), rng.uniform(.72, .95)))
    return np.array(result)


def ridge_roots(seed, length, crest, bend):
    rng = np.random.default_rng(seed)
    result = []
    count = 8
    for i in range(count):
        t = i / (count - 1)
        x = (t - .5) * length
        y = bend * (4 * t * (1 - t) - .5) + rng.uniform(-.15, .15)
        hump = math.sin(math.pi * t) ** .7
        radius = 1.18 + .55 * hump + rng.uniform(-.1, .1)
        result.append((x, y, .45 + crest * hump + rng.uniform(-.15, .15), radius))
        # Shoulders on both sides make the walls step down into the sea.
        for side in (-1, 1):
            result.append((x + rng.uniform(-.4, .4), y + side * radius * .95,
                           .55 + .45 * crest * hump, radius * rng.uniform(.62, .78)))
    return np.array(result)


def arch_roots(seed, span, rise):
    rng = np.random.default_rng(seed)
    result = []
    count = 13
    for i in range(count):
        theta = math.pi * (1 - i / (count - 1))
        x = span * .5 * math.cos(theta)
        z = .35 + rise * math.sin(theta)
        # Legs are thicker than the crown; the crown sags a little sideways.
        radius = 1.3 - .5 * math.sin(theta) + rng.uniform(-.05, .05)
        y = .25 * math.sin(theta) ** 2 + rng.uniform(-.1, .1)
        result.append((x, y, z, radius))
    # Feet spread into the sea.
    for side in (-1, 1):
        for k in range(3):
            angle = rng.uniform(0, math.tau)
            result.append((side * span * .5 + math.cos(angle) * 1.1, math.sin(angle) * 1.1,
                           .25, rng.uniform(.9, 1.15)))
    return np.array(result)


ISLES = (
    ('raft', lambda: raft_roots(9101, 7.6, 4.6, .55)),
    ('raft', lambda: raft_roots(9203, 6.8, 3.8, .85)),
    ('raft', lambda: raft_roots(9307, 8.0, 3.4, .35)),
    ('ground', lambda: ridge_roots(9419, 7.6, 2.6, .9)),
    ('ground', lambda: ridge_roots(9521, 7.2, 3.3, -1.4)),
    ('ground', lambda: arch_roots(9631, 6.0, 4.3)),
)


def shoal_roots(layout, index, rng):
    result = list(layout)
    for ring, count in enumerate((9, 6)):
        for i in range(count):
            angle = (i + index * .317 + ring * .49) * math.tau / count
            radius = (2.42, 1.76)[ring]
            x = math.cos(angle) * radius * 1.24
            y = math.sin(angle) * radius * .70
            z = (1.01, 1.28)[ring]
            result.append((x + rng.uniform(-.26, .26), y + rng.uniform(-.22, .22),
                           z + rng.uniform(-.16, .16), rng.uniform(.79, 1.24)))
    return np.array(result)


def tower_roots(spines, rng):
    result = []
    for spine in spines:
        knots = np.asarray(spine)
        for x, y, z, radius in knots:
            dx, dy, dz = rng.uniform(-.13, .13, 3)
            result.append((x + dx, y + dy, z + dz, radius))

        def puff(z, offset, size):
            x = np.interp(z, knots[:, 2], knots[:, 0])
            y = np.interp(z, knots[:, 2], knots[:, 1])
            width = np.interp(z, knots[:, 2], knots[:, 3])
            azimuth = rng.uniform(0, math.tau)
            return (x + width * offset * math.cos(azimuth), y + width * offset * math.sin(azimuth),
                    z, width * size)

        # Stratified heights break up the body while keeping the lobes
        # connected to its width profile. Their azimuths are independent.
        start, top = knots[0, 2], knots[-1, 2]
        body_count = max(2, int((top - start) * 1.35))
        for i in range(body_count):
            t = (i + rng.uniform(.10, .91)) / body_count
            z = start + (top - start) * t
            result.append(puff(z, rng.uniform(.58, .82), rng.uniform(.55, .70)))

        # Upper root heights span the crown shoulder and the dome. High
        # puffs hug the axis, with the widest bulges set lower.
        crown_count = 3 if top < 4.5 else rng.integers(4, 7)
        for i in range(crown_count):
            t = (i + rng.uniform(.06, .88)) / crown_count
            z = top - (1 - t) * rng.uniform(1.16, 2.05)
            result.append(puff(z, rng.uniform(.61, .92) * (1 - .40 * t), rng.uniform(.55, .81)))
    return np.array(result)


def children(parents, ratio, density, rng):
    """Port the probe's exposed-parent rule, including its upward bias."""
    tree = kdtree.KDTree(len(parents))
    for i, p in enumerate(parents):
        tree.insert(Vector(p[:3]), i)
    tree.balance()
    rmax = parents[:, 3].max()
    result = []
    for index, (x, y, z, radius) in enumerate(parents):
        count = int(density * 14 * (1 + rng.random()))
        directions = rng.normal(size=(count, 3))
        directions /= np.linalg.norm(directions, axis=1, keepdims=True)
        directions[:, 2] = abs(directions[:, 2]) * .6 + directions[:, 2] * .4
        directions /= np.linalg.norm(directions, axis=1, keepdims=True)
        for d in directions:
            r = radius * rng.uniform(*ratio)
            center = (x, y, z) + d * radius * rng.uniform(.80, 1)
            if center[2] - r * .30 < .24:
                continue
            if any(j != index and distance < parents[j, 3] - r * .55
                   for _, j, distance in tree.find_range(Vector(center), rmax)):
                continue
            result.append((*center, r))
    return np.asarray(result)


def hierarchy(layout, index, sea):
    rng = np.random.default_rng(7409 + index * 104729 + int(sea) * 7547)
    levels = [shoal_roots(layout, index, rng) if sea else tower_roots(layout, rng)]
    for ratio, density in (((.32, .50), 1.4), ((.30, .48), 1), ((.30, .46), .8)):
        levels.append(children(levels[-1], ratio, density, rng))
    print(('sea' if sea else 'tower'), index, [len(p) for p in levels], flush=True)
    points = np.concatenate(levels)
    if not sea:
        # Keep the broad shoulders inside the atlas budget while preserving
        # round lobes and each formation's aspect ratio.
        lo = (points[:, :3] - points[:, 3:]).min(0)
        hi = (points[:, :3] + points[:, 3:]).max(0)
        points[:, :2] -= (lo[:2] + hi[:2]) * .5
        points *= min(1, 8.42 / max((hi - lo)[:2]), 8.6 / hi[2])
    return points


def isle_hierarchy(index):
    kind, roots = ISLES[index]
    rng = np.random.default_rng(8803 + index * 104729)
    levels = [roots()]
    for ratio, density in (((.32, .50), 1.3), ((.30, .48), .95), ((.30, .46), .75)):
        levels.append(children(levels[-1], ratio, density, rng))
    print('isle', index, kind, [len(p) for p in levels], flush=True)
    points = np.concatenate(levels)
    # Centre the footprint; keep every piece inside the shared atlas box.
    lo = (points[:, :3] - points[:, 3:]).min(0)
    hi = (points[:, :3] + points[:, 3:]).max(0)
    points[:, :2] -= (lo[:2] + hi[:2]) * .5
    points *= min(1, 9.2 / max((hi - lo)[:2]), 5.6 / hi[2])
    return points


def bake_shape(points, low, dims, voxel, flatten_base):
    sdf = np.full(tuple(dims[::-1]), BAND, np.float32)
    for i in np.argsort(-points[:, 3]):
        c = points[i, :3]
        r = points[i, 3]
        radius = r + BAND
        a = np.maximum(np.floor((c - radius - low) / voxel).astype(int), 0)
        b = np.minimum(np.ceil((c + radius - low) / voxel).astype(int) + 1, dims)
        x, y, z = (low[k] + np.arange(a[k], b[k], dtype=np.float32) * voxel - c[k] for k in range(3))
        if min(len(x), len(y), len(z)) == 0:
            continue
        part = sdf[a[2]:b[2], a[1]:b[1], a[0]:b[0]]
        np.minimum(part, np.sqrt(z[:, None, None]**2 + y[None, :, None]**2 + x[None, None, :]**2) - r, out=part)

    z = low[2] + np.arange(dims[2], dtype=np.float32) * voxel
    base = ((-.23 if flatten_base else .04) - z)[:, None, None]
    if not flatten_base:
        # Keep a level condensation base with a rounded perimeter.
        bevel = np.maximum(.24 - np.abs(sdf - base), 0)
        np.maximum(sdf, base, out=sdf)
        sdf += bevel * bevel / (.24 * 4)
    else:
        np.maximum(sdf, base, out=sdf)
    return np.rint(np.clip(sdf / (2 * BAND) + .5, 0, 1) * 255).astype(np.uint8)


def bake_atlas(output, name, shapes, voxel=VOXEL, flatten=None):
    """flatten: per-shape base mode (True = sea cut at -.23, False = bevel at .04)."""
    VOXEL = voxel
    flatten_base = name == 'Sea'
    if flatten is None:
        flatten = [flatten_base] * len(shapes)
    points = np.concatenate(shapes)
    low = (points[:, :3] - points[:, 3:]).min(0) - BAND
    high = (points[:, :3] + points[:, 3:]).max(0) + BAND
    if flatten_base:
        low[2] = -.23 - BAND
    elif any(flatten):
        # Mixed library: the sea cut is the lowest base, plus a guard texel.
        low -= VOXEL * 2
        low[2] = -.23 - BAND - VOXEL * 2
        high += VOXEL * 2
    else:
        # Include a full positive guard texel at each tower face, even in the far LOD.
        low -= VOXEL * 2
        low[2] = .04 - BAND - VOXEL * 2
        high += VOXEL * 2
    dims = 2 * np.ceil((high - low) / (2 * VOXEL)).astype(int) + 1
    high = low + (dims - 1) * VOXEL
    far_dims = (dims + 1) // 2
    paths = [output / (name + suffix + '.cloudsdf') for suffix in ('Near', 'Far')]
    with paths[0].open('wb') as near, paths[1].open('wb') as far:
        for stream, size in ((near, dims), (far, far_dims)):
            if max(size[0], size[1], size[2] * len(shapes)) > 2048:
                raise ValueError(f'{name} atlas exceeds hardware dimensions: {size}')
            stream.write(struct.pack('<4i7f', *size, len(shapes), *low, *high, BAND))
        bounds = []
        for shape, cut in zip(shapes, flatten):
            near_volume = bake_shape(shape, low, dims, VOXEL, cut)
            far_volume = bake_shape(shape, low, far_dims, 2 * VOXEL, cut)
            for volume, stream in ((near_volume, near), (far_volume, far)):
                check_faces(volume)
                volume.tofile(stream)
            shape_low = np.maximum(low, (shape[:, :3] - shape[:, 3:]).min(0) - BAND)
            shape_high = np.minimum(high, (shape[:, :3] + shape[:, 3:]).max(0) + BAND)
            bounds.append((*shape_low, *shape_high))
        # Per-shape bounds sit after the texels, preserving the original header.
        for stream in (near, far):
            np.asarray(bounds, dtype='<f4').tofile(stream)
    size = sum(path.stat().st_size - 44 - 24 * len(shapes) for path in paths)
    print(name, dims, far_dims, size, 'GPU bytes', flush=True)
    return size


def check_faces(volume):
    for axis in range(3):
        for side in (0, -1):
            if np.take(volume, side, axis=axis).min() < 250:
                raise ValueError(f'SDF narrow band reaches the atlas face at axis {axis}, side {side}')


def tower_sheet(atlas, output):
    """Ray cast each baked tower along ±X and ±Y in Blender's Python."""
    import bpy

    with atlas.open('rb') as stream:
        nx, ny, nz, count, *header = struct.unpack('<4i7f', stream.read(44))
    band = header[-1]
    volumes = np.memmap(atlas, np.uint8, mode='r', offset=44, shape=(count, nz, ny, nx))
    tile = 240
    sheet = np.empty((tile * count, tile * 4, 4), dtype=np.float32)
    sheet[:] = (.074, .105, .159, 1)
    light = np.array([.40, -.51, .755], dtype=np.float32)

    for row, volume in enumerate(volumes):
        sdf = volume.astype(np.float32) * (2 * band / 255) - band
        widths = []
        for col, (axis, flip) in enumerate(((2, False), (1, False), (2, True), (1, True))):
            rays = np.moveaxis(sdf, axis, 2)
            if flip:
                rays = rays[:, ::-1, ::-1]
            hit = (rays < 0).any(axis=2)
            if not hit.any() or hit[0].any() or hit[-1].any() or hit[:, 0].any() or hit[:, -1].any():
                raise ValueError(f'Tower {row} touches the edge in view {col}')
            rows, columns = np.where(hit)
            widths.append((columns.max() - columns.min() + 1) / (rows.max() - rows.min() + 1))

            front = np.maximum((rays < 0).argmax(axis=2), 1)
            inside = np.take_along_axis(rays, front[..., None], axis=2)[..., 0]
            outside = np.take_along_axis(rays, (front - 1)[..., None], axis=2)[..., 0]
            frac = np.clip(outside / np.maximum(outside - inside, 1e-5), 0, 1)
            depth = front - 1 + frac
            dz, dx = np.gradient(depth)
            normal = np.stack((dx, dz, np.ones_like(dx)), axis=-1)
            normal /= np.linalg.norm(normal, axis=-1, keepdims=True)
            shade = .37 + .59 * np.clip(normal @ light, 0, 1)
            height, width = hit.shape
            y = (count - 1 - row) * tile + (tile - height) // 2
            x = col * tile + (tile - width) // 2
            panel = sheet[y:y+height, x:x+width, :3]
            panel[hit] = shade[hit, None] * np.array([1, .95, .87])
        print(f'Tower {row + 1} projected width:height {min(widths):.2f}–{max(widths):.2f}', flush=True)

    image = bpy.data.images.new('Baked tower silhouettes', width=tile * 4, height=tile * count, alpha=True)
    image.pixels.foreach_set(sheet.ravel())
    image.filepath_raw = str(output)
    image.file_format = 'PNG'
    image.save()
    bpy.data.images.remove(image)


def inherit_output_permissions(path):
    if os.name == 'nt':
        subprocess.run(['icacls', str(path), '/reset', '/T'], check=True)
    with path.open('rb') as stream:
        if not stream.read(16):
            raise IOError(f'Empty bake output: {path}')


def main():
    project = Path(__file__).resolve().parents[2]
    args = [a for a in (sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []) if a != '--isle']
    output = Path(args[0]).resolve() if args else project / 'Assets/ClouDream/LayeredClouds/Textures/Resources/ClouDreamSdf'
    sheet = Path(args[1]).resolve() if len(args) > 1 else (
        None if args else project / 'Screenshots/LayeredClouds/tower_shapes.png')
    output.mkdir(parents=True, exist_ok=True)
    if '--isle' in sys.argv:
        # Bake only the Isle library; the tower and sea atlases stay untouched.
        isle_sheet = (output / 'isle_shapes.png') if args else project / 'Screenshots/LayeredClouds/isle_shapes.png'
        with TemporaryDirectory(prefix='.layered-bake-', dir=output) as folder:
            staged = Path(folder)
            shapes = [isle_hierarchy(i) for i in range(len(ISLES))]
            bake_atlas(staged, 'Isle', shapes, ISLE_VOXEL, [kind == 'ground' for kind, _ in ISLES])
            staged_sheet = staged / isle_sheet.name
            tower_sheet(staged / 'IsleNear.cloudsdf', staged_sheet)
            shutil.move(str(staged_sheet), str(isle_sheet))
            inherit_output_permissions(isle_sheet)
            for path in staged.glob('*.cloudsdf'):
                destination = output / path.name
                path.replace(destination)
                inherit_output_permissions(destination)
        return
    with TemporaryDirectory(prefix='.layered-bake-', dir=output) as folder:
        staged = Path(folder)
        size = bake_atlas(staged, 'Tower', [hierarchy(shape, i, False) for i, shape in enumerate(TOWERS)])
        size += bake_atlas(staged, 'Sea', [hierarchy(shape, i, True) for i, shape in enumerate(SHOALS)])
        files = list(staged.glob('*.cloudsdf'))
        if size > 128_000_000:
            raise ValueError(f'SDF library exceeds 128 MB: {size:,} bytes')
        if sheet is not None:
            sheet.parent.mkdir(parents=True, exist_ok=True)
            staged_sheet = staged / sheet.name
            tower_sheet(staged / 'TowerNear.cloudsdf', staged_sheet)
            staged_sheet.replace(sheet)
            inherit_output_permissions(sheet)
        for path in files:
            destination = output / path.name
            path.replace(destination)
            inherit_output_permissions(destination)


if __name__ == '__main__':
    main()
