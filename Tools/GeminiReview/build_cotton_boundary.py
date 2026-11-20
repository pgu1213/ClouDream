"""Independently authored cotton-like 3D density boundary, operated only through Blender MCP."""

import bpy
import json
from pathlib import Path
from mathutils import Vector

ROOT = Path('D:/AI/Codex/CloudCottonBoundary_2026-11-05')
LIGHT = Vector((-.72, -.05, .69)).normalized()


def write_json(relative, value):
    """Record actual runtime settings separately from visual interpretation."""
    path = ROOT / relative
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(json.dumps(value, ensure_ascii=False, indent=2), encoding='utf-8')


def configure_volume_samples(scene, requested=256):
    """Respect and record the runtime RNA limit instead of silently describing an unachievable sample count."""
    limit = scene.eevee.bl_rna.properties['volumetric_samples'].hard_max
    scene.eevee.volumetric_samples = min(requested, limit)
    scene['requested_volume_samples'] = requested
    scene['actual_volume_samples'] = scene.eevee.volumetric_samples
    return scene.eevee.volumetric_samples


def node(tree, kind, label, position=(0, 0)):
    """Create nodes by type and label independently designed intent."""
    result = tree.nodes.new(kind)
    result.label = label
    result.location = position
    return result


def scalar(tree, operation, a, b, label, position=(0, 0)):
    """Wire an explicit scalar operation from values or existing output sockets."""
    result = node(tree, 'ShaderNodeMath', label, position)
    result.operation = operation
    for index, value in enumerate([a, b]):
        if isinstance(value, (int, float)):
            result.inputs[index].default_value = value
        else:
            tree.links.new(value, result.inputs[index])
    return result.outputs[0]


def volume_material():
    """Shade actual native volume density with subdued art-directed scattering and density-limited fill."""
    material = bpy.data.materials.new('CB_CottonDensity')
    material.use_nodes = True
    material.use_fake_user = True
    tree = material.node_tree
    tree.nodes.clear()
    output = node(tree, 'ShaderNodeOutputMaterial', 'True volume shading; no alpha cards', (1000, 200))
    volume = node(tree, 'ShaderNodeVolumePrincipled', 'Real 3D optical thickness', (750, 200))
    volume.inputs['Density Attribute'].default_value = ''
    volume.inputs['Color'].default_value = (.78, .84, .97, 1)
    volume.inputs['Anisotropy'].default_value = .15
    tree.links.new(volume.outputs[0], output.inputs['Volume'])
    info = node(tree, 'ShaderNodeVolumeInfo', 'Native Mesh-to-Volume density', (-1400, 300))
    coordinates = node(tree, 'ShaderNodeTexCoord', 'Stable 3D coordinates', (-1700, -150))
    noise = node(tree, 'ShaderNodeTexNoise', 'Continuous cotton density, not isolated leaf stamps', (-1400, -200))
    noise.inputs['Scale'].default_value = 14
    noise.inputs['Detail'].default_value = 2
    noise.inputs['Roughness'].default_value = .65
    tree.links.new(coordinates.outputs['Object'], noise.inputs['Vector'])
    modulation = scalar(tree, 'MULTIPLY_ADD', noise.outputs['Fac'], 1.2, 'Cotton density modulation', (-1150, -200))
    modulation.node.inputs[2].default_value = .25
    density = scalar(tree, 'MULTIPLY', info.outputs['Density'], modulation, 'Preserve spatial density boundary', (-900, 200))
    density = scalar(tree, 'MULTIPLY', density, 2.0, 'Boundary optical density', (-650, 200))
    density.node.name = 'CB_OpticalDensity'
    tree.links.new(density, volume.inputs['Density'])
    recenter = node(tree, 'ShaderNodeVectorMath', 'Broad cloud mass center', (-1400, 800))
    recenter.operation = 'SUBTRACT'
    recenter.inputs[1].default_value = (0, 0, 4.2)
    tree.links.new(coordinates.outputs['Object'], recenter.inputs[0])
    ellipse = node(tree, 'ShaderNodeVectorMath', 'Macro volume light field', (-1150, 800))
    ellipse.operation = 'MULTIPLY'
    ellipse.inputs[1].default_value = (.045, .12, .055)
    tree.links.new(recenter.outputs[0], ellipse.inputs[0])
    normal = node(tree, 'ShaderNodeVectorMath', 'Low-frequency art light normal', (-900, 800))
    normal.operation = 'NORMALIZE'
    tree.links.new(ellipse.outputs[0], normal.inputs[0])
    dot = node(tree, 'ShaderNodeVectorMath', 'Same direction as H art light', (-650, 800))
    dot.operation = 'DOT_PRODUCT'
    dot.inputs[1].default_value = LIGHT
    tree.links.new(normal.outputs[0], dot.inputs[0])
    light = scalar(tree, 'MULTIPLY_ADD', dot.outputs['Value'], .5, 'Wrapped boundary lighting', (-400, 800))
    light.node.inputs[2].default_value = .5
    ramp = node(tree, 'ShaderNodeValToRGB', 'Cream crowns and violet boundary shadow', (-150, 800))
    ramp.color_ramp.elements[0].position = .12
    ramp.color_ramp.elements[0].color = (.08, .16, .38, 1)
    ramp.color_ramp.elements[1].position = .88
    ramp.color_ramp.elements[1].color = (.96, .81, .60, 1)
    middle = ramp.color_ramp.elements.new(.52)
    middle.color = (.22, .33, .60, 1)
    tree.links.new(light, ramp.inputs['Fac'])
    tree.links.new(ramp.outputs['Color'], volume.inputs['Emission Color'])
    emission = scalar(tree, 'MULTIPLY', density, .28, 'Density-limited art fill; not physical SSS', (350, 200))
    emission.node.name = 'CB_ArtFill'
    tree.links.new(emission, volume.inputs['Emission Strength'])
    material['scope'] = 'New native volume boundary, not recovered vendor shader. Artistic density emission supplements real scattering.'
    return material


def build():
    """Preserve H and create an isolated scene with an actual Volume datablock and density modifiers."""
    if bpy.data.scenes.get('CB_BoundaryStudy'):
        raise RuntimeError('Preserve existing cotton study rather than silently replacing it.')
    original = bpy.data.scenes['CF_FinalAsset']
    original.frame_set(1)
    source = bpy.data.objects['CF_Cloud_Editable']
    graph = bpy.context.evaluated_depsgraph_get()
    mesh = bpy.data.meshes.new_from_object(source.evaluated_get(graph), preserve_all_data_layers=True, depsgraph=graph)
    mesh.name = 'CB_FrozenHSurface'
    scene = bpy.data.scenes.new('CB_BoundaryStudy')
    scene.render.engine = original.render.engine
    scene.render.resolution_x = 1280
    scene.render.resolution_y = 1024
    scene.render.resolution_percentage = 50
    scene.render.image_settings.file_format = 'PNG'
    scene.view_settings.view_transform = original.view_settings.view_transform
    scene.view_settings.exposure = 0
    scene.view_settings.gamma = 1
    scene.world = original.world.copy()
    scene.eevee.taa_render_samples = 128
    scene.eevee.volumetric_tile_size = '2'
    configure_volume_samples(scene, 128)
    scene.eevee.use_volumetric_shadows = True
    scene.eevee.volumetric_shadow_samples = 32
    scene.eevee.use_volume_custom_range = True
    scene.eevee.volumetric_start = 12
    scene.eevee.volumetric_end = 40
    for obj in original.objects:
        if obj.type in {'CAMERA', 'LIGHT'}:
            duplicate = obj.copy()
            duplicate.data = obj.data.copy()
            duplicate.name = 'CB_' + obj.name
            scene.collection.objects.link(duplicate)
            if duplicate.type == 'CAMERA':
                scene.camera = duplicate
    body = bpy.data.objects.new('CB_OpaqueCore', mesh)
    scene.collection.objects.link(body)
    guide_mesh = mesh.copy()
    guide_mesh.name = 'CB_DensityGuideMesh'
    for vertex in guide_mesh.vertices:
        vertex.co += vertex.normal * .13
    guide = bpy.data.objects.new('CB_DensityGuide', guide_mesh)
    scene.collection.objects.link(guide)
    guide.hide_render = True
    guide.display_type = 'WIRE'
    volume_data = bpy.data.volumes.new('CB_CottonVolumeData')
    volume = bpy.data.objects.new('CB_CottonVolume', volume_data)
    scene.collection.objects.link(volume)
    volume_data.materials.append(volume_material())
    modifier = volume.modifiers.new('Native mesh to density volume', 'MESH_TO_VOLUME')
    modifier.object = guide
    modes = [item.identifier for item in modifier.bl_rna.properties['resolution_mode'].enum_items]
    if 'VOXEL_SIZE' in modes:
        modifier.resolution_mode = 'VOXEL_SIZE'
    modifier.voxel_size = .045
    modifier.interior_band_width = .6
    modifier.density = 1
    texture = bpy.data.textures.new('CB_CoherentCottonTurbulence', type='CLOUDS')
    texture.noise_scale = .18
    texture.noise_depth = 2
    displacement = volume.modifiers.new('Short 3D cotton boundary turbulence', 'VOLUME_DISPLACE')
    displacement.texture = texture
    displacement.strength = .13
    displacement.texture_sample_radius = .08
    bpy.context.window.scene = scene
    print('NATIVE VOLUME BUILT', volume.type, volume.data.name, [m.type for m in volume.modifiers])


def view(direction=(0, -1, .18), target=(0, 0, 4.2), scale=14.2):
    """Keep H's camera registration for material/representation comparisons."""
    camera = bpy.context.scene.camera
    target = Vector(target)
    camera.location = target + Vector(direction).normalized() * 26
    camera.rotation_euler = (target - camera.location).to_track_quat('-Z', 'Y').to_euler()
    camera.data.ortho_scale = scale


def render(name, body=True, volume=True, direction=(0, -1, .18), target=(0, 0, 4.2), scale=14.2):
    """Render actual 3D boundary evidence, never applying a post-render blur."""
    scene = bpy.data.scenes['CB_BoundaryStudy']
    bpy.context.window.scene = scene
    bpy.data.objects['CB_OpaqueCore'].hide_render = not body
    bpy.data.objects['CB_CottonVolume'].hide_render = not volume
    view(direction, target, scale)
    scene.render.filepath = str(ROOT / '02_Renders' / (name + '.png'))
    bpy.ops.render.render(write_still=True)
    field = bpy.data.objects['CB_CottonVolume']
    modifier = next(item for item in field.modifiers if item.type == 'MESH_TO_VOLUME')
    displacement = next(item for item in field.modifiers if item.type == 'VOLUME_DISPLACE')
    write_json('02_Renders/' + name + '.json', {'case': name, 'body': body, 'native_volume': volume,
        'volume_object_type': field.type, 'voxel_size': modifier.voxel_size,
        'displacement_strength': displacement.strength, 'displacement_noise_scale': displacement.texture.noise_scale,
        'camera_direction': direction, 'target': target, 'ortho_scale': scale,
        'resolution': [scene.render.resolution_x, scene.render.resolution_y, scene.render.resolution_percentage],
        'engine': scene.render.engine, 'samples': scene.eevee.taa_render_samples,
        'volumetric_steps': scene.eevee.volumetric_samples, 'post_blur': False, 'cards': 0,
        'film_transparent': scene.render.film_transparent,
        'optical_density_gain': bpy.data.materials['CB_CottonDensity'].node_tree.nodes['CB_OpticalDensity'].inputs[1].default_value,
        'art_fill_per_density': bpy.data.materials['CB_CottonDensity'].node_tree.nodes['CB_ArtFill'].inputs[1].default_value,
        'normal_grid_type': next(node for node in next(item for item in field.modifiers if item.type == 'NODES').node_group.nodes if node.type == 'STORE_NAMED_GRID').data_type
            if any(item.type == 'NODES' for item in field.modifiers) else 'none'})
    print('RENDERED', name)


def save():
    """Write a new study file and leave the previous H asset unchanged."""
    bpy.ops.wm.save_as_mainfile(filepath=str(ROOT / '01_Blender/CloudCottonBoundary.blend'))


def refine_local_boundary():
    """Place the core inside a real density boundary and carry a shape-derived 3D lighting normal grid."""
    body = bpy.data.objects['CB_OpaqueCore']
    original = body.data.copy()
    original.name = 'CB_OriginalHBackup'
    original.use_fake_user = True
    body.data = original.copy()
    body.data.name = 'CB_InsetOpaqueCore'
    for index, vertex in enumerate(body.data.vertices):
        vertex.co = original.vertices[index].co - original.vertices[index].normal * .11
    guide = bpy.data.objects['CB_DensityGuide']
    for index, vertex in enumerate(guide.data.vertices):
        vertex.co = original.vertices[index].co + original.vertices[index].normal * .22
    field = bpy.data.objects['CB_CottonVolume']
    density = next(item for item in field.modifiers if item.type == 'MESH_TO_VOLUME')
    density.voxel_size = .03
    displace = next(item for item in field.modifiers if item.type == 'VOLUME_DISPLACE')
    displace.strength = .22
    displace.texture.noise_scale = .12
    tree = bpy.data.node_groups.new('CB_ShapeBoundaryNormalField', 'GeometryNodeTree')
    tree.interface.new_socket(name='Geometry', in_out='INPUT', socket_type='NodeSocketGeometry')
    tree.interface.new_socket(name='Geometry', in_out='OUTPUT', socket_type='NodeSocketGeometry')
    incoming = node(tree, 'NodeGroupInput', 'Actual native volume with density', (-800, 400))
    shape = node(tree, 'GeometryNodeObjectInfo', 'Expanded density guide', (-1000, 0))
    shape.inputs['Object'].default_value = guide
    shape.transform_space = 'RELATIVE'
    sdf = node(tree, 'GeometryNodeMeshToSDFGrid', 'Continuous shape distance field', (-750, 0))
    sdf.inputs['Voxel Size'].default_value = .045
    sdf.inputs['Band Width'].default_value = 16
    tree.links.new(shape.outputs['Geometry'], sdf.inputs['Mesh'])
    gradient = node(tree, 'GeometryNodeGridGradient', 'Lighting follows local billow boundary', (-500, 0))
    tree.links.new(sdf.outputs[0], gradient.inputs[0])
    store = node(tree, 'GeometryNodeStoreNamedGrid', 'Normal grid travels with native density', (-200, 400))
    types = [item.identifier for item in store.bl_rna.properties['data_type'].enum_items]
    if 'VECTOR_FLOAT' not in types:
        raise RuntimeError('A floating-point vector grid is required; do not silently cast normals to scalar density.')
    store.data_type = 'VECTOR_FLOAT'
    store.inputs['Name'].default_value = 'cotton_normal'
    tree.links.new(incoming.outputs['Geometry'], store.inputs['Volume'])
    tree.links.new(gradient.outputs[0], store.inputs['Grid'])
    output = node(tree, 'NodeGroupOutput', 'Volume data material remains assigned', (100, 400))
    tree.links.new(store.outputs[0], output.inputs['Geometry'])
    modifier = field.modifiers.new('Shape derived boundary lighting', 'NODES')
    modifier.node_group = tree
    material = bpy.data.materials['CB_CottonDensity']
    tree = material.node_tree
    gradient = node(tree, 'ShaderNodeAttribute', 'Sample genuine 3D boundary normal field', (-1150, 1200))
    gradient.attribute_name = 'cotton_normal'
    normal = node(tree, 'ShaderNodeVectorMath', 'Normalize sampled billow normal', (-900, 1200))
    normal.operation = 'NORMALIZE'
    tree.links.new(gradient.outputs['Vector'], normal.inputs[0])
    macro = next(item for item in tree.nodes if item.label == 'Low-frequency art light normal')
    mix = node(tree, 'ShaderNodeMix', 'Local and broad lighting agree with H body', (-600, 1200))
    mix.data_type = 'VECTOR'
    mix.inputs[0].default_value = .42
    tree.links.new(normal.outputs[0], mix.inputs[4])
    tree.links.new(macro.outputs[0], mix.inputs[5])
    normalized = node(tree, 'ShaderNodeVectorMath', 'Normalized boundary blend', (-350, 1200))
    normalized.operation = 'NORMALIZE'
    tree.links.new(mix.outputs[1], normalized.inputs[0])
    dot = next(item for item in tree.nodes if item.label == 'Same direction as H art light')
    tree.links.new(normalized.outputs[0], dot.inputs[0])
    tree.nodes['CB_OpticalDensity'].inputs[1].default_value = 12
    tree.nodes['CB_ArtFill'].inputs[1].default_value = .92
    write_json('04_Validation/P3_boundary_contract.json', {
        'opaque_core_inset': .11, 'density_guide_expansion': .22, 'density_voxel_size': .03,
        '3d_density_turbulence': .22, 'normal_grid': 'cotton_normal, local SDF gradient .045m voxels',
        'material_assignment': 'Actual Volume data.materials; no Set Material-on-mesh volume assumption',
        'scope': 'Explicitly changed boundary representation, not a same-geometry material-only claim.'})


def coherent_cotton_profile():
    """Correct normal-grid typing and use short independent XYZ density turbulence with an opaque inner core."""
    original = bpy.data.meshes['CB_OriginalHBackup']
    body = bpy.data.objects['CB_OpaqueCore']
    guide = bpy.data.objects['CB_DensityGuide']
    for index, vertex in enumerate(body.data.vertices):
        vertex.co = original.vertices[index].co - original.vertices[index].normal * .12
    for index, vertex in enumerate(guide.data.vertices):
        vertex.co = original.vertices[index].co + original.vertices[index].normal * .025
    field = bpy.data.objects['CB_CottonVolume']
    density = next(item for item in field.modifiers if item.type == 'MESH_TO_VOLUME')
    density.voxel_size = .02
    displacement = next(item for item in field.modifiers if item.type == 'VOLUME_DISPLACE')
    displacement.strength = .12
    displacement.texture.noise_scale = .09
    colors = [item.identifier for item in displacement.texture.bl_rna.properties['cloud_type'].enum_items]
    if 'COLOR' not in colors:
        raise RuntimeError('Independent XYZ displacement requires a color texture.')
    displacement.texture.cloud_type = 'COLOR'
    displacement.texture_sample_radius = .18
    group = bpy.data.node_groups['CB_ShapeBoundaryNormalField']
    store = next(item for item in group.nodes if item.type == 'STORE_NAMED_GRID')
    store.data_type = 'VECTOR_FLOAT'
    gradient = next(item for item in group.nodes if item.bl_idname == 'GeometryNodeGridGradient')
    group.links.new(gradient.outputs[0], store.inputs['Grid'])
    material = bpy.data.materials['CB_CottonDensity']
    tree = material.node_tree
    volume = next(item for item in tree.nodes if item.type == 'PRINCIPLED_VOLUME')
    volume.inputs['Color'].default_value = (0, 0, 0, 1)
    tree.nodes['CB_OpticalDensity'].inputs[1].default_value = 12
    tree.nodes['CB_ArtFill'].inputs[1].default_value = .95
    noise = next(item for item in tree.nodes if item.label == 'Continuous cotton density, not isolated leaf stamps')
    noise.inputs['Scale'].default_value = 30
    modulation = next(item for item in tree.nodes if item.label == 'Cotton density modulation')
    modulation.inputs[1].default_value = 1.8
    modulation.inputs[2].default_value = -.25
    modulation.use_clamp = True
    clumps = scalar(tree, 'POWER', modulation.outputs[0], 2, 'Coherent short cotton clumps, never blade geometry', (-1100, -450))
    target = next(item for item in tree.nodes if item.label == 'Preserve spatial density boundary')
    tree.links.new(clumps, target.inputs[1])
    scene = bpy.data.scenes['CB_BoundaryStudy']
    configure_volume_samples(scene, 192)
    scene['core_inset'] = .12
    scene['guide_expansion'] = .025
    write_json('04_Validation/P6_contract.json', {
        'density_grid': 'FLOAT', 'cotton_normal_grid': 'VECTOR_FLOAT (runtime enum verified)',
        'previous_probe_issue': 'P3-P5 accidentally left Store Named Grid at FLOAT when VECTOR identifier was unavailable. Those are failed comparisons, not valid normal-field proofs.',
        'xyz_turbulence': 'COLOR clouds, independent channels; previous GRAYSCALE was diagonal displacement',
        'core_inset': .12, 'guide_expansion': .025, 'voxel_size': .02,
        'turbulence_strength': .12, 'noise_scale': .09, 'density_noise_scale': 30,
        'optical_density_gain': 12, 'art_fill_per_density': .95, 'physical_scattering': False,
        'scope': '3D optical extinction and density emission; no post blur, no planes, no full-body alpha surface.'})


def alpha_controls():
    """Measure actual optical opacity against the original opaque silhouette, independently of sky color."""
    scene = bpy.data.scenes['CB_BoundaryStudy']
    body = bpy.data.objects['CB_OpaqueCore']
    current = body.data
    scene.render.film_transparent = True
    render('P6_Alpha_Front')
    body.data = bpy.data.meshes['CB_OriginalHBackup']
    render('H_Alpha_Front', volume=False)
    body.data = current
    scene.render.film_transparent = False
    render('P6_Quality_Edge', target=(-.7, 0, 8), scale=4.8)
    configure_volume_samples(scene, 256)
    render('P6_Quality384_Edge', target=(-.7, 0, 8), scale=4.8)
    configure_volume_samples(scene, 192)
    render('P6_Cotton_Front')
    save()


def unified_density_profile():
    """Replace shell-over-core rendering with one opaque-to-transparent SDF-sculpted 3D density field."""
    original = bpy.data.meshes['CB_OriginalHBackup']
    guide = bpy.data.objects['CB_DensityGuide']
    for index, vertex in enumerate(guide.data.vertices):
        vertex.co = original.vertices[index].co
    field = bpy.data.objects['CB_CottonVolume']
    displacement = next(item for item in field.modifiers if item.type == 'VOLUME_DISPLACE')
    displacement.show_render = False
    displacement.show_viewport = False
    group = bpy.data.node_groups['CB_ShapeBoundaryNormalField']
    sdf = next(item for item in group.nodes if item.bl_idname == 'GeometryNodeMeshToSDFGrid')
    sdf.inputs['Voxel Size'].default_value = .025
    sdf.inputs['Band Width'].default_value = 24
    normal_store = next(item for item in group.nodes if item.type == 'STORE_NAMED_GRID')
    store = node(group, 'GeometryNodeStoreNamedGrid', 'Signed distance for one continuous optical body', (100, 650))
    store.data_type = 'FLOAT'
    store.inputs['Name'].default_value = 'cotton_sdf'
    group.links.new(normal_store.outputs[0], store.inputs['Volume'])
    group.links.new(sdf.outputs[0], store.inputs['Grid'])
    output = next(item for item in group.nodes if item.type == 'GROUP_OUTPUT')
    group.links.new(store.outputs[0], output.inputs['Geometry'])
    material = bpy.data.materials['CB_CottonDensity']
    tree = material.node_tree
    coordinates = next(item for item in tree.nodes if item.type == 'TEX_COORD')
    distance = node(tree, 'ShaderNodeAttribute', 'Signed distance, not a displaced mesh coat', (-1800, -1000))
    distance.attribute_name = 'cotton_sdf'
    coarse = node(tree, 'ShaderNodeTexNoise', 'Short cohesive cotton tufts in optical shape', (-1800, -1350))
    coarse.inputs['Scale'].default_value = 18
    coarse.inputs['Detail'].default_value = 2
    coarse.inputs['Roughness'].default_value = .6
    tree.links.new(coordinates.outputs['Object'], coarse.inputs['Vector'])
    tufts = scalar(tree, 'SUBTRACT', coarse.outputs['Fac'], .5, 'Centered tuft field', (-1550, -1300))
    tufts = scalar(tree, 'MULTIPLY', tufts, .16, 'Short density boundary displacement, not hair', (-1300, -1300))
    fine = node(tree, 'ShaderNodeTexNoise', 'Small tuft-tip breakup', (-1800, -1650))
    fine.inputs['Scale'].default_value = 57
    fine.inputs['Detail'].default_value = 1
    tree.links.new(coordinates.outputs['Object'], fine.inputs['Vector'])
    tips = scalar(tree, 'SUBTRACT', fine.outputs['Fac'], .5, 'Centered tiny tuft tips', (-1550, -1650))
    tips = scalar(tree, 'MULTIPLY', tips, .035, 'Bound fine breakup length', (-1300, -1650))
    shape = scalar(tree, 'ADD', distance.outputs['Fac'], tufts, 'Tufted signed optical boundary', (-1000, -1100))
    shape = scalar(tree, 'ADD', shape, tips, 'Single micro-structured density boundary', (-750, -1100))
    inside = scalar(tree, 'MULTIPLY', shape, -1, 'Positive inside the optical cloud', (-500, -1100))
    envelope = node(tree, 'ShaderNodeMapRange', 'Short smooth fade into high-density interior', (-250, -1100))
    choices = [item.identifier for item in envelope.bl_rna.properties['interpolation_type'].enum_items]
    if 'SMOOTHERSTEP' in choices:
        envelope.interpolation_type = 'SMOOTHERSTEP'
    envelope.inputs['From Min'].default_value = -.018
    envelope.inputs['From Max'].default_value = .055
    envelope.inputs['To Min'].default_value = 0
    envelope.inputs['To Max'].default_value = 1
    tree.links.new(inside, envelope.inputs['Value'])
    envelope.name = 'CB_OpticalEnvelope'
    density = scalar(tree, 'MULTIPLY', envelope.outputs[0], 48, 'One dense cloud, no hard core surface', (0, -1100))
    density.node.name = 'CB_UnifiedDensity'
    volume = next(item for item in tree.nodes if item.type == 'PRINCIPLED_VOLUME')
    tree.links.new(density, volume.inputs['Density'])
    fill_gate = scalar(tree, 'POWER', envelope.outputs[0], .60, 'Suppress luminous low-density fog tails', (0, -1450))
    emission = scalar(tree, 'MULTIPLY', density, fill_gate, 'Dense paint fades with optical envelope', (230, -1250))
    emission = scalar(tree, 'MULTIPLY', emission, .95, 'Bound volume art radiance', (450, -1250))
    tree.links.new(emission, volume.inputs['Emission Strength'])
    ramp = next(item for item in tree.nodes if item.label == 'Cream crowns and violet boundary shadow')
    light = next(item for item in tree.nodes if item.label == 'Wrapped boundary lighting')
    paint = scalar(tree, 'SUBTRACT', coarse.outputs['Fac'], .5, 'Quiet optical paint grain', (-450, -1900))
    paint = scalar(tree, 'MULTIPLY', paint, .07, 'Paint remains color, not a solid bump', (-200, -1900))
    light_value = scalar(tree, 'ADD', light.outputs[0], paint, 'Continuous painted volume lighting', (50, -1900))
    tree.links.new(light_value, ramp.inputs['Fac'])
    scene = bpy.data.scenes['CB_BoundaryStudy']
    configure_volume_samples(scene, 256)
    scene['representation'] = 'P7 unified SDF-sculpted density, no opaque mesh and no displaced halo layer'
    bpy.data.objects['CB_OpaqueCore'].hide_render = True
    write_json('04_Validation/P7_contract.json', {
        'representation': 'Single density field only; guide mesh is hidden and not the visible surface.',
        'grids': {'cotton_sdf': 'FLOAT signed distance', 'cotton_normal': 'VECTOR_FLOAT gradient', 'density': 'native extent/reference, NOT final shader density'},
        'visible_density': 'smootherstep(-.018,.055, -(cotton_sdf + centeredNoise18*.16 + centeredNoise57*.035))*48',
        'emission': 'density * envelope^.60 * .95 * artPalette(normal/macro blend)',
        'surfaces': 0, 'cards': 0, 'hair': 0, 'post_blur': False,
        'porting_limit': 'Final density is evaluated in the Blender volume shader; exporting only the native density grid would NOT reproduce it.'})


def tight_volume_range():
    """Allocate depth samples around the actual cloud instead of wasting them on empty sky."""
    scene = bpy.context.scene
    camera_inverse = scene.camera.matrix_world.inverted()
    mesh = bpy.data.meshes['CB_OriginalHBackup']
    minima = [min(vertex.co[axis] for vertex in mesh.vertices) - .8 for axis in range(3)]
    maxima = [max(vertex.co[axis] for vertex in mesh.vertices) + .8 for axis in range(3)]
    depths = []
    for x in [minima[0], maxima[0]]:
        for y in [minima[1], maxima[1]]:
            for z in [minima[2], maxima[2]]:
                depths.append(-(camera_inverse @ Vector((x, y, z))).z)
    scene.eevee.volumetric_start = max(.1, min(depths) - .3)
    scene.eevee.volumetric_end = max(depths) + .3
