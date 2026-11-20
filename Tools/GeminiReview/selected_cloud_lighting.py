"""Switch the selected native volume between the three actually baked sunlight directions."""

import bpy
from mathutils import Vector

SUNS = [(-.72,-.05,.69),(.72,-.05,.69),(-.25,-.85,.46)]


def apply_sun_preset(index=0):
    """Keep scene light, art direction, and matching cached visibility channel synchronized."""
    if index not in [0,1,2]:
        raise ValueError('Only three directions were baked; other directions require a new density-path bake.')
    scene = bpy.context.scene
    direction = Vector(SUNS[index]).normalized()
    for obj in scene.objects:
        if obj.type=='LIGHT' and obj.data.type=='SUN' and obj.data.energy>1:
            obj.rotation_euler = (-direction).to_track_quat('-Z','Y').to_euler()
    volume = next(obj for obj in scene.objects if obj.type=='VOLUME')
    tree = volume.data.materials[0].node_tree
    sun = tree.nodes['Editable sun direction; cache preset must correspond']
    for socket, value in zip(sun.inputs, direction):
        socket.default_value = value
    selected = tree.nodes['Selected sunlight visibility']
    channels = tree.nodes['Cache channels Sun0 Sun1 Sun2']
    for link in list(selected.inputs[0].links):
        tree.links.remove(link)
    tree.links.new(channels.outputs[index], selected.inputs[0])
    scene['sun_preset'] = index
    bpy.context.view_layer.update()


if __name__=='__main__':
    apply_sun_preset(0)
