"""Save a real Blender authoring project and neutral geometry/wire inspection sheets."""
import bpy
import math
from pathlib import Path
from mathutils import Vector

ROOT=Path('D:/AI/Codex/CloudContourDetail_2026-11-12/04_Blender')


def finish():
    """Render selected geometry separately from game shading, keeping rejected experiments hidden."""
    scene=bpy.data.scenes['CloudContourStudy']
    bpy.context.window.scene=scene
    for obj in scene.objects:
        selected=obj.name.startswith('Balanced_') and obj.name.endswith('_LOD0')
        obj.hide_render=not selected
        obj.hide_set(not selected)
    material=bpy.data.materials.new('Contour Geometry Preview')
    material.use_nodes=True
    node=next(n for n in material.node_tree.nodes if n.type=='BSDF_PRINCIPLED')
    node.inputs['Base Color'].default_value=(.64,.73,.87,1)
    node.inputs['Roughness'].default_value=1
    for obj in scene.objects:
        if obj.type=='MESH' and obj.name.startswith('Balanced_'):
            obj.data.materials.clear()
            obj.data.materials.append(material)
    world=bpy.data.worlds.new('Contour Preview World')
    world.use_nodes=True
    background=next(n for n in world.node_tree.nodes if n.type=='BACKGROUND')
    background.inputs['Color'].default_value=(.16,.20,.27,1)
    background.inputs['Strength'].default_value=.7
    scene.world=world
    sun_type=next(i.identifier for i in bpy.types.Light.bl_rna.properties['type'].enum_items if i.identifier=='SUN')
    light=bpy.data.lights.new('Contour Preview Sun',sun_type)
    light.energy=3
    sun=bpy.data.objects.new('Contour Preview Sun',light)
    scene.collection.objects.link(sun)
    sun.rotation_euler=(.55,-.6,-.8)
    camera=bpy.data.cameras.new('Contour Preview Camera')
    camera.type=next(i.identifier for i in camera.bl_rna.properties['type'].enum_items if i.identifier=='ORTHO')
    camera.ortho_scale=38
    obj=bpy.data.objects.new('Contour Preview Camera',camera)
    scene.collection.objects.link(obj)
    obj.location=(13,-26,14)
    obj.rotation_euler=(Vector((13,0,.5))-obj.location).to_track_quat('-Z','Y').to_euler()
    scene.camera=obj
    scene.render.resolution_x=1400
    scene.render.resolution_y=700
    scene.render.resolution_percentage=100
    scene.render.image_settings.file_format=next(i.identifier for i in scene.render.image_settings.bl_rna.properties['file_format'].enum_items if i.identifier=='PNG')
    ROOT.mkdir(parents=True,exist_ok=True)
    scene.render.filepath=str(ROOT/'Geometry_Balanced.png')
    bpy.ops.render.render(write_still=True)
    wire=material.node_tree.nodes.new('ShaderNodeWireframe')
    wire.use_pixel_size=True
    wire.inputs['Size'].default_value=1
    mix=material.node_tree.nodes.new('ShaderNodeMixRGB')
    mix.inputs[1].default_value=(.64,.73,.87,1)
    mix.inputs[2].default_value=(.025,.045,.08,1)
    material.node_tree.links.new(wire.outputs['Fac'],mix.inputs[0])
    material.node_tree.links.new(mix.outputs[0],node.inputs['Base Color'])
    scene.render.filepath=str(ROOT/'Wire_Balanced.png')
    bpy.ops.render.render(write_still=True)
    for mesh in list(bpy.data.meshes):
        if mesh.users==0 and ('Balanced_' in mesh.name or 'Dense_' in mesh.name):
            bpy.data.meshes.remove(mesh)
    bpy.ops.wm.save_as_mainfile(filepath=str(ROOT/'CloudContour_Study.blend'))
    print('BLENDER_CONTOUR_SAVED',flush=True)
