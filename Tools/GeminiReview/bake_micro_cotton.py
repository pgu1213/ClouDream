"""Stream a resolved, smoothly overlapping micro-cotton density field through Blender's OpenVDB."""

import bpy
import numpy as np
import openvdb as vdb
from pathlib import Path
from mathutils import Euler

BASE = Path('D:/Dev/ClouDream/Tools/GeminiReview/bake_cotton_volume.py')
exec(compile(BASE.read_text(encoding='utf-8'), str(BASE), 'exec'))


def field_filter(array, wide=False):
    """Filter the 3D source field, using halo voxels so slab boundaries cannot create color seams."""
    if wide:
        kernel = [.04, .11, .21, .28, .21, .11, .04]
        passes = 2
    else:
        kernel = [.25, .5, .25]
        passes = 1
    result = array
    center = len(kernel) // 2
    for iteration in range(passes):
        for axis in range(3):
            temporary = result * kernel[center]
            for offset in range(1, center + 1):
                temporary += (np.roll(result, offset, axis=axis) + np.roll(result, -offset, axis=axis)) * kernel[center + offset]
            result = temporary
    return result


def cotton_clusters(x, y, z, seed=761):
    """Sum compact radial puffs on a jittered 3D lattice, with smooth overlap instead of Voronoi creases."""
    integers = []
    fractions = []
    for axis in [x, y, z]:
        floor = np.floor(axis)
        integers.append(floor.astype(np.int64).astype(np.uint32))
        fractions.append((axis - floor).astype(np.float32))
    total = np.zeros(np.broadcast_shapes(x.shape, y.shape, z.shape), dtype=np.float32)
    constants = [np.uint32(73856093), np.uint32(19349663), np.uint32(83492791)]
    for dx in [-1, 0, 1]:
        for dy in [-1, 0, 1]:
            for dz in [-1, 0, 1]:
                offsets = [dx, dy, dz]
                hashed = np.uint32(seed)
                for axis, offset in enumerate(offsets):
                    shift = np.uint32(offset & 0xffffffff)
                    hashed = hashed ^ ((integers[axis] + shift) * constants[axis])
                hashed = hashed ^ (hashed >> np.uint32(13))
                hashed = hashed * np.uint32(1274126177)
                hashed = hashed ^ (hashed >> np.uint32(16))
                squared_distance = 0
                for axis, offset in enumerate(offsets):
                    random = ((hashed >> np.uint32(axis * 10)) & np.uint32(1023)).astype(np.float32) / 1023
                    center = offset + .20 + random * .60
                    difference = fractions[axis] - center
                    squared_distance = squared_distance + difference * difference
                weight = np.maximum(1 - squared_distance / (.75 * .75), 0)
                total += weight * weight * weight
    return 1 - np.exp(total * -1.4)


def bake_micro(name='P10', voxel=.0165, source_object=None):
    """Bake actual sparse density/color in overlapping slabs, keeping memory bounded at finer resolution."""
    evaluated = None
    if source_object:
        evaluated = bpy.data.objects[source_object].evaluated_get(bpy.context.evaluated_depsgraph_get())
        mesh = evaluated.to_mesh()
    else:
        mesh = bpy.data.meshes['CB_OriginalHBackup']
    mesh.calc_loop_triangles()
    points = np.array([tuple(vertex.co) for vertex in mesh.vertices], dtype=np.float32)
    triangles = np.array([tuple(face.vertices) for face in mesh.loop_triangles], dtype=np.uint32)
    if evaluated:
        evaluated.to_mesh_clear()
    transform = vdb.createLinearTransform(voxelSize=voxel)
    sdf = vdb.FloatGrid.createLevelSetFromPolygons(points, triangles=triangles, transform=transform, halfWidth=12)
    minimum = np.floor((points.min(axis=0) - .30) / voxel).astype(np.int32)
    maximum = np.ceil((points.max(axis=0) + .30) / voxel).astype(np.int32)
    shape = tuple(int(value) for value in maximum - minimum + 1)
    density_grid = vdb.FloatGrid(background=0)
    density_grid.name = 'density'
    density_grid.transform = transform
    density_grid.gridClass = vdb.GridClass.FOG_VOLUME
    color_grid = vdb.Vec3SGrid(background=(0, 0, 0))
    color_grid.name = 'color'
    color_grid.transform = transform
    x = (minimum[0] + np.arange(shape[0], dtype=np.float32))[:, None, None] * voxel
    y = (minimum[1] + np.arange(shape[1], dtype=np.float32))[None, :, None] * voxel
    rotation = np.array(Euler((.38, .57, .26)).to_matrix(), dtype=np.float32)
    direction = np.array(tuple(LIGHT), dtype=np.float32)
    halo = 10
    slab = 24
    count = (shape[2] + slab - 1) // slab
    density_maximum = 0.0
    for number, start in enumerate(range(0, shape[2], slab), 1):
        end = min(shape[2], start + slab)
        distance = np.empty((shape[0], shape[1], end - start + halo * 2), dtype=np.float32)
        sdf.copyToArray(distance, ijk=(int(minimum[0]), int(minimum[1]), int(minimum[2]) + start - halo))
        base_distance = field_filter(distance)
        color_distance = field_filter(distance, wide=True)
        gradients = np.gradient(color_distance, voxel)
        length = np.maximum(np.sqrt(sum(component * component for component in gradients)), .0001)
        for component in gradients:
            component /= length
        del length
        curvature = np.zeros(distance.shape, dtype=np.float32)
        for axis, component in enumerate(gradients):
            curvature += np.gradient(component, voxel, axis=axis)
        base_distance = base_distance[:, :, halo:halo + end - start]
        curvature = np.clip(curvature[:, :, halo:halo + end - start], -8, 12)
        gradients = [component[:, :, halo:halo + end - start] for component in gradients]
        z = (minimum[2] + np.arange(start, end, dtype=np.float32))[None, None, :] * voxel
        rx = rotation[0, 0] * x + rotation[0, 1] * y + rotation[0, 2] * z
        ry = rotation[1, 0] * x + rotation[1, 1] * y + rotation[1, 2] * z
        rz = rotation[2, 0] * x + rotation[2, 1] * y + rotation[2, 2] * z
        clusters = cotton_clusters(rx / .085, ry / .085, rz / .085)
        coarse = value_noise(rx * 6, ry * 6, rz * 6, 173)
        detail = value_noise(rx * 18, ry * 18, rz * 18, 947)
        upward = np.clip((gradients[2] + .4) / 1.1, 0, 1)
        valley = np.clip(1 + curvature * .06, .30, 1)
        exposure = (.45 + upward * .55) * valley
        positive = coarse - .42
        positive = .5 * (positive + np.sqrt(positive * positive + .03 * .03))
        displacement = (positive * .15 + clusters * .075 + (detail - .5) * .012) * exposure
        envelope = np.clip((-base_distance + displacement + .012) / .060, 0, 1)
        envelope = envelope * envelope * (3 - 2 * envelope)
        density = envelope * 36
        mx = x * .045
        my = y * .12
        mz = (z - 4.2) * .055
        macro_length = np.maximum(np.sqrt(mx * mx + my * my + mz * mz), .0001)
        nx = gradients[0] * .60 + mx / macro_length * .40
        ny = gradients[1] * .60 + my / macro_length * .40
        nz = gradients[2] * .60 + mz / macro_length * .40
        normal_length = np.maximum(np.sqrt(nx * nx + ny * ny + nz * nz), .0001)
        nx /= normal_length
        ny /= normal_length
        nz /= normal_length
        directional = (nx * direction[0] + ny * direction[1] + nz * direction[2]) * .5 + .5
        sky = nz * .5 + .5
        cavity = np.clip(1 + curvature * .05, .60, 1)
        light = (directional * .72 + sky * .28) * (cavity * .82 + .18)
        transition = np.clip(1 - np.abs(light - .59) / .28, 0, 1)
        light += clusters * .09 * transition
        light += (value_noise(x * 3.6, y * 3.6, z * 3.6, 811) - .5) * .045
        colors = palette(light)
        colors[envelope < .00005] = 0
        assert np.isfinite(density).all() and np.isfinite(colors).all()
        index = (int(minimum[0]), int(minimum[1]), int(minimum[2]) + start)
        density_grid.copyFromArray(np.ascontiguousarray(density), ijk=index, tolerance=.0005)
        color_grid.copyFromArray(np.ascontiguousarray(colors), ijk=index, tolerance=(.0005, .0005, .0005))
        density_maximum = max(density_maximum, float(density.max()))
        write_json('04_Validation/' + name + '_progress.json', {'slabs_done': number, 'slabs_total': count, 'complete': False})
    folder = ROOT / '07_Volume'
    path = folder / ('Cotton_' + name + '.vdb')
    vdb.write(str(path), grids=[density_grid, color_grid])
    write_json('04_Validation/' + name + '_bake.json', {
        'file': str(path), 'voxel_size': voxel, 'dense_extent_voxels': shape, 'index_origin': [int(value) for value in minimum],
        'active_density_voxels': density_grid.activeVoxelCount(), 'active_color_voxels': color_grid.activeVoxelCount(),
        'density_min': 0, 'density_max': density_maximum, 'density_finite': True, 'color_finite': True,
        'clusters': '27 neighboring jittered compact radial kernels, smoothly summed; rotated .085m cells, .075m optical displacement',
        'noise': 'Rotated continuous6/18; no under-resolved23/52 noise',
        'fade_width': .060, 'core_density': 36, 'source_object': source_object,
        'color_contract': '3D SDF prefilter, local/macro normals .60/.40, curvature clamped -8..12, cavity .05 floor .60; positive cluster brush near terminator',
        'slab_contract': '24 central slices plus10-voxel halos; all color derivatives/filters have sufficient overlap; no image-space blur',
        'rendered_meshes': 0, 'planes': 0, 'hair': 0, 'dynamic_lighting': False})
    write_json('04_Validation/' + name + '_progress.json', {'slabs_done': count, 'slabs_total': count, 'complete': True})
    print('MICRO COTTON VDB', str(path), shape, density_grid.activeVoxelCount())
    return path
