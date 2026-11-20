"""Keep hybrid optical volume and curved paint dabs synchronized to the same baked sunlight preset."""

import bpy
from mathutils import Vector

SUNS=[(-.72,-.05,.69),(.72,-.05,.69),(-.25,-.85,.46)]


def apply_sun_preset(index=0):
    """Switch all hybrid materials together; arbitrary light directions require a fresh visibility bake."""
    if index not in [0,1,2]:raise ValueError('Only three sunlight directions were baked.')
    scene=bpy.context.scene
    direction=Vector(SUNS[index]).normalized()
    for obj in scene.objects:
        if obj.type=='LIGHT' and obj.data.type=='SUN' and obj.data.energy>1:
            obj.rotation_euler=(-direction).to_track_quat('-Z','Y').to_euler()
        if obj.type not in ['MESH','VOLUME']:continue
        for material in obj.data.materials:
            tree=material.node_tree
            for socket,value in zip(tree.nodes['Editable sun direction; cache preset must correspond'].inputs,direction):
                socket.default_value=value
            selected=tree.nodes['Selected sunlight visibility']
            for link in list(selected.inputs[0].links):tree.links.remove(link)
            tree.links.new(tree.nodes['Cache channels Sun0 Sun1 Sun2'].outputs[index],selected.inputs[0])
    scene['sun_preset']=index
    bpy.context.view_layer.update()


if __name__=='__main__':
    apply_sun_preset(0)
