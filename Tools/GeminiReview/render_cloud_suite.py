"""Blender MCP volume packing and common-camera rendering for all shape classes."""

import bpy
import numpy as np
import openvdb as vdb
import json
from pathlib import Path
from mathutils import Vector
import sys
sys.path.insert(0, 'D:/Dev/ClouDream/Tools/GeminiReview')
import importlib
import cloud_suite_config
importlib.reload(cloud_suite_config)
from cloud_suite_config import ROOT, STYLE, SUNS, style_hash, hash_for


def write(name, value):
    """Record actual capture or validation facts under the configured output root."""
    (ROOT / name).write_text(json.dumps(value, ensure_ascii=False, indent=2), encoding='utf-8')


def ensure_template():
    """Load the self-contained shared shader template when building a new arbitrary mesh later."""
    if bpy.data.scenes.get('C_PaintedVolume_R5'):
        return
    path = ROOT / '05_Source/StyleTemplate.blend'
    with bpy.data.libraries.load(str(path), link=False) as (available, requested):
        requested.scenes = ['CloudSuite_StyleTemplate']
    requested.scenes[0].name = 'C_PaintedVolume_R5'


def clone(name, source_name='C_PaintedVolume_R5'):
    """Copy shader data and isolated collections while keeping Render Layers bound to the new scene."""
    source = bpy.data.scenes[source_name]
    scene = source.copy()
    scene.name = name
    scene.use_fake_user = True
    objects = {}
    for obj in source.objects:
        duplicate = obj.copy()
        if obj.data:
            duplicate.data = obj.data.copy()
        objects[obj] = duplicate
        if obj.type == 'VOLUME':
            duplicate.data.filepath = bpy.path.abspath(obj.data.filepath)
            materials = [material.copy() for material in obj.data.materials]
            duplicate.data.materials.clear()
            for material in materials:
                duplicate.data.materials.append(material)
    for obj, duplicate in objects.items():
        if obj.parent in objects:
            duplicate.parent = objects[obj.parent]
    for obj in list(scene.collection.objects):
        scene.collection.objects.unlink(obj)
    for collection in list(scene.collection.children):
        scene.collection.children.unlink(collection)
    for obj in source.collection.objects:
        scene.collection.objects.link(objects[obj])
    for collection in source.collection.children:
        copied = bpy.data.collections.new(name + '_' + collection.name)
        scene.collection.children.link(copied)
        for obj in collection.objects:
            copied.objects.link(objects[obj])
        for layer in scene.view_layers:
            layer.layer_collection.children[copied.name].exclude = source.view_layers[layer.name].layer_collection.children[collection.name].exclude
    scene.camera = objects[source.camera]
    scene.world = source.world.copy()
    scene.compositing_node_group = source.compositing_node_group.copy()
    for node in scene.compositing_node_group.nodes:
        if node.type == 'R_LAYERS':
            node.scene = scene
    for layer in scene.view_layers:
        layer.update()
        assert sum(obj.type == 'VOLUME' for obj in layer.objects) == 1
    return scene


def grid_transform(minimum, spacing):
    """Place voxel centers explicitly, preserving the same canonical-coordinate field contract."""
    matrix = np.eye(4)
    matrix[np.arange(3), np.arange(3)] = spacing
    matrix[3, :3] = np.array(minimum) + np.array(spacing) * .5
    return vdb.createLinearTransform(matrix=matrix.tolist())


def vector_grid(name, values, transform):
    """Store three independently sampled floating fields without RGB display conversion."""
    grid = vdb.Vec3SGrid(background=(0, 0, 0))
    grid.name = name
    grid.transform = transform
    grid.copyFromArray(np.ascontiguousarray(values, dtype=np.float32), tolerance=(.0001, .0001, .0001))
    return grid


def scalar_grid(name, values, transform):
    """Store a scalar optical or visibility field without normalizing its physical units."""
    grid = vdb.FloatGrid(background=0)
    grid.name = name
    grid.transform = transform
    grid.copyFromArray(np.ascontiguousarray(values, dtype=np.float32), tolerance=.0001)
    return grid


def pack(identifier, revision='R1'):
    """Pack fresh shape-specific density/lighting caches using the shared style settings."""
    source_folder = ROOT / '07_Data' / identifier
    folder = source_folder
    if revision != 'R1':
        folder = ROOT / '07_Data' / revision / identifier
    meta = json.loads((source_folder / 'grid.json').read_text())
    fields = json.loads((folder / 'fields.json').read_text())
    assert fields['style_sha256'] == hash_for(revision) and not fields['overrides']
    density_transform = grid_transform(meta['minimum'], [meta['voxel']] * 3)
    field_transform = grid_transform(fields['minimum'], fields['spacing'])
    for mode, prefix, normal_name, visibility_name in [
        ('fine', 'base', 'mt_normal', 'mt_visibility'),
        ('proxy', 'paint', 'cp_dry_normal', 'cp_dry_visibility')]:
        density = np.load(folder / (mode + '_density.npy'), mmap_mode='r')
        normal = np.load(folder / (prefix + '_normal.npy'), mmap_mode='r')
        visibility = np.load(folder / (prefix + '_visibility.npy'), mmap_mode='r')
        assert np.isfinite(density).all() and np.isfinite(normal).all() and np.isfinite(visibility).all()
        grids = [scalar_grid('density', density, density_transform),
                 vector_grid(normal_name, normal, field_transform),
                 vector_grid(visibility_name, visibility[..., :3], field_transform),
                 scalar_grid(visibility_name + '_extra', visibility[..., 3], field_transform)]
        vdb.write(str(folder / (mode + '.vdb')), grids=grids)
    print('SUITE_VDB_READY', identifier, flush=True)


def setup(identifier, revision='R1'):
    """Clone one shared renderer; the only per-object material number is inverse physical scale."""
    ensure_template()
    source_folder = ROOT / '07_Data' / identifier
    meta = json.loads((source_folder / 'source.json').read_text())
    folder = source_folder
    suffix = ''
    if revision != 'R1':
        folder = ROOT / '07_Data' / revision / identifier
        suffix = '_' + revision
    fields = json.loads((folder / 'fields.json').read_text())
    scene = clone('Cloud_' + identifier + suffix, 'C_PaintedVolume_R5')
    scale = meta['world_scale']
    for layer in scene.view_layers:
        layer.update()
        volume = next(obj for obj in layer.objects if obj.type == 'VOLUME')
        mode = 'fine'
        if layer.name == 'CP_BroadLighting':
            mode = 'proxy'
        volume.data.filepath = str(folder / (mode + '.vdb'))
        volume.data.render.space = 'WORLD'
        volume.scale = (scale, scale, scale)
        volume.location = (0, 0, 0)
        tree = volume.data.materials[0].node_tree
        density = tree.nodes['Native P10 optical density'].outputs['Density']
        compensation = tree.nodes.new('ShaderNodeMath')
        compensation.name = 'Inverse world-scale optical compensation'
        compensation.operation = 'MULTIPLY'
        compensation.inputs[1].default_value = 1 / scale
        tree.links.new(density, compensation.inputs[0])
        if mode == 'fine':
            tree.links.new(compensation.outputs[0], tree.nodes['Single optical volume'].inputs['Density'])
            tree.links.new(compensation.outputs[0], tree.nodes['Density-limited emission'].inputs[0])
            tree.nodes['Soft overlapping3D patch normal'].attribute_name = 'mt_normal'
            tree.nodes['Three discrete sun visibility caches'].attribute_name = 'mt_visibility'
            visibility = 'mt_visibility_extra'
        else:
            gain = tree.nodes['Shallow lighting moment shell only; native opacity unchanged']
            tree.links.new(compensation.outputs[0], gain.inputs[0])
            gain.inputs[1].default_value = STYLE['proxy_gain']
            visibility = 'cp_dry_visibility_extra'
        tree.nodes['Small tone-edge shift'].inputs[1].default_value = 0
        attribute = tree.nodes.new('ShaderNodeAttribute')
        attribute.name = 'Additional arbitrary-direction visibility bake'
        attribute.attribute_name = visibility
    scene['style_sha256'] = hash_for(revision)
    scene['sun_directions_json'] = json.dumps(fields['sun_directions'])
    scene['cloud_id'] = identifier
    scene['world_scale'] = scale
    scene['style_overrides'] = '{}'
    scene['source_geometry'] = meta['label']
    scene['light_contract'] = 'NdotL follows supplied sun direction; visibility regenerated per mesh/direction. Four bakes supplied, not free realtime relighting.'
    scene.render.resolution_x = 1024
    scene.render.resolution_y = 820
    scene.render.resolution_percentage = 100
    scene.eevee.volumetric_start = 16 * scale
    scene.eevee.volumetric_end = 38 * scale
    print('SUITE_SCENE_READY', identifier, scale, flush=True)


def light(scene, index):
    """Update actual Sun, artist direction and matching newly baked visibility together."""
    directions = SUNS
    if 'sun_directions_json' in scene:
        directions = json.loads(scene['sun_directions_json'])
    direction = Vector(directions[index]).normalized()
    for obj in scene.objects:
        if obj.type == 'LIGHT' and obj.data.type == 'SUN' and obj.data.energy > 1:
            obj.rotation_euler = (-direction).to_track_quat('-Z', 'Y').to_euler()
        if obj.type != 'VOLUME':
            continue
        tree = obj.data.materials[0].node_tree
        for socket, value in zip(tree.nodes['Editable sun direction; cache preset must correspond'].inputs, direction):
            socket.default_value = value
        selected = tree.nodes['Selected sunlight visibility']
        for link in list(selected.inputs[0].links):
            tree.links.remove(link)
        if index < 3:
            source = tree.nodes['Cache channels Sun0 Sun1 Sun2'].outputs[index]
        else:
            source = tree.nodes['Additional arbitrary-direction visibility bake'].outputs['Fac']
        tree.links.new(source, selected.inputs[0])
    scene['sun_preset'] = index


def capture(identifier, view='Front', sun=0, revision='R1'):
    """Use common normalized framing and automatic surface-target selection for every shape."""
    suffix = ''
    if revision.startswith('R2'):
        suffix = '_R2'
    scene = bpy.data.scenes['Cloud_' + identifier + suffix]
    scale = scene['world_scale']
    for obj in scene.objects:
        if obj.type == 'VOLUME':
            obj.data.render.space = 'WORLD'
    light(scene, sun)
    direction = Vector((0, -1, .18))
    target = Vector((0, 0, 0))
    ortho = 14.2
    if view == 'Side':
        direction = Vector((.85, -.45, .2))
    if view == 'Back':
        direction = Vector((.4, 1, .18))
    if view == 'Close':
        mesh = np.load(ROOT / '07_Data' / identifier / 'guide.npz')
        points = mesh['points']
        normals = mesh['normals']
        desired = (points.min(0) + points.max(0)) * .5
        desired[0] += .12 * np.ptp(points[:, 0])
        desired[2] += .10 * np.ptp(points[:, 2])
        score = np.sum(((points - desired) * np.array([1., .35, 1.])) ** 2, axis=1)
        score[normals[:, 1] > -.15] += 1000
        target = Vector(points[int(np.argmin(score))])
        direction = Vector((-.25, -1, .18))
        ortho = 4.5
    scene.camera.location = (target + direction.normalized() * 26) * scale
    scene.camera.rotation_euler = (target * scale - scene.camera.location).to_track_quat('-Z', 'Y').to_euler()
    scene.camera.data.ortho_scale = ortho * scale
    scene.camera.data.clip_start = .01 * scale
    scene.camera.data.clip_end = 100 * scale
    for window in bpy.context.window_manager.windows:
        window.scene = scene
    scene.render.image_settings.file_format = 'PNG'
    scene.render.image_settings.color_depth = '8'
    folder = ROOT / '02_Renders' / revision
    folder.mkdir(exist_ok=True)
    path = folder / (identifier + '_' + view + '_L' + str(sun) + '.png')
    scene.render.filepath = str(path)
    bpy.ops.render.render(write_still=True, scene=scene.name)
    write('02_Renders/' + revision + '/' + path.stem + '.json', dict(
        id=identifier, view=view, light=sun,
        sun_direction=list(Vector(json.loads(scene.get('sun_directions_json', json.dumps(SUNS)))[sun]).normalized()),
        scale=scale, canonical_target=list(target), world_camera=list(scene.camera.location),
        ortho_world=scene.camera.data.ortho_scale, style_sha256=scene['style_sha256'],
        overrides={}, volume_samples=scene.eevee.volumetric_samples,
        render_size=[scene.render.resolution_x, scene.render.resolution_y],
        exposure=scene.view_settings.exposure, transform=scene.view_settings.view_transform))
    print('SUITE_RENDERED', path.stem, flush=True)


def source_captures():
    """Record the actual input geometry separately from painterly appearance for pre-analysis."""
    scene = bpy.data.scenes.new('CloudSuite_SourceReview')
    scene.render.engine = 'BLENDER_WORKBENCH'
    scene.render.resolution_x = 640
    scene.render.resolution_y = 512
    scene.render.resolution_percentage = 100
    scene.world = bpy.data.worlds.new('SourceReview_World')
    scene.display.shading.light = 'STUDIO'
    scene.display.shading.color_type = 'SINGLE'
    scene.display.shading.single_color = (.65, .70, .78)
    scene.display.shading.show_shadows = True
    scene.display.shading.show_cavity = True
    camera = bpy.data.objects.new('SourceReview_Camera', bpy.data.cameras.new('SourceReview_Camera'))
    scene.collection.objects.link(camera)
    scene.camera = camera
    camera.data.type = 'ORTHO'
    camera.data.ortho_scale = 13
    camera.location = Vector((0, -1, .18)).normalized() * 26
    camera.rotation_euler = (-camera.location).to_track_quat('-Z', 'Y').to_euler()
    folder = ROOT / '02_Renders/Sources'
    folder.mkdir(exist_ok=True)
    for source in list(bpy.data.scenes['CloudSuite_Sources'].objects):
        scene.collection.objects.link(source)
        source.hide_render = False
        for window in bpy.context.window_manager.windows:
            window.scene = scene
        scene.render.filepath = str(folder / (source.name[:3] + '.png'))
        bpy.ops.render.render(write_still=True, scene=scene.name)
        source.hide_render = True
        scene.collection.objects.unlink(source)
    print('SOURCE_GEOMETRY_CAPTURES_READY', flush=True)


def scale_probes(source='S02'):
    """Render the exact same cached shape at three physical sizes, changing only derived optical scale."""
    for key, world_scale in [('QS', .3), ('QM', 1.), ('QL', 3.)]:
        scene = clone('Cloud_' + key, 'Cloud_' + source)
        scene['world_scale'] = world_scale
        scene['cloud_id'] = key
        scene.eevee.volumetric_start = 16 * world_scale
        scene.eevee.volumetric_end = 38 * world_scale
        for obj in scene.objects:
            if obj.type == 'VOLUME':
                obj.scale = (world_scale, world_scale, world_scale)
                obj.data.render.space = 'WORLD'
                tree = obj.data.materials[0].node_tree
                tree.nodes['Inverse world-scale optical compensation'].inputs[1].default_value = 1 / world_scale
        capture(key, 'Front', 0, 'Scale')
    print('THREE_PHYSICAL_SCALE_PROBES_READY', flush=True)
