"""Export the real P10 density and independent coarse shading fields through Blender MCP."""

import bpy
import openvdb as vdb
import numpy as np
from pathlib import Path
import json

ROOT = Path('D:/AI/Codex/CloudPainterlyTrial_2026-11-05')
SOURCE = Path('D:/AI/Codex/CloudCottonBoundary_2026-11-05')


def filter_field(array):
    """Smooth the guide field with an explicit seven-tap separable kernel."""
    kernel = [.04, .11, .21, .28, .21, .11, .04]
    result = array
    for axis in range(3):
        temporary = result * kernel[3]
        for offset in range(1, 4):
            temporary += (np.roll(result, offset, axis=axis) + np.roll(result, -offset, axis=axis)) * kernel[3 + offset]
        result = temporary
    return result


def export():
    """Reduce density by block averaging and color by density-weighted averaging; retain provenance."""
    metadata = json.loads((SOURCE / '04_Validation/P10_bake.json').read_text())
    origin = np.array(metadata['index_origin'], dtype=np.int32)
    original_shape = np.array(metadata['dense_extent_voxels'], dtype=np.int32)
    voxel = metadata['voxel_size']
    factor = 3
    shape = ((original_shape + factor - 1) // factor) * factor
    reduced_shape = shape // factor
    density_grid = vdb.read(str(SOURCE / '07_Volume/Cotton_P10.vdb'), 'density')
    color_grid = vdb.read(str(SOURCE / '07_Volume/Cotton_P10.vdb'), 'color')
    density = np.zeros(tuple(reduced_shape), dtype=np.float32)
    color = np.zeros(tuple(reduced_shape) + (3,), dtype=np.float32)
    for z in range(0, int(shape[2]), factor):
        slab_shape = (int(shape[0]), int(shape[1]), factor)
        d = np.zeros(slab_shape, dtype=np.float32)
        c = np.zeros(slab_shape + (3,), dtype=np.float32)
        ijk = tuple(int(item) for item in origin + [0, 0, z])
        density_grid.copyToArray(d, ijk=ijk)
        color_grid.copyToArray(c, ijk=ijk)
        block = (int(reduced_shape[0]), factor, int(reduced_shape[1]), factor, factor)
        reduced = d.reshape(block).mean(axis=(1, 3, 4))
        weighted = (c * d[..., None]).reshape(block + (3,)).mean(axis=(1, 3, 4))
        density[:, :, z // factor] = reduced
        color[:, :, z // factor] = weighted / np.maximum(reduced[..., None], .000001)
    # OpenVDB indices denote sample centers, while texture coordinates describe voxel faces.
    minimum = (origin.astype(np.float64) - .5) * voxel
    maximum = (origin.astype(np.float64) + shape - .5) * voxel
    np.savez_compressed(ROOT / '02_Data/P10_reduced.npz', density=density.astype(np.float16), color=color.astype(np.float16))
    mesh = bpy.data.meshes['CB_OriginalHBackup']
    mesh.calc_loop_triangles()
    points = np.array([tuple(vertex.co) for vertex in mesh.vertices], dtype=np.float32)
    triangles = np.array([tuple(face.vertices) for face in mesh.loop_triangles], dtype=np.uint32)
    normal_voxel = voxel * 4
    transform = vdb.createLinearTransform(voxelSize=normal_voxel)
    sdf = vdb.FloatGrid.createLevelSetFromPolygons(points, triangles=triangles, transform=transform, halfWidth=14)
    low_origin = np.floor(minimum / normal_voxel).astype(np.int32) - 8
    low_maximum = np.ceil(maximum / normal_voxel).astype(np.int32) + 8
    low_shape = low_maximum - low_origin + 1
    field = np.empty(tuple(low_shape), dtype=np.float32)
    sdf.copyToArray(field, ijk=tuple(int(item) for item in low_origin))
    field = filter_field(field)
    gradients = np.gradient(field, normal_voxel)
    length = np.maximum(np.sqrt(sum(component * component for component in gradients)), .0001)
    gradients = [component / length for component in gradients]
    curvature = np.zeros(tuple(low_shape), dtype=np.float32)
    for axis, component in enumerate(gradients):
        curvature += np.gradient(component, normal_voxel, axis=axis)
    axes = [(low_origin[axis] + np.arange(low_shape[axis], dtype=np.float32)) * normal_voxel for axis in range(3)]
    x, y, z = np.meshgrid(*axes, indexing='ij', sparse=True)
    mx = x * .045
    my = y * .12
    mz = (z - 4.2) * .055
    macro_length = np.maximum(np.sqrt(mx * mx + my * my + mz * mz), .0001)
    normal = np.stack([gradients[0] * .6 + mx / macro_length * .4,
                       gradients[1] * .6 + my / macro_length * .4,
                       gradients[2] * .6 + mz / macro_length * .4], axis=-1)
    normal /= np.maximum(np.linalg.norm(normal, axis=-1)[..., None], .0001)
    cavity = np.clip(1 + curvature * .05, .60, 1)
    shading = np.concatenate([normal, cavity[..., None]], axis=-1).astype(np.float16)
    np.savez_compressed(ROOT / '02_Data/coarse_shading.npz', shading=shading)
    result = {'source_file': str(SOURCE / '07_Volume/Cotton_P10.vdb'), 'source_voxel': voxel,
              'source_shape': original_shape.tolist(), 'block_average_factor': factor,
              'shape': reduced_shape.tolist(), 'voxel': voxel * factor,
              'minimum': minimum.tolist(), 'maximum': maximum.tolist(),
              'shading_shape': low_shape.tolist(), 'shading_voxel': normal_voxel,
              'shading_minimum': ((low_origin - .5) * normal_voxel).tolist(),
              'shading_maximum': ((low_maximum + .5) * normal_voxel).tolist(),
              'density_minmax': [float(density.min()), float(density.max())],
              'shading_contract': 'XYZ normalized guide-SDF/macro normal .60/.40, W curvature cavity. Not physical lighting or a shadow cache.',
              'density_contract': 'P10 density block-average3. All trial variants share exact density. Lower resolution is a separate quality tradeoff, not lossless compression.',
              'color_contract': 'Density-weighted P10 linear RGB for baseline comparison only.',
              'blender_version': bpy.app.version_string, 'source_unchanged': True}
    (ROOT / '02_Data/fields.json').write_text(json.dumps(result, indent=2), encoding='utf-8')
    print(json.dumps(result), flush=True)
    return result
