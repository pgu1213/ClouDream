"""Package a separately editable asset and numerical Blender evidence through MCP."""

import bpy
import bmesh
import hashlib
import json
from pathlib import Path

BASE = Path('D:/Dev/ClouDream/Tools/GeminiReview/build_cloud_shader_study.py')
exec(compile(BASE.read_text(encoding='utf-8'), str(BASE), 'exec'))


def clean_failed_volume():
    """Restore the documented E experiment after probes and keep it hidden and unselected."""
    field = bpy.data.objects.get('CF_DensityField')
    if field:
        bpy.data.objects.remove(field, do_unlink=True)
    group = bpy.data.node_groups.get('CF_FrozenShapeToDensity')
    if group:
        bpy.data.node_groups.remove(group)
    material = bpy.data.materials.get('CF_E_PaintedVolume')
    if material:
        bpy.data.materials.remove(material, do_unlink=True)
    material = volume_material('E_PaintedVolume', grid=True, painted=True)
    field = make_field_volume(bpy.data.objects['CF_FrozenBody'], material,
                              bpy.data.scenes['CF_ShaderComparison'])
    field.hide_render = True
    field.hide_set(True)
    write_json('04_Validation/volume_experiment_status.json', {
        'C': 'Rendered but underlit/low contrast; Gemini marked technical incomplete control, not selected.',
        'E': 'Density/gradient geometry nodes created with finite bounds but no visible volume render; not evaluated or selected.',
        'E_probes': ['Volume Info versus Attribute density', 'Mesh to Volume versus Store Named Grid',
                     'Carrier material slot', 'Transparent source versus hidden source',
                     'Mesh carrier Group Input versus Object Info', 'Constant density/emission'],
        'resolution': 'Unresolved in this runtime. Restored original experiment graph, hidden in comparison scene; absent from final asset scene.',
        'claim_limit': 'Not a finding that volume rendering is unsuitable, and not a replica of vendor volume shader.'})


def live_asset(material_name):
    """Copy the original editable shape generator without modifying R5's scene or source data."""
    original = bpy.data.scenes['CPStudy_Review']
    comparison = bpy.data.scenes['CF_ShaderComparison']
    source = bpy.data.objects['CPStudy_Cloud']
    scene = bpy.data.scenes.new('CF_FinalAsset')
    scene.world = comparison.world.copy()
    scene.render.engine = comparison.render.engine
    scene.render.resolution_x = 1280
    scene.render.resolution_y = 1024
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = 'PNG'
    scene.view_settings.view_transform = comparison.view_settings.view_transform
    scene.view_settings.exposure = 0
    scene.view_settings.gamma = 1
    scene.eevee.taa_render_samples = 128
    scene.frame_start = original.frame_start
    scene.frame_end = original.frame_end
    asset = source.copy()
    asset.data = source.data.copy()
    asset.name = 'CF_Cloud_Editable'
    scene.collection.objects.link(asset)
    modifier = next(item for item in asset.modifiers if item.type == 'NODES')
    modifier.node_group = modifier.node_group.copy()
    modifier.node_group.name = 'CF_EditableShapeToCloud'
    group = modifier.node_group
    assignments = [item for item in group.nodes if item.type == 'SET_MATERIAL']
    for assignment in assignments:
        assignment.inputs['Material'].default_value = bpy.data.materials[material_name]
    asset.data.materials.clear()
    asset.data.materials.append(bpy.data.materials[material_name])
    asset['editing_help'] = 'Live original 19-lobe source + GN union retained. Shape keys Tower_Growth / Wind_Lean / Spread. The copied generator Set Material node selects the paint material. No runtime interface surgery. Independently authored, not vendor code.'
    asset['selected_material'] = material_name
    for obj in comparison.objects:
        if obj.type in {'CAMERA', 'LIGHT'}:
            duplicate = obj.copy()
            duplicate.data = obj.data.copy()
            duplicate.name = obj.name + '_Final'
            scene.collection.objects.link(duplicate)
            if duplicate.type == 'CAMERA':
                scene.camera = duplicate
    bpy.context.window.scene = scene
    scene.frame_set(1)
    for obj in scene.objects:
        obj.select_set(False)
    asset.select_set(True)
    bpy.context.view_layer.objects.active = asset
    scene['selection_scope'] = 'Shader enhancement on unchanged R5 shape. Separate editable copy; no Unity import.'
    validate_live(scene, asset, 'Final_Frame1')
    return scene, asset


def validate_live(scene, asset, label):
    """Measure topology and normal validity, without treating numbers as visual acceptance."""
    graph = bpy.context.evaluated_depsgraph_get()
    evaluated = asset.evaluated_get(graph)
    mesh = evaluated.to_mesh()
    mesh.calc_loop_triangles()
    bm = bmesh.new()
    bm.from_mesh(mesh)
    boundary = sum(edge.is_boundary for edge in bm.edges)
    nonmanifold = sum(not edge.is_manifold for edge in bm.edges)
    remaining = set(bm.verts)
    components = 0
    while remaining:
        components += 1
        pending = [remaining.pop()]
        while pending:
            current = pending.pop()
            for edge in current.link_edges:
                other = edge.other_vert(current)
                if other in remaining:
                    remaining.remove(other)
                    pending.append(other)
    import math
    finite = all(math.isfinite(value) for vertex in mesh.vertices for value in (*vertex.co, *vertex.normal))
    digest = geometry_hash(mesh)
    data = {'scene': scene.name, 'frame': scene.frame_current, 'vertices': len(mesh.vertices),
            'triangles': len(mesh.loop_triangles), 'geometry_sha256': digest,
            'matches_frozen_frame1': digest == bpy.data.scenes['CF_ShaderComparison']['frozen_mesh_hash'],
            'connected_components': components, 'boundary_edges': boundary, 'nonmanifold_edges': nonmanifold,
            'positions_normals_finite': finite, 'source_vertices': len(asset.data.vertices),
            'selected_material': asset.get('selected_material'),
            'actual_generator_materials': [item.inputs['Material'].default_value.name for item in
                next(item for item in asset.modifiers if item.type == 'NODES').node_group.nodes if item.type == 'SET_MATERIAL'],
            'shape_keys': {key.name: key.value for key in asset.data.shape_keys.key_blocks},
            'render_resolution': [scene.render.resolution_x, scene.render.resolution_y, scene.render.resolution_percentage],
            'camera_location': list(scene.camera.location), 'camera_ortho_scale': scene.camera.data.ortho_scale,
            'engine': scene.render.engine, 'samples': scene.eevee.taa_render_samples}
    write_json('04_Validation/' + label + '.json', data)
    bm.free()
    evaluated.to_mesh_clear()
    print('VALIDATED', data)
    return data


def final_render(scene, asset, label, frame=1, direction=(0, -1, .18), scale=14.2, target=(0, 0, 4.2)):
    """Render the editable asset in the same registered camera conditions."""
    bpy.context.window.scene = scene
    scene.frame_set(frame)
    camera = scene.camera
    target = Vector(target)
    camera.location = target + Vector(direction).normalized() * 26
    camera.rotation_euler = (target - camera.location).to_track_quat('-Z', 'Y').to_euler()
    camera.data.ortho_scale = scale
    scene.render.filepath = str(ROOT / '02_Renders' / (label + '.png'))
    bpy.ops.render.render(write_still=True)
    validate_live(scene, asset, label)


def save_final(scene):
    """Make the chosen editable asset the opening scene and save the separate native study."""
    bpy.context.window.scene = scene
    scene.frame_set(1)
    bpy.ops.wm.save_as_mainfile(filepath=str(ROOT / '01_Blender/Cloud_ShaderStudy.blend'))
    print('FINAL SAVED', bpy.data.filepath, scene.name)
