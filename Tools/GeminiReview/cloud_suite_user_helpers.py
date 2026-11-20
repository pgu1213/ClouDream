"""Shared scene, cached-light and physically consistent size controls for the cloud library."""

import bpy
import json
from mathutils import Vector


def select_cloud(identifier='S01'):
    """Select any library cloud by data identifier, independent of category or scene name."""
    scene = next(scene for scene in bpy.data.scenes if scene.get('cloud_id') == identifier and not scene.get('display_only'))
    for window in bpy.context.window_manager.windows:
        window.scene = scene
    return scene


def set_sun_preset(index=0):
    """Switch actual sunlight and both matching per-mesh visibility fields as one operation."""
    scene = bpy.context.scene
    validate_placement(scene)
    directions = json.loads(scene['sun_directions_json'])
    if index < 0 or index >= len(directions):
        raise ValueError('This direction was not baked; regenerate visibility for a new sun vector')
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
        source = tree.nodes['Additional arbitrary-direction visibility bake'].outputs['Fac']
        if index < 3:
            source = tree.nodes['Cache channels Sun0 Sun1 Sun2'].outputs[index]
        tree.links.new(source, selected.inputs[0])
    scene['sun_preset'] = index
    bpy.context.view_layer.update()


def validate_placement(scene):
    """Reject stale post-bake rotation or untracked scaling rather than displaying mismatched cached shadows."""
    bpy.context.view_layer.update()
    expected = scene['world_scale']
    for obj in scene.objects:
        if obj.type != 'VOLUME':
            continue
        # Excluded view-layer objects can have stale matrix_world. Read authored transforms instead.
        scales = [obj.scale[axis] * obj.delta_scale[axis] for axis in range(3)]
        current = obj
        while current is not None:
            if current.rotation_euler.to_quaternion().angle > .00001:
                raise ValueError('Post-bake rotation requires a new geometry/light bake')
            if current is not obj:
                for axis in range(3):
                    scales[axis] *= current.scale[axis] * current.delta_scale[axis]
            current = current.parent
        if max(abs(value - expected) for value in scales) > max(expected * .00001, .00001):
            raise ValueError('Use resize_cloud for uniform physical scale; nonuniform scale requires a fresh bake')


def resize_cloud(longest_extent_m):
    """Keep normalized appearance while changing physical scale, including WORLD density and camera sampling."""
    if longest_extent_m <= 0:
        raise ValueError('Cloud size must be positive')
    scene = bpy.context.scene
    validate_placement(scene)
    old_scale = scene['world_scale']
    scale = longest_extent_m / 10.
    ratio = scale / old_scale
    for obj in scene.objects:
        if obj.type != 'VOLUME':
            continue
        obj.scale = (scale, scale, scale)
        obj.data.render.space = 'WORLD'
        obj.data.materials[0].node_tree.nodes['Inverse world-scale optical compensation'].inputs[1].default_value = 1 / scale
    scene.camera.location *= ratio
    scene.camera.data.ortho_scale *= ratio
    scene.camera.data.clip_start *= ratio
    scene.camera.data.clip_end *= ratio
    scene.eevee.volumetric_start *= ratio
    scene.eevee.volumetric_end *= ratio
    scene['world_scale'] = scale
    scene['world_extent_m'] = longest_extent_m
    bpy.context.view_layer.update()
