"""Author native C-only volumes with art tone mapping after optical integration."""

import bpy
import numpy as np
import openvdb as vdb
import json
import math
from pathlib import Path
from mathutils import Vector

ROOT=Path('D:/AI/Codex/CloudC_DeferredPaint_2026-11-07')
PRIOR=Path('D:/AI/Codex/CloudMethodTournament_2026-11-07')
METHODS=['C_Deferred','C_DryBrush','C_SoftBrush','C_ToneBlocks']
SUNS=[(-.72,-.05,.69),(.72,-.05,.69),(-.25,-.85,.46)]
BASE_PALETTE=[(.08,(.045,.075,.18,1)),(.42,(.115,.19,.41,1)),(.57,(.28,.34,.54,1)),(.70,(.98,.82,.60,1))]


def write(name,value):
    """Record implementation facts separately from visual interpretations."""
    (ROOT/name).write_text(json.dumps(value,ensure_ascii=False,indent=2),encoding='utf-8')


def clone_scene(name):
    """Keep the previous native C scene untouched and copy all editable object data."""
    source=bpy.data.scenes['Cloud_Selected']
    scene=source.copy()
    scene.name=name
    scene.use_fake_user=True
    for obj in list(scene.objects):
        scene.collection.objects.unlink(obj)
        duplicate=obj.copy()
        duplicate.data=obj.data.copy()
        scene.collection.objects.link(duplicate)
        if obj==source.camera:scene.camera=duplicate
    scene.world=source.world.copy()
    scene.compositing_node_group=None
    return scene


def math_node(tree,name,operation,a,b=0):
    """Build labelled compositor scalar operations from sockets or fixed numeric inputs."""
    node=tree.nodes.new('ShaderNodeMath')
    node.name=name
    node.label=name
    node.operation=operation
    for index,value in enumerate([a,b]):
        if hasattr(value,'node'):tree.links.new(value,node.inputs[index])
        else:node.inputs[index].default_value=value
    return node.outputs[0]


def mix_node(tree,name,operation,left,right):
    """Compute explicit scene-linear RGB products/sums without ambiguous premultiplication conversion."""
    node=tree.nodes.new('ShaderNodeMix')
    node.name=name
    node.label=name
    node.data_type='RGBA'
    node.blend_type=operation
    node.clamp_result=False
    node.inputs[0].default_value=1
    color_inputs=[next(socket for socket in node.inputs if socket.name==name and socket.type=='RGBA') for name in ['A','B']]
    for socket,value in zip(color_inputs,[left,right]):
        if hasattr(value,'node'):tree.links.new(value,socket)
        else:socket.default_value=value
    return next(socket for socket in node.outputs if socket.type=='RGBA')


def set_palette(node,stops):
    """Set linear palette transitions explicitly; no implicit nearest-color quantization."""
    ramp=node.color_ramp
    while len(ramp.elements)>1:ramp.elements.remove(ramp.elements[-1])
    for index,(position,color) in enumerate(stops):
        element=ramp.elements[0]
        if index:element=ramp.elements.new(position)
        element.position=position
        element.color=color
    ramp.interpolation='LINEAR'


def compositor(scene,strength=0,blocks=False,proxy_layer=None,stamp_source='cp_dry'):
    """Apply a nonlinear palette after the optical moment integral, preserving raw coverage and energy separately."""
    tree=bpy.data.node_groups.new(scene.name+'_DeferredPalette','CompositorNodeTree')
    tree.interface.new_socket(name='Image',in_out='OUTPUT',socket_type='NodeSocketColor')
    layers=tree.nodes.new('CompositorNodeRLayers')
    layers.scene=scene
    layers.layer=scene.view_layers[0].name
    separate=tree.nodes.new('CompositorNodeSeparateColor')
    separate.mode='RGB'
    tree.links.new(layers.outputs['Image'],separate.inputs['Image'])
    carrier=separate.outputs['Blue']
    denominator=math_node(tree,'Safe optical energy denominator','MAXIMUM',carrier,1e-5)
    illumination=math_node(tree,'Normalize integrated illumination R over B','DIVIDE',separate.outputs['Red'],denominator)
    brush=math_node(tree,'Normalize integrated brush G over B','DIVIDE',separate.outputs['Green'],denominator)
    if proxy_layer:
        proxy=tree.nodes.new('CompositorNodeRLayers')
        proxy.name='Separate broad lighting proxy; never contributes output opacity'
        proxy.scene=scene
        proxy.layer=proxy_layer
        components=tree.nodes.new('CompositorNodeSeparateColor')
        components.mode='RGB'
        tree.links.new(proxy.outputs['Image'],components.inputs['Image'])
        denominator_proxy=math_node(tree,'Safe proxy carrier','MAXIMUM',components.outputs['Blue'],1e-5)
        proxy_light=math_node(tree,'Broad proxy illumination','DIVIDE',components.outputs['Red'],denominator_proxy)
        proxy_brush=math_node(tree,'Broad proxy bitmap pigment','DIVIDE',components.outputs['Green'],denominator_proxy)
        confidence=tree.nodes.new('ShaderNodeMapRange')
        confidence.name='Fallback to native moments where proxy does not cover fine wisps'
        confidence.clamp=True
        confidence.inputs['From Min'].default_value=.01
        confidence.inputs['From Max'].default_value=.10
        tree.links.new(components.outputs['Blue'],confidence.inputs['Value'])
        inv=math_node(tree,'Native fallback fraction','SUBTRACT',1,confidence.outputs[0])
        illumination=math_node(tree,'Native-proxy lighting blend','ADD',
            math_node(tree,'Native edge illumination','MULTIPLY',illumination,inv),
            math_node(tree,'Proxy interior illumination','MULTIPLY',proxy_light,confidence.outputs[0]))
        brush=math_node(tree,'Native-proxy pigment blend','ADD',
            math_node(tree,'Native edge pigment','MULTIPLY',brush,inv),
            math_node(tree,'Proxy interior pigment','MULTIPLY',proxy_brush,confidence.outputs[0]))
    brush=math_node(tree,'Unpack signed brush','SUBTRACT',brush,.5)
    brush=math_node(tree,'Signed brush amplitude','MULTIPLY',brush,2*strength)
    distance=math_node(tree,'Distance from art terminator','ABSOLUTE',math_node(tree,'Terminator center','SUBTRACT',illumination,.61))
    gate=math_node(tree,'Restrict paint to light transition','SUBTRACT',1,math_node(tree,'Terminator support width','DIVIDE',distance,.30))
    gate=math_node(tree,'Bound paint support','MAXIMUM',gate,0)
    value=math_node(tree,'Illumination plus object-space pigment','ADD',illumination,math_node(tree,'Paint transition region only','MULTIPLY',brush,gate))
    color=tree.nodes.new('ShaderNodeValToRGB')
    color.name='Post-integration art palette'
    stops=BASE_PALETTE
    if blocks:
        stops=[(.08,(.045,.075,.18,1)),(.38,(.10,.17,.36,1)),(.46,(.14,.22,.43,1)),
               (.56,(.14,.22,.43,1)),(.61,(.31,.35,.53,1)),(.66,(.31,.35,.53,1)),
               (.73,(.98,.82,.60,1))]
    set_palette(color,stops)
    tree.links.new(value,color.inputs[0])
    cloud=mix_node(tree,'Apply measured optical energy, not assumed alpha gain','MULTIPLY',color.outputs['Color'],carrier)
    transmission=math_node(tree,'Native camera transmission','SUBTRACT',1,layers.outputs['Alpha'])
    background=list(scene.world.node_tree.nodes['Background'].inputs['Color'].default_value)
    sky=mix_node(tree,'Same original background through native transmission','MULTIPLY',background,transmission)
    combined=mix_node(tree,'Scene-linear optical composite','ADD',cloud,sky)
    output=tree.nodes.new('NodeGroupOutput')
    tree.links.new(combined,output.inputs['Image'])
    # Retain scalar/color node values in the file for manual inspection and future adjustment.
    scene.compositing_node_group=tree


def build_frequency_split(variants=None):
    """Keep fine optical coverage while using a separately rendered broad density solely for shading moments."""
    if variants is None:variants=[('C_FrequencySplit','cp_dry'),('C_FrequencySoft','cp_soft')]
    for name,stamp in variants:
        scene=clone_scene(name)
        scene.render.film_transparent=True
        fine=next(o for o in scene.objects if o.type=='VOLUME')
        fine.data.materials.clear()
        fine.data.materials.append(encoded_material(bpy.data.materials['MT_OpticalPaint']))
        fine_collection=bpy.data.collections.new(name+'_FineOpacity')
        proxy_collection=bpy.data.collections.new(name+'_BroadLighting')
        scene.collection.children.link(fine_collection)
        scene.collection.children.link(proxy_collection)
        scene.collection.objects.unlink(fine)
        fine_collection.objects.link(fine)
        proxy=fine.copy()
        proxy.data=fine.data.copy()
        proxy.name=name+'_ShadingProxy'
        proxy.data.filepath=str(ROOT/'07_Data/C_ProxyFields.vdb')
        proxy.data.materials.clear()
        proxy.data.materials.append(encoded_material(bpy.data.materials['MT_OpticalPaint'],stamp))
        proxy_collection.objects.link(proxy)
        scene.view_layers[0].name='CP_FineOpacity'
        lighting=scene.view_layers.new('CP_BroadLighting')
        for layer in scene.view_layers:
            layer.layer_collection.children[fine_collection.name].exclude=layer.name!='CP_FineOpacity'
            layer.layer_collection.children[proxy_collection.name].exclude=layer.name!='CP_BroadLighting'
        compositor(scene,.13,False,'CP_BroadLighting',stamp)
        scene['method']=name
        scene['density']='Fine density only controls output coverage; broad density supplies illumination moments only'
    write('04_Validation/frequency_split_contract.json',{'methods':['C_FrequencySplit','C_FrequencySoft'],
          'native_coverage':'Original .0165m density in isolated CP_FineOpacity viewlayer; Bfine and Alphafine used unchanged in final composite',
          'shading_proxy':'Previously rejected broad-density C R2 reused ONLY to compute Lbar/brush moments in excluded CP_BroadLighting viewlayer',
          'layer_isolation':'No fine/proxy physical overlap within a rendered layer; same scene/camera/lights, opposite collection excludes',
          'fallback':'Proxy coverage .01..10 confidence; use native moments in unsupported fine wisps',
          'cost':'Two EEVEE view layers per final frame; no game-runtime cost claim',
          'brushes':'Same two actual PNGs baked into3D fields; source of shading distinction is optical weight separation, not a screen blur'})
    print('FREQUENCY_SEPARATED_C_BUILT',flush=True)


def install_proxy_fields():
    """Pair broad optical weights with their matching style/visibility grids and actual bitmap pigment fields."""
    source=str(PRIOR/'08_Data/MT_OpticalFields_R2.vdb')
    grids=[vdb.read(source,name) for name in ['density','mt_normal','mt_brush','mt_visibility']]
    fields=np.load(ROOT/'07_Data/bitmap_fields.npz')
    for name,key in [('cp_dry','dry'),('cp_soft','soft')]:
        grid=vdb.FloatGrid(background=0)
        grid.name=name
        grid.transform=grids[1].transform
        grid.copyFromArray(fields[key].astype(np.float32),tolerance=.0001)
        grids.append(grid)
    vdb.write(str(ROOT/'07_Data/C_ProxyFields.vdb'),grids=grids)
    print('PROXY_LIGHTING_FIELDS_READY',flush=True)


def install_latched_fields():
    """Add bitmap-ordered piecewise lighting planes to the broad proxy without touching fine opacity."""
    path=str(ROOT/'07_Data/C_ProxyFields.vdb')
    grids=[vdb.read(path,name) for name in ['density','mt_normal','mt_brush','mt_visibility','cp_dry','cp_soft']]
    fields=np.load(ROOT/'07_Data/latched_fields.npz')
    for name,key in [('cp_dry_normal','dry_normal'),('cp_dry_visibility','dry_visibility'),
                     ('cp_soft_normal','soft_normal'),('cp_soft_visibility','soft_visibility')]:
        grid=vdb.Vec3SGrid(background=(0,0,0))
        grid.name=name
        grid.transform=grids[1].transform
        grid.copyFromArray(fields[key].astype(np.float32),tolerance=(.0001,.0001,.0001))
        grids.append(grid)
    vdb.write(str(ROOT/'07_Data/C_LatchedFields.vdb'),grids=grids)
    print('BITMAP_LATCHED_LIGHTING_PLANES_READY',flush=True)


def build_painted_planes():
    """Compare two authored footprint shapes controlling local flat lighting rather than scalar noise addition."""
    build_frequency_split([('C_PaintedPlanes','cp_dry'),('C_PaintedSoft','cp_soft')])
    for name,prefix in [('C_PaintedPlanes','cp_dry'),('C_PaintedSoft','cp_soft')]:
        scene=bpy.data.scenes[name]
        proxy=next(o for o in scene.objects if o.type=='VOLUME' and 'ShadingProxy' in o.name)
        proxy.data.filepath=str(ROOT/'07_Data/C_LatchedFields.vdb')
        tree=proxy.data.materials[0].node_tree
        tree.nodes['Soft overlapping3D patch normal'].attribute_name=prefix+'_normal'
        tree.nodes['Three discrete sun visibility caches'].attribute_name=prefix+'_visibility'
        tree.nodes['Small tone-edge shift'].inputs[1].default_value=0
        # Latching replaces scalar pigment addition. A gradual bright shoulder avoids a constant white cap.
        compositor(scene,0,False,'CP_BroadLighting')
        palette=scene.compositing_node_group.nodes['Post-integration art palette']
        set_palette(palette,[(.08,(.045,.075,.18,1)),(.42,(.115,.19,.41,1)),(.57,(.28,.34,.54,1)),
                             (.72,(.82,.65,.51,1)),(.90,(.98,.82,.60,1)),(.995,(1,.94,.78,1))])
    write('04_Validation/painted_planes_contract.json',{'methods':['C_PaintedPlanes','C_PaintedSoft'],
          'same_fine_opacity':True,'brush_effect':'Actual PNG masks control ordered3D local-normal and visibility paint planes, not scalar light noise',
          'ordering':'Fixed anchor paint priority; up to24 support strokes, no hard nearest-Voronoi cell color',
          'post_scalar_addition':0,'bright_shoulder':[.72,.90,.995],
          'proxy_only':'New plane fields affect CP_BroadLighting only; fine pass stays original C density and moments',
          'limitations':'Finite3Dfield resolution and optical depth may still smooth brush edges; no original addon algorithm claim.'})
    print('C_PAINTED_LIGHTING_PLANES_BUILT',flush=True)


def encoded_material(source,stamp=None):
    """Encode radiometric moments R=illumination, G=brush, B=unit carrier before optical integration."""
    material=source.copy()
    material.name='C_EncodedMoments'
    tree=material.node_tree
    rgb=tree.nodes.new('ShaderNodeCombineXYZ')
    rgb.name='Optical moments: light, brush, unit carrier'
    tree.links.new(tree.nodes['Volume painterly value'].outputs[0],rgb.inputs['X'])
    rgb.inputs['Y'].default_value=.5
    rgb.inputs['Z'].default_value=1
    if stamp:
        attribute=tree.nodes.new('ShaderNodeAttribute')
        attribute.attribute_name=stamp
        attribute.name='Bitmap brush projected into fixed3D field'
        multiply=tree.nodes.new('ShaderNodeMath')
        multiply.operation='MULTIPLY'
        multiply.inputs[1].default_value=.5
        tree.links.new(attribute.outputs['Fac'],multiply.inputs[0])
        add=tree.nodes.new('ShaderNodeMath')
        add.operation='ADD'
        add.inputs[1].default_value=.5
        tree.links.new(multiply.outputs[0],add.inputs[0])
        tree.links.new(add.outputs[0],rgb.inputs['Y'])
    tree.links.new(rgb.outputs[0],tree.nodes['Single optical volume'].inputs['Emission Color'])
    return material


def build():
    """Create independent deferred-control, two actual bitmap-driven variants, and a tone-group variant."""
    source=bpy.data.materials['MT_OpticalPaint']
    for name in METHODS:
        scene=clone_scene(name)
        scene.render.film_transparent=True
        volume=next(o for o in scene.objects if o.type=='VOLUME')
        stamp=None
        strength=0
        if name!='C_Deferred':
            stamp='cp_dry'
            strength=.13
            volume.data.filepath=str(ROOT/'07_Data/C_BitmapFields.vdb')
        if name=='C_SoftBrush':stamp='cp_soft'
        material=encoded_material(source,stamp)
        volume.data.materials.clear()
        volume.data.materials.append(material)
        compositor(scene,strength,name=='C_ToneBlocks')
        scene['method']=name
        scene['density']='Exact preserved native .0165m optical density'
    write('04_Validation/deferred_contract.json',{'methods':METHODS,'density_change':False,
          'integration':'RGB moments=(weighted L,weighted .5+.5brush,weighted1); divide R/B,G/B after real EEVEE density integration',
          'final_rgb':'Palette(Lbar + strength*brushbar*terminator_gate)*B + original_background*(1-nativeAlpha)',
          'alpha':'Original native-density camera coverage; does not assume B=alpha*exactconstant',
          'textures':'Two generated white transparent brush PNGs baked into object-space anisotropic3D footprints',
          'no_cards':True,'no_Kuwahara':True,'no_density_blur':True,
          'risks':'After-integration tone compression may expose isocontours, noise, clipped values or fragile low-alpha division.',
          'light':'Three discrete baked visibility directions retained, not arbitrary dynamic physical light.'})
    print('C_DEFERRED_VARIANTS_BUILT',flush=True)


def set_light(scene,index):
    """Synchronize native scene Sun and the corresponding artist visibility channel."""
    direction=Vector(SUNS[index]).normalized()
    for obj in scene.objects:
        if obj.type=='LIGHT' and obj.data.type=='SUN' and obj.data.energy>1:
            obj.rotation_euler=(-direction).to_track_quat('-Z','Y').to_euler()
        if obj.type!='VOLUME':continue
        tree=obj.data.materials[0].node_tree
        for socket,value in zip(tree.nodes['Editable sun direction; cache preset must correspond'].inputs,direction):socket.default_value=value
        selected=tree.nodes['Selected sunlight visibility']
        for link in list(selected.inputs[0].links):tree.links.remove(link)
        tree.links.new(tree.nodes['Cache channels Sun0 Sun1 Sun2'].outputs[index],selected.inputs[0])


def render(method,view='Front',revision='R1',sun=0):
    """Capture the original registered views and preserve raw optical moments for independent checks."""
    scene=bpy.data.scenes[method]
    for window in bpy.context.window_manager.windows:window.scene=scene
    set_light(scene,sun)
    direction=Vector((0,-1,.18));target=Vector((0,0,4.2));scale=14.2
    if view=='Close':direction=Vector((-.5,-1,.25));target=Vector((.5,-.5,5.3));scale=4.5
    if view=='Edge':target=Vector((-.7,0,8));scale=4.8
    if view=='Side':direction=Vector((.85,-.45,.2))
    scene.camera.location=target+direction.normalized()*26
    scene.camera.rotation_euler=(target-scene.camera.location).to_track_quat('-Z','Y').to_euler()
    scene.camera.data.ortho_scale=scale
    scene.render.image_settings.file_format='PNG'
    scene.render.image_settings.color_mode='RGBA'
    scene.render.image_settings.color_depth='8'
    folder=ROOT/'02_Renders'/revision
    folder.mkdir(exist_ok=True)
    label=method+'_'+view+'_L'+str(sun)
    scene.render.filepath=str(folder/(label+'.png'))
    bpy.ops.render.render(write_still=True,scene=scene.name)
    write('02_Renders/'+revision+'/'+label+'.json',{'method':method,'view':view,'light':sun,'camera':list(scene.camera.location),
          'target':list(target),'scale':scale,'resolution':[1280,1024],'view_transform':scene.view_settings.view_transform,
          'exposure':scene.view_settings.exposure,'volume_samples':scene.eevee.volumetric_samples,
          'volume_tile':scene.eevee.volumetric_tile_size,'post_integration_palette':True,'opacity_from_original_density':True})
    print('DEFERRED_RENDERED',label,flush=True)


def install_bitmap_fields():
    """Copy native density and lighting grids exactly, adding only the two bitmap-driven brush scalar fields."""
    path=str(PRIOR/'08_Data/MT_OpticalFields.vdb')
    grids=[vdb.read(path,name) for name in ['density','mt_normal','mt_brush','mt_visibility']]
    fields=np.load(ROOT/'07_Data/bitmap_fields.npz')
    for name,key in [('cp_dry','dry'),('cp_soft','soft')]:
        grid=vdb.FloatGrid(background=0)
        grid.name=name
        grid.transform=grids[1].transform
        grid.copyFromArray(fields[key].astype(np.float32),tolerance=.0001)
        grids.append(grid)
    vdb.write(str(ROOT/'07_Data/C_BitmapFields.vdb'),grids=grids)
    print('NATIVE_DENSITY_PLUS_BITMAP_FIELDS_READY',flush=True)
