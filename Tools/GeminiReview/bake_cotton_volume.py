"""Bake a single tufted optical cloud with Blender's bundled OpenVDB, invoked via Blender MCP."""

import bpy
import numpy as np
import openvdb as vdb
from pathlib import Path

BASE = Path('D:/Dev/ClouDream/Tools/GeminiReview/build_cotton_boundary.py')
exec(compile(BASE.read_text(encoding='utf-8'), str(BASE), 'exec'))


def value_noise(x, y, z, seed):
    """Evaluate deterministic continuous 3D value noise with quintic interpolation, without tiled pixel blocks."""
    axes = [x, y, z]
    integers = []
    fractions = []
    for axis in axes:
        floor = np.floor(axis)
        integers.append(floor.astype(np.int64).astype(np.uint32))
        t = (axis - floor).astype(np.float32)
        fractions.append(t * t * t * (t * (t * 6 - 15) + 10))
    result = np.zeros(np.broadcast_shapes(x.shape, y.shape, z.shape), dtype=np.float32)
    constants = [np.uint32(73856093), np.uint32(19349663), np.uint32(83492791)]
    for dx in range(2):
        for dy in range(2):
            for dz in range(2):
                offsets = [dx, dy, dz]
                hashed = np.uint32(seed)
                weight = 1.0
                for axis, offset in enumerate(offsets):
                    hashed = hashed ^ ((integers[axis] + np.uint32(offset)) * constants[axis])
                    if offset:
                        weight = weight * fractions[axis]
                    else:
                        weight = weight * (1 - fractions[axis])
                hashed = hashed ^ (hashed >> np.uint32(13))
                hashed = hashed * np.uint32(1274126177)
                hashed = hashed ^ (hashed >> np.uint32(16))
                random = (hashed & np.uint32(0x00ffffff)).astype(np.float32) / np.float32(16777215)
                result += random * weight
    return result


def palette(light):
    """Return continuous cream/blue-violet tones without adding geometric micro-normal wrinkles."""
    low = np.array((.065, .105, .25), dtype=np.float32)
    middle = np.array((.18, .27, .52), dtype=np.float32)
    high = np.array((.98, .82, .60), dtype=np.float32)
    first = np.clip((light - .08) / (.54 - .08), 0, 1)
    first = first * first * (3 - 2 * first)
    second = np.clip((light - .54) / (.89 - .54), 0, 1)
    second = second * second * (3 - 2 * second)
    colors = low + (middle - low) * first[..., None]
    return colors * (1 - second[..., None]) + high * second[..., None]


def bake(name='P8', voxel=.03, tuft_strength=.16, fade=.08, core_density=22, source_object=None, smooth_color=False, refined_tufts=False):
    """Bake actual density and color grids, removing both the hard mesh core and an overlay halo."""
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
    sdf = vdb.FloatGrid.createLevelSetFromPolygons(points, triangles=triangles, transform=transform, halfWidth=10)
    minimum = np.floor((points.min(axis=0) - .30) / voxel).astype(np.int32)
    maximum = np.ceil((points.max(axis=0) + .30) / voxel).astype(np.int32)
    shape = tuple(int(value) for value in maximum - minimum + 1)
    distance = np.empty(shape, dtype=np.float32)
    ijk = tuple(int(value) for value in minimum)
    sdf.copyToArray(distance, ijk=ijk)
    print('SDF BAKED', name, shape, float(distance.min()), float(distance.max()), flush=True)
    color_distance = distance
    if smooth_color:
        color_distance = distance.copy()
        kernel = np.array([.04, .11, .21, .28, .21, .11, .04], dtype=np.float32)
        for iteration in range(2):
            for axis in range(3):
                result = color_distance * kernel[3]
                for offset in range(1, 4):
                    result += (np.roll(color_distance, offset, axis=axis) +
                               np.roll(color_distance, -offset, axis=axis)) * kernel[3 + offset]
                color_distance = result
    gradients = np.gradient(color_distance, voxel)
    if smooth_color:
        del color_distance
    length = np.sqrt(sum(component * component for component in gradients))
    length = np.maximum(length, np.float32(.0001))
    for component in gradients:
        component /= length
    del length
    curvature = np.zeros(shape, dtype=np.float32)
    for axis, component in enumerate(gradients):
        curvature += np.gradient(component, voxel, axis=axis)
    density = np.zeros(shape, dtype=np.float32)
    colors = np.zeros(shape + (3,), dtype=np.float32)
    x = (minimum[0] + np.arange(shape[0], dtype=np.float32))[:, None, None] * voxel
    y = (minimum[1] + np.arange(shape[1], dtype=np.float32))[None, :, None] * voxel
    direction = np.array(tuple(LIGHT), dtype=np.float32)
    for start in range(0, shape[2], 12):
        end = min(shape[2], start + 12)
        z = (minimum[2] + np.arange(start, end, dtype=np.float32))[None, None, :] * voxel
        if refined_tufts:
            # A fixed orthogonal domain rotation avoids aligning the noise lattice with VDB voxel axes.
            from mathutils import Euler
            rotation = np.array(Euler((.38, .57, .26)).to_matrix(), dtype=np.float32)
            rx = rotation[0, 0] * x + rotation[0, 1] * y + rotation[0, 2] * z
            ry = rotation[1, 0] * x + rotation[1, 1] * y + rotation[1, 2] * z
            rz = rotation[2, 0] * x + rotation[2, 1] * y + rotation[2, 2] * z
            coarse = value_noise(rx * 6, ry * 6, rz * 6, 173)
            medium = value_noise(rx * 12, ry * 12, rz * 12, 947)
            upward = np.clip((gradients[2][:, :, start:end] + .4) / 1.1, 0, 1)
            protected_valley = np.clip(1 + curvature[:, :, start:end] * .075, .12, 1)
            exposure = (.25 + upward * .75) * protected_valley
            billow = np.maximum(coarse - .36, 0) * tuft_strength
            warp = (-billow + (medium - .5) * .025) * exposure
        else:
            coarse = value_noise(x * 10, y * 10, z * 10, 173)
            medium = value_noise(x * 23, y * 23, z * 23, 947)
            fine = value_noise(x * 52, y * 52, z * 52, 233)
            warp = (coarse - .5) * tuft_strength + (medium - .5) * .055 + (fine - .5) * .016
        envelope = np.clip((-distance[:, :, start:end] - warp + .025) / fade, 0, 1)
        envelope = envelope * envelope * (3 - 2 * envelope)
        density[:, :, start:end] = envelope * core_density
        nx = gradients[0][:, :, start:end]
        ny = gradients[1][:, :, start:end]
        nz = gradients[2][:, :, start:end]
        mx = x * .045
        my = y * .12
        mz = (z - 4.2) * .055
        macro_length = np.maximum(np.sqrt(mx * mx + my * my + mz * mz), .0001)
        local_mix = .58
        macro_mix = .42
        if refined_tufts:
            local_mix = .50
            macro_mix = .50
        nx = nx * local_mix + mx / macro_length * macro_mix
        ny = ny * local_mix + my / macro_length * macro_mix
        nz = nz * local_mix + mz / macro_length * macro_mix
        normal_length = np.maximum(np.sqrt(nx * nx + ny * ny + nz * nz), .0001)
        nx /= normal_length
        ny /= normal_length
        nz /= normal_length
        directional = (nx * direction[0] + ny * direction[1] + nz * direction[2]) * .5 + .5
        skylight = nz * .5 + .5
        curvature_amount = .10
        if smooth_color:
            curvature_amount = .055
        cavity_floor = .45
        if refined_tufts:
            curvature_amount = .025
            cavity_floor = .72
        cavity = np.clip(1 + curvature[:, :, start:end] * curvature_amount, cavity_floor, 1)
        light = (directional * .72 + skylight * .28) * (cavity * .82 + .18)
        paint = value_noise(x * 3.6, y * 3.6, z * 3.6, 811) - .5
        light += paint * .06
        section = palette(light)
        section[envelope < .00005] = 0
        colors[:, :, start:end] = section
    assert np.isfinite(density).all() and np.isfinite(colors).all()
    assert density.min() >= 0 and density.max() <= core_density + .001
    grid = vdb.FloatGrid(background=0)
    grid.name = 'density'
    grid.transform = transform
    grid.gridClass = vdb.GridClass.FOG_VOLUME
    grid.copyFromArray(density, ijk=ijk, tolerance=.0005)
    color_grid = vdb.Vec3SGrid(background=(0, 0, 0))
    color_grid.name = 'color'
    color_grid.transform = transform
    color_grid.copyFromArray(colors, ijk=ijk, tolerance=(.0005, .0005, .0005))
    folder = ROOT / '07_Volume'
    folder.mkdir(exist_ok=True)
    path = folder / ('Cotton_' + name + '.vdb')
    vdb.write(str(path), grids=[grid, color_grid])
    write_json('04_Validation/' + name + '_bake.json', {
        'file': str(path), 'voxel_size': voxel, 'dense_extent_voxels': shape,
        'index_origin': ijk, 'density_min': float(density.min()), 'density_max': float(density.max()),
        'active_density_voxels': grid.activeVoxelCount(), 'active_color_voxels': color_grid.activeVoxelCount(),
        'density_finite': True, 'color_finite': True, 'core_density': core_density,
        'fade_width': fade, 'tuft_warp_strength': tuft_strength,
        'color_normal_smoothing': smooth_color, 'source_object': source_object,
        'refined_tufts': refined_tufts,
        'noise_contract': 'Rotated continuous noise6/12, outward biased and attenuated in concave/downward regions' if refined_tufts else 'Continuous noise10/23/52',
        'sdf_signed_range': [float(distance.min()), float(distance.max())],
        'grids': ['density FLOAT', 'color VECTOR_FLOAT'], 'opaque_mesh_surface': False,
        'post_blur': False, 'planes': 0,
        'lighting_contract': 'Linear RGB art lighting is baked in color grid. Density is actual final density, not a shader-only displacement.',
        'source': 'Independently authored from preserved H guide; not vendor source.'})
    print('VDB SAVED', str(path), grid.activeVoxelCount(), flush=True)
    return path


def material():
    """Use only standard VDB density and color inputs, with no unsupported sparse signed-distance lookup."""
    mat = bpy.data.materials.new('CB_BakedOpticalCotton')
    mat.use_nodes = True
    mat.use_fake_user = True
    tree = mat.node_tree
    tree.nodes.clear()
    info = node(tree, 'ShaderNodeVolumeInfo', 'Actual baked final density and linear paint color', (-600, 100))
    volume = node(tree, 'ShaderNodeVolumePrincipled', 'Single absorbing/emitting volume, not layered shells', (200, 100))
    volume.inputs['Density Attribute'].default_value = ''
    volume.inputs['Color'].default_value = (0, 0, 0, 1)
    tree.links.new(info.outputs['Density'], volume.inputs['Density'])
    tree.links.new(info.outputs['Color'], volume.inputs['Emission Color'])
    strength = scalar(tree, 'MULTIPLY', info.outputs['Density'], .98, 'Density-proportional radiance; no additive glowing halo', (-100, -150))
    tree.links.new(strength, volume.inputs['Emission Strength'])
    output = node(tree, 'ShaderNodeOutputMaterial', 'No surface shader', (500, 100))
    tree.links.new(volume.outputs[0], output.inputs['Volume'])
    return mat


def install(path):
    """Load the final optical data as a genuine Blender volume; hide all prior surface/halo experiments."""
    scene = bpy.data.scenes['CB_BoundaryStudy']
    bpy.context.window.scene = scene
    bpy.data.objects['CB_OpaqueCore'].hide_render = True
    bpy.data.objects['CB_CottonVolume'].hide_render = True
    field = bpy.data.objects.get('CB_BakedOpticalCloud')
    if not field:
        data = bpy.data.volumes.new('CB_BakedCottonVolumeData')
        field = bpy.data.objects.new('CB_BakedOpticalCloud', data)
        scene.collection.objects.link(field)
        data.materials.append(material())
    field.data.grids.unload()
    field.data.filepath = str(path)
    field.data.grids.load()
    field.hide_render = False
    configure_volume_samples(scene, 256)
    scene['representation'] = 'Baked single-density optical cloud'
    print('NATIVE VDB', [(grid.name, grid.data_type) for grid in field.data.grids])


def render_baked(name, direction=(0, -1, .18), target=(0, 0, 4.2), scale=14.2):
    """Render a real baked volume with depth samples concentrated around its finite bounds."""
    scene = bpy.data.scenes['CB_BoundaryStudy']
    bpy.context.window.scene = scene
    bpy.data.objects['CB_OpaqueCore'].hide_render = True
    bpy.data.objects['CB_CottonVolume'].hide_render = True
    bpy.data.objects['CB_BakedOpticalCloud'].hide_render = False
    view(direction, target, scale)
    bpy.context.view_layer.update()
    tight_volume_range()
    scene.render.filepath = str(ROOT / '02_Renders' / (name + '.png'))
    bpy.ops.render.render(write_still=True)
    write_json('02_Renders/' + name + '.json', {'representation': 'Actual final density + baked linear color VDB; one visible volume',
        'visible_mesh': False, 'planes': 0, 'post_blur': False, 'direction': direction, 'target': target, 'scale': scale,
        'volume_file': bpy.data.objects['CB_BakedOpticalCloud'].data.filepath,
        'range': [scene.eevee.volumetric_start, scene.eevee.volumetric_end],
        'steps': scene.eevee.volumetric_samples, 'resolution': [scene.render.resolution_x, scene.render.resolution_y],
        'film_transparent': scene.render.film_transparent})
    print('BAKED RENDER', name)
