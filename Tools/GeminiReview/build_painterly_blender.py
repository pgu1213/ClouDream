"""Keep native P10 density resolution while trialing independent coarse lighting and paint fields."""

import bpy
import openvdb as vdb
import numpy as np
from pathlib import Path
import json
from mathutils import Vector

ROOT = Path('D:/AI/Codex/CloudPainterlyTrial_2026-11-05')
SOURCE = Path('D:/AI/Codex/CloudCottonBoundary_2026-11-05')


def make_fields():
    """Preserve every source density voxel and store normals/cavity/brush independently."""
    density = vdb.read(str(SOURCE / '07_Volume/Cotton_P10.vdb'), 'density')
    fields = [density]
    meta = json.loads((ROOT / '02_Data/runtime.json').read_text())
    data = np.load(ROOT / '02_Data/runtime_fields.npz')
    for name, array, minimum, maximum in [
        ('trial_normal', data['shading'][..., :3].astype(np.float32), meta['shading_minimum'], meta['shading_maximum']),
        ('trial_cavity', data['shading'][..., 3].astype(np.float32), meta['shading_minimum'], meta['shading_maximum']),
        ('trial_brush', data['brush'].astype(np.float32) / 255, meta['minimum'], meta['maximum'])]:
        # GPU field extents are face bounds. Nonuniform axes preserve exact sample-center registration.
        size = (np.array(maximum) - np.array(minimum)) / np.array(array.shape[:3])
        matrix = [[float(size[0]), 0, 0, 0], [0, float(size[1]), 0, 0], [0, 0, float(size[2]), 0],
                  [float(minimum[0] + size[0] * .5), float(minimum[1] + size[1] * .5), float(minimum[2] + size[2] * .5), 1]]
        transform = vdb.createLinearTransform(matrix)
        if array.ndim == 4:
            grid = vdb.Vec3SGrid(background=(0, 0, 0))
            grid.copyFromArray(np.ascontiguousarray(array), tolerance=(.0001, .0001, .0001))
        else:
            grid = vdb.FloatGrid(background=0)
            grid.copyFromArray(np.ascontiguousarray(array), tolerance=.0001)
        grid.name = name
        grid.transform = transform
        fields.append(grid)
    path = ROOT / '02_Data/P11_native_fields_R2.vdb'
    vdb.write(str(path), grids=fields)
    write_json('05_Validation/native_field_contract.json', {'density_source':str(SOURCE/'07_Volume/Cotton_P10.vdb'),
               'density_voxels_preserved':True,'density_voxel':.0165,'normal_shape':list(data['shading'].shape),
               'brush_shape':list(data['brush'].shape),'cache':str(path),'bytes':path.stat().st_size,
               'lighting':'artist normal/cavity fields, not an irradiance or physical shadow cache',
               'representative_depth_shading':False,'brush_location':'Blender volume sample, not post-process'})


def write_json(relative, value):
    """Retain native shader/data/camera facts alongside the evaluation captures."""
    (ROOT / relative).write_text(json.dumps(value, ensure_ascii=False, indent=2), encoding='utf-8')


def new_node(tree, kind, label, x, y):
    """Create a named node so the user can inspect the actual experiment in Blender."""
    node = tree.nodes.new(kind)
    node.label = label
    node.name = label
    node.location = (x, y)
    return node


def math_node(tree, operation, a, b, x, y, label):
    """Create a scalar operator with sockets or explicit scalar inputs."""
    node = new_node(tree, 'ShaderNodeMath', label, x, y)
    node.operation = operation
    for index, value in enumerate([a, b]):
        if hasattr(value, 'node'):
            tree.links.new(value, node.inputs[index])
        else:
            node.inputs[index].default_value = value
    return node.outputs[0]


def make_material(paint=False):
    """Shade unchanged native density from coarse normals and optionally a local3D paint field."""
    name = 'P11_Painted' if paint else 'P11_Unaccented'
    material = bpy.data.materials.new(name)
    material.use_nodes = True
    tree = material.node_tree
    tree.nodes.clear()
    info = new_node(tree, 'ShaderNodeVolumeInfo', 'Native P10 density, unchanged', -1100, -500)
    normal = new_node(tree, 'ShaderNodeAttribute', 'Independent coarse normal', -1400, 400)
    normal.attribute_name = 'trial_normal'
    normalize = new_node(tree, 'ShaderNodeVectorMath', 'Normalize interpolated normal', -1150, 400)
    normalize.operation = 'NORMALIZE'
    tree.links.new(normal.outputs['Vector'], normalize.inputs[0])
    sun = new_node(tree, 'ShaderNodeCombineXYZ', 'EDIT SUN VECTOR - no density rebake', -1400, 50)
    for socket, value in zip(sun.inputs, [-.72, -.05, .69]):
        socket.default_value = value
    sun_normal = new_node(tree, 'ShaderNodeVectorMath', 'Normalize art light', -1150, 100)
    sun_normal.operation = 'NORMALIZE'
    tree.links.new(sun.outputs[0], sun_normal.inputs[0])
    dot = new_node(tree, 'ShaderNodeVectorMath', 'Normal dot editable Sun', -900, 400)
    dot.operation = 'DOT_PRODUCT'
    tree.links.new(normalize.outputs[0], dot.inputs[0])
    tree.links.new(sun_normal.outputs[0], dot.inputs[1])
    separate = new_node(tree, 'ShaderNodeSeparateXYZ', 'Upward sky wrap', -900, 150)
    tree.links.new(normalize.outputs[0], separate.inputs[0])
    direct = math_node(tree, 'ADD', math_node(tree,'MULTIPLY',dot.outputs['Value'],.5,-650,450,'NdotL half'), .5,-430,450,'Half Lambert')
    sky = math_node(tree,'ADD',math_node(tree,'MULTIPLY',separate.outputs['Z'],.5,-650,200,'Up half'),.5,-430,200,'Sky wrap')
    direct = math_node(tree,'MULTIPLY',direct,.72,-200,450,'Directional weight')
    sky = math_node(tree,'MULTIPLY',sky,.28,-200,200,'Sky weight')
    light = math_node(tree,'ADD',direct,sky,20,400,'Large form light')
    cavity = new_node(tree,'ShaderNodeAttribute','Coarse curvature cavity',-650,-100)
    cavity.attribute_name = 'trial_cavity'
    cavity_mix = math_node(tree,'ADD',math_node(tree,'MULTIPLY',cavity.outputs['Fac'],.82,-430,-100,'Cavity weight'),.18,-200,-100,'Cavity floor')
    light = math_node(tree,'MULTIPLY',light,cavity_mix,230,400,'Art lighting, not physical scattering')
    if paint:
        brush = new_node(tree,'ShaderNodeAttribute','Local 3D anisotropic paint',-430,-350)
        brush.attribute_name = 'trial_brush'
        centered = math_node(tree,'SUBTRACT',brush.outputs['Fac'],.5,-200,-350,'Center brush')
        strength = math_node(tree,'MULTIPLY',centered,.16,20,-350,'EDIT BRUSH AMPLITUDE')
        delta = math_node(tree,'SUBTRACT',light,.60,230,100,'Terminator center')
        absolute = math_node(tree,'ABSOLUTE',delta,0,450,100,'Distance from terminator')
        mask = new_node(tree,'ShaderNodeMapRange','Soft terminator paint mask',660,100)
        mask.clamp = True
        mask.interpolation_type = 'SMOOTHSTEP'
        tree.links.new(absolute,mask.inputs['Value'])
        mask.inputs['From Min'].default_value = .08
        mask.inputs['From Max'].default_value = .32
        mask.inputs['To Min'].default_value = 1
        mask.inputs['To Max'].default_value = 0
        accent = math_node(tree,'MULTIPLY',strength,mask.outputs['Result'],900,100,'Paint changes color only')
        light = math_node(tree,'ADD',light,accent,1110,400,'No cluster-dot color reinforcement')
    ramp = new_node(tree,'ShaderNodeValToRGB','Three soft color families',1350,400)
    ramp.color_ramp.interpolation = 'EASE'
    low = ramp.color_ramp.elements[0]
    high = ramp.color_ramp.elements[1]
    low.position = .08
    low.color = (.065,.105,.25,1)
    high.position = .89
    high.color = (.98,.82,.60,1)
    middle = ramp.color_ramp.elements.new(.54)
    middle.color = (.18,.27,.52,1)
    tree.links.new(light,ramp.inputs['Fac'])
    volume = new_node(tree,'ShaderNodeVolumePrincipled','Optical extinction and art emission',1650,300)
    volume.inputs['Density Attribute'].default_value = ''
    volume.inputs['Color'].default_value = (0,0,0,1)
    tree.links.new(info.outputs['Density'],volume.inputs['Density'])
    tree.links.new(ramp.outputs['Color'],volume.inputs['Emission Color'])
    strength = math_node(tree,'MULTIPLY',info.outputs['Density'],.98,1350,-200,'Density-limited art emission')
    tree.links.new(strength,volume.inputs['Emission Strength'])
    output = new_node(tree,'ShaderNodeOutputMaterial','Native volume output',1950,300)
    tree.links.new(volume.outputs['Volume'],output.inputs['Volume'])
    return material


def build():
    """Create a separate review scene/file, preserving source files and camera conditions."""
    if bpy.data.scenes.get('P11_NativeTrial'):
        raise RuntimeError('Trial scene already exists; do not silently duplicate it.')
    if not (ROOT / '02_Data/P11_native_fields_R2.vdb').exists():
        make_fields()
    original = bpy.data.scenes['CB_FinalCotton']
    scene = original.copy()
    scene.name = 'P11_NativeTrial'
    scene.use_fake_user = True
    # Copy every shared object and datablock before changing materials, visibility, or camera.
    for obj in list(scene.objects):
        scene.collection.objects.unlink(obj)
        duplicate = obj.copy()
        duplicate.data = obj.data.copy()
        duplicate.name = 'P11_' + obj.name
        scene.collection.objects.link(duplicate)
        if obj == original.camera:
            scene.camera = duplicate
    bpy.context.window.scene = scene
    cloud = next(obj for obj in scene.objects if obj.type == 'VOLUME')
    cloud.data.filepath = str(ROOT / '02_Data/P11_native_fields_R2.vdb')
    cloud.data.materials.clear()
    unaccented = bpy.data.materials.get('P11_Unaccented')
    if unaccented is None:
        unaccented = make_material(False)
    painted = bpy.data.materials.get('P11_Painted')
    if painted is None:
        painted = make_material(True)
    cloud.data.materials.append(unaccented)
    bpy.data.materials['P11_Unaccented'].use_fake_user = True
    bpy.data.materials['P11_Painted'].use_fake_user = True
    scene.render.resolution_x = 1280
    scene.render.resolution_y = 1024
    scene.render.resolution_percentage = 100
    scene['trial_status'] = 'User decision pending. Full native P10 density; independent normal/cavity/paint fields. NoUnity integration.'
    scene['representative_depth_shading'] = False
    scene['dynamic_art_light'] = True
    for volume in bpy.data.volumes:
        if volume.filepath:
            volume.filepath = bpy.path.abspath(volume.filepath)
    cloud['no_cards_no_core_no_hair'] = True
    write_json('05_Validation/native_scene.json',{'scene':scene.name,'cloud':cloud.name,'density_voxel':.0165,
               'render_engine':scene.render.engine,'volume_samples':scene.eevee.volumetric_samples,
               'dynamic_art_light':True,'brush_per_volume_sample':True,'representative_depth':False,
               'voxel_resolution_reduced':False,'new_cache':cloud.data.filepath})
    for window in bpy.context.window_manager.windows:
        window.scene = scene
    for other in list(bpy.data.scenes):
        if other != scene:
            bpy.data.scenes.remove(other)
    cloud.data.filepath = '//../02_Data/P11_native_fields_R2.vdb'
    bpy.ops.wm.save_as_mainfile(filepath=str(ROOT / '06_Prototype/PainterlyNativeTrial.blend'))
    print('NATIVE_TRIAL_READY',flush=True)


def render_native(label='B', view='Front'):
    """Render fixed-density native ablations under the original P10 camera/exposure settings."""
    scene = bpy.data.scenes['P11_NativeTrial']
    bpy.context.window.scene = scene
    cloud = next(obj for obj in scene.objects if obj.type == 'VOLUME')
    cloud.data.materials[0] = bpy.data.materials['P11_Painted' if label == 'F' else 'P11_Unaccented']
    target = Vector((0,0,4.2))
    scale = 14.2
    if view == 'Edge':
        target = Vector((-.7,0,8))
        scale = 4.8
    if view == 'Close':
        target = Vector((-1.1,-.5,5.8))
        scale = 4.5
    direction = Vector((0,-1,.18)).normalized()
    scene.camera.location = target + direction * 26
    scene.camera.rotation_euler = (target-scene.camera.location).to_track_quat('-Z','Y').to_euler()
    scene.camera.data.ortho_scale = scale
    # Keep the valid finite optical-depth interval consistent with each registered camera.
    cloud.data.grids.load()
    bpy.context.view_layer.update()
    distances = [(scene.camera.matrix_world.inverted() @ (cloud.matrix_world @ Vector(corner))).z * -1 for corner in cloud.bound_box]
    scene.eevee.volumetric_start = max(.05,min(distances)-.5)
    scene.eevee.volumetric_end = max(distances)+.5
    scene.render.filepath = str(ROOT/'03_Renders'/('Native_'+label+'_'+view+'.png'))
    bpy.ops.render.render(write_still=True)
    write_json('03_Renders/Native_'+label+'_'+view+'.json', {'camera':list(scene.camera.location),'target':list(target),
               'scale':scale,'range':[scene.eevee.volumetric_start,scene.eevee.volumetric_end],
               'steps':scene.eevee.volumetric_samples,'density_voxel':.0165,'native_field':True,'label':label})
    print('RENDERED_NATIVE',label,view,flush=True)
