"""Render a fresh perspective reference through Blender MCP without changing the delivered library."""

import bpy
import json
import math
from pathlib import Path


def render():
    """Copy the source scene/camera/compositor and match the Unity perspective field of view."""
    bpy.ops.wm.save_as_mainfile(filepath='D:/Dev/ClouDream/.utmp/CloudUnityReference.blend')
    source = bpy.data.scenes['Medium_M01']
    scene = source.copy()
    scene.name = 'UnityTransfer_PerspectiveReference'
    camera = source.camera.copy()
    camera.data = source.camera.data.copy()
    scene.collection.objects.link(camera)
    scene.camera = camera
    scene.compositing_node_group = source.compositing_node_group.copy()
    for node in scene.compositing_node_group.nodes:
        if node.type == 'R_LAYERS':
            node.scene = scene
    camera.data.type = 'PERSP'
    camera.data.sensor_fit = 'HORIZONTAL'
    camera.data.sensor_width = 36
    camera.data.lens = 36 * 26 / 14.2
    for window in bpy.context.window_manager.windows:
        window.scene = scene
    root = Path('D:/AI/Codex/CloudUnityTransfer_2026-11-11')
    scene.render.filepath = str(root / '01_Reference/Blender_M01_Perspective_L0.png')
    bpy.ops.render.render(write_still=True, scene=scene.name)
    evidence = dict(camera=list(camera.location), lens=camera.data.lens, sensor_width=36,
                    horizontal_fov_degrees=math.degrees(camera.data.angle_x),
                    vertical_fov_expected=math.degrees(2 * math.atan((14.2 / (1024 / 820)) / (2 * 26))),
                    resolution=[scene.render.resolution_x, scene.render.resolution_y])
    (root / '05_Validation/perspective_reference.json').write_text(json.dumps(evidence, indent=2))
    print('BLENDER_PERSPECTIVE_REFERENCE_RENDERED', camera.data.lens)


render()
