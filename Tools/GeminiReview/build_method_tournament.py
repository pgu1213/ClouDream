"""Author and render five cloud representations in native Blender, controlled via Blender MCP."""

import bpy
import numpy as np
import openvdb as vdb
import json
import math
from pathlib import Path
from mathutils import Vector
from mathutils.bvhtree import BVHTree

ROOT=Path('D:/AI/Codex/CloudMethodTournament_2026-11-07')
P10=Path('D:/AI/Codex/CloudCottonBoundary_2026-11-05')
METHODS=['A_SurfaceField','B_CurvedBrush','C_TrueVolume','D_HybridBoundary','E_ScreenPaint']
SUNS=[(-.72,-.05,.69),(.72,-.05,.69),(-.25,-.85,.46)]


def write(relative,data):
    """Record exact scene/data/capture settings for candidate comparisons."""
    (ROOT/relative).write_text(json.dumps(data,ensure_ascii=False,indent=2),encoding='utf-8')


def node(tree,kind,label,x=0,y=0):
    """Create readable, named shader/compositor nodes for manual inspection."""
    result=tree.nodes.new(kind);result.name=label;result.label=label;result.location=(x,y)
    return result


def scalar(tree,operation,a,b,label,x=0,y=0):
    """Connect scalar math from node sockets or fixed values."""
    result=node(tree,'ShaderNodeMath',label,x,y);result.operation=operation
    for index,value in enumerate([a,b]):
        if hasattr(value,'node'):tree.links.new(value,result.inputs[index])
        else:result.inputs[index].default_value=value
    return result.outputs[0]


def ramp(tree,value,label,x=0,y=0):
    """Use common cool/cream art colors and a relatively narrow bright transition."""
    result=node(tree,'ShaderNodeValToRGB',label,x,y)
    result.color_ramp.interpolation='LINEAR'
    result.color_ramp.elements.remove(result.color_ramp.elements[1])
    specifications=[(.08,(.045,.075,.18,1)),(.42,(.115,.19,.41,1)),(.57,(.28,.34,.54,1)),(.70,(.98,.82,.60,1))]
    for index,(position,color) in enumerate(specifications):
        element=result.color_ramp.elements[0]
        if index:element=result.color_ramp.elements.new(position)
        element.position=position;element.color=color
    tree.links.new(value,result.inputs['Fac'])
    return result.outputs['Color']


def normals(mesh,values):
    """Apply shared artist normals while keeping geometric normals separate for intersections."""
    for polygon in mesh.polygons:polygon.use_smooth=True
    if hasattr(mesh,'normals_split_custom_set_from_vertices'):
        mesh.normals_split_custom_set_from_vertices([tuple(v) for v in values])
    else:
        mesh.normals_split_custom_set([tuple(values[loop.vertex_index]) for loop in mesh.loops])


def mesh_material(patches=False):
    """Shade shared custom normals with actual Eevee lighting/shadows before artistic palette mapping."""
    material=bpy.data.materials.new('MT_CurvedPatchPaint' if patches else 'MT_SurfacePaint')
    material.use_nodes=True;material.use_fake_user=True;material.surface_render_method='DITHERED'
    tree=material.node_tree;tree.nodes.clear()
    diffuse=node(tree,'ShaderNodeBsdfDiffuse','Real directional-light and mesh-shadow input',-900,400)
    diffuse.inputs['Color'].default_value=(1,1,1,1)
    convert=node(tree,'ShaderNodeShaderToRGB','Eevee light to painterly scalar',-650,400)
    tree.links.new(diffuse.outputs[0],convert.inputs[0])
    bw=node(tree,'ShaderNodeRGBToBW','Luminance before palette',-430,400)
    tree.links.new(convert.outputs['Color'],bw.inputs[0])
    remap=node(tree,'ShaderNodeMapRange','Normalize mesh illumination',-200,400)
    remap.clamp=True;remap.inputs['From Min'].default_value=.04;remap.inputs['From Max'].default_value=.95
    tree.links.new(bw.outputs[0],remap.inputs['Value'])
    attribute=node(tree,'ShaderNodeAttribute','Shared3D brush support',-650,130)
    attribute.attribute_name='MT_BrushValue'
    accent=scalar(tree,'MULTIPLY',attribute.outputs['Fac'],.035,'Small irregular tone-boundary shift',-200,150)
    light=scalar(tree,'ADD',remap.outputs[0],accent,'Grouped illumination plus brush edge',30,400)
    color=ramp(tree,light,'Cool shadow to warm paint planes',260,400)
    emission=node(tree,'ShaderNodeEmission','Display art colors without a second lighting pass',510,400)
    tree.links.new(color,emission.inputs[0]);emission.inputs['Strength'].default_value=1
    geometry=node(tree,'ShaderNodeNewGeometry','Physical position and incoming ray',-1100,-180)
    noise=node(tree,'ShaderNodeTexNoise','Short3D irregular coverage',-850,-100)
    noise.inputs['Scale'].default_value=9;noise.inputs['Detail'].default_value=2;noise.inputs['Roughness'].default_value=.65
    tree.links.new(geometry.outputs['Position'],noise.inputs['Vector'])
    if patches:
        uv=node(tree,'ShaderNodeTexCoord','Per curved dab UV',-1100,-480)
        subtract=node(tree,'ShaderNodeVectorMath','Center ellipse mask',-850,-430);subtract.operation='SUBTRACT'
        subtract.inputs[1].default_value=(.5,.5,0);tree.links.new(uv.outputs['UV'],subtract.inputs[0])
        length=node(tree,'ShaderNodeVectorMath','Curved dab support radius',-620,-430);length.operation='LENGTH'
        tree.links.new(subtract.outputs[0],length.inputs[0])
        erosion=scalar(tree,'MULTIPLY',noise.outputs['Fac'],.10,'Irregular patch edge',-620,-130)
        radius=scalar(tree,'ADD',length.outputs['Value'],erosion,'Dab radius plus edge breakup',-400,-350)
        alpha=scalar(tree,'LESS_THAN',radius,.50,'Cut irregular broad brush support',-160,-300)
    else:
        dot=node(tree,'ShaderNodeVectorMath','Silhouette-facing strength',-850,-430);dot.operation='DOT_PRODUCT'
        tree.links.new(geometry.outputs['True Normal'],dot.inputs[0]);tree.links.new(geometry.outputs['Incoming'],dot.inputs[1])
        facing=scalar(tree,'ABSOLUTE',dot.outputs['Value'],0,'Absolute physical facing',-620,-430)
        interior=scalar(tree,'MULTIPLY',facing,5,'Keep body opaque away from grazing boundary',-400,-430)
        spots=scalar(tree,'GREATER_THAN',noise.outputs['Fac'],.48,'Airy grazing-boundary breakup',-400,-160)
        alpha=scalar(tree,'MAXIMUM',interior,spots,'Body and irregular boundary coverage',-160,-300)
    transparent=node(tree,'ShaderNodeBsdfTransparent','Uncovered space',260,-220)
    mix=node(tree,'ShaderNodeMixShader','Coverage independent of painterly light',750,300)
    tree.links.new(alpha,mix.inputs[0]);tree.links.new(transparent.outputs[0],mix.inputs[1]);tree.links.new(emission.outputs[0],mix.inputs[2])
    output=node(tree,'ShaderNodeOutputMaterial','Surface paint output',980,300);tree.links.new(mix.outputs[0],output.inputs['Surface'])
    return material


def volume_material():
    """Render real density with independent3D artist normals and sunlight visibility fields."""
    material=bpy.data.materials.new('MT_OpticalPaint');material.use_nodes=True;material.use_fake_user=True
    tree=material.node_tree;tree.nodes.clear()
    normal=node(tree,'ShaderNodeAttribute','Soft overlapping3D patch normal',-1100,500);normal.attribute_name='mt_normal'
    normalize=node(tree,'ShaderNodeVectorMath','Normalize volume direction',-850,500);normalize.operation='NORMALIZE'
    tree.links.new(normal.outputs['Vector'],normalize.inputs[0])
    sun=node(tree,'ShaderNodeCombineXYZ','Editable sun direction; cache preset must correspond',-1100,120)
    for socket,value in zip(sun.inputs,Vector(SUNS[0]).normalized()):socket.default_value=value
    dot=node(tree,'ShaderNodeVectorMath','Artist NdotL',-620,500);dot.operation='DOT_PRODUCT'
    tree.links.new(normalize.outputs[0],dot.inputs[0]);tree.links.new(sun.outputs[0],dot.inputs[1])
    direct=scalar(tree,'ADD',scalar(tree,'MULTIPLY',dot.outputs['Value'],.5,'Half Lambert gain',-400,500),.5,'Half Lambert bias',-180,500)
    visibility=node(tree,'ShaderNodeAttribute','Three discrete sun visibility caches',-1100,-200);visibility.attribute_name='mt_visibility'
    separate=node(tree,'ShaderNodeSeparateXYZ','Cache channels Sun0 Sun1 Sun2',-850,-200);tree.links.new(visibility.outputs['Vector'],separate.inputs[0])
    selected=node(tree,'ShaderNodeMath','Selected sunlight visibility',-620,-130);selected.operation='MULTIPLY';selected.inputs[1].default_value=1
    tree.links.new(separate.outputs['X'],selected.inputs[0])
    bounded=scalar(tree,'ADD',scalar(tree,'MULTIPLY',selected.outputs[0],.75,'Visibility weight',-400,-130),.25,'Art scattering floor, not physical',-180,-130)
    direct=scalar(tree,'MULTIPLY',direct,bounded,'Occluded directional illumination',30,500)
    z=node(tree,'ShaderNodeSeparateXYZ','Macro sky-facing direction',-620,180);tree.links.new(normalize.outputs[0],z.inputs[0])
    sky=scalar(tree,'ADD',scalar(tree,'MULTIPLY',z.outputs['Z'],.5,'Sky hemisphere',-400,180),.5,'Sky fill',-180,180)
    direct=scalar(tree,'MULTIPLY',direct,.72,'Directional balance',230,500)
    sky=scalar(tree,'MULTIPLY',sky,.28,'Sky balance',230,180)
    light=scalar(tree,'ADD',direct,sky,'Large light groups',440,450)
    brush=node(tree,'ShaderNodeAttribute','Shared3D brush value',-180,-400);brush.attribute_name='mt_brush'
    brush=scalar(tree,'MULTIPLY',brush.outputs['Fac'],.035,'Small tone-edge shift',230,-150)
    light=scalar(tree,'ADD',light,brush,'Volume painterly value',660,450)
    color=ramp(tree,light,'Same art color families',880,450)
    info=node(tree,'ShaderNodeVolumeInfo','Native P10 optical density',440,-400)
    volume=node(tree,'ShaderNodeVolumePrincipled','Single optical volume',1150,250)
    volume.inputs['Density Attribute'].default_value='';volume.inputs['Color'].default_value=(0,0,0,1)
    tree.links.new(info.outputs['Density'],volume.inputs['Density']);tree.links.new(color,volume.inputs['Emission Color'])
    strength=scalar(tree,'MULTIPLY',info.outputs['Density'],.98,'Density-limited emission',880,-200)
    tree.links.new(strength,volume.inputs['Emission Strength'])
    output=node(tree,'ShaderNodeOutputMaterial','Optical output',1430,250);tree.links.new(volume.outputs['Volume'],output.inputs['Volume'])
    return material


def cache_volume():
    """Write a new cache using unchanged full-resolution density and independent style fields."""
    data=np.load(ROOT/'08_Data/brush_field.npz')['field'].astype(np.float32)
    solar=np.load(ROOT/'08_Data/sun_visibility.npz')['visibility'].astype(np.float32)
    meta=json.loads((ROOT/'08_Data/field_contract.json').read_text())
    lo=np.array(meta['minimum']);size=(np.array(meta['maximum'])-lo)/np.array(data.shape[:3])
    matrix=[[float(size[0]),0,0,0],[0,float(size[1]),0,0],[0,0,float(size[2]),0],
            [float(lo[0]+size[0]*.5),float(lo[1]+size[1]*.5),float(lo[2]+size[2]*.5),1]]
    transform=vdb.createLinearTransform(matrix)
    density=vdb.read(str(P10/'07_Volume/Cotton_P10.vdb'),'density')
    grids=[density]
    for name,array in [('mt_normal',data[...,:3]),('mt_brush',data[...,3]),('mt_visibility',solar)]:
        if array.ndim==4:
            grid=vdb.Vec3SGrid(background=(0,0,0));grid.copyFromArray(np.ascontiguousarray(array),tolerance=(.0001,.0001,.0001))
        else:
            grid=vdb.FloatGrid(background=0);grid.copyFromArray(np.ascontiguousarray(array),tolerance=.0001)
        grid.name=name;grid.transform=transform;grids.append(grid)
    path=ROOT/'08_Data/MT_OpticalFields.vdb';vdb.write(str(path),grids=grids)
    print('VOLUME_CACHE_READY',path.stat().st_size,flush=True)


def add_body(scene,name,inset=0,material=None):
    """Create an independently editable common guide hull with shared artist normal attributes."""
    source=bpy.data.meshes['CB_OriginalHBackup'];mesh=source.copy();mesh.name=name+'_mesh'
    attributes=np.load(ROOT/'08_Data/mesh_attributes.npz')
    if inset:
        guide=np.load(ROOT/'08_Data/guide.npz')
        coordinates=guide['points']-guide['normals']*inset
        mesh.vertices.foreach_set('co',np.ascontiguousarray(coordinates,dtype=np.float32).ravel())
        mesh.update()
    normals(mesh,attributes['normals'])
    attribute=mesh.attributes.new('MT_BrushValue','FLOAT','POINT');attribute.data.foreach_set('value',attributes['value'])
    mesh.materials.clear()
    mesh.materials.append(material)
    for polygon in mesh.polygons:polygon.material_index=0
    obj=bpy.data.objects.new(name,mesh);scene.collection.objects.link(obj)
    return obj


def add_brushes(scene,material):
    """Build low-relief curved irregular dabs that share cloud lighting instead of upright foliage cards."""
    guide=np.load(ROOT/'08_Data/guide.npz');data=np.load(ROOT/'08_Data/mesh_attributes.npz')
    points=guide['points'];faces=guide['triangles']
    tree=BVHTree.FromPolygons([Vector(p) for p in points],[tuple(f) for f in faces],all_triangles=True)
    vertices=[];polygons=[];uvs=[];lighting=[];values=[]
    rng=np.random.default_rng(7118)
    indices=np.arange(0,len(data['centers']),1)
    segments=10
    for index in indices:
        center=Vector(data['centers'][index]);normal=Vector(data['directions'][index])
        u=Vector(data['u'][index]);v=Vector(data['v'][index]);lighting_normal=Vector(data['patch_normals'][index])
        width=float(data['width'][index])*1.10;length=float(data['length'][index])*1.10
        start=len(vertices)
        for ring in [0,.68,1.0]:
            count=1
            if ring:count=segments
            for part in range(count):
                angle=part*math.tau/segments
                variation=1.0
                if ring==1:variation=rng.uniform(.84,1.12)
                du=math.cos(angle)*length*ring*variation;dv=math.sin(angle)*width*ring*variation
                query=center+u*du+v*dv
                nearest,near_normal,_,distance=tree.find_nearest(query)
                position=query
                if nearest is not None and distance<.18 and near_normal.dot(normal)>.2:position=nearest
                position+=normal*(.018+.018*(1-ring*ring))
                vertices.append(tuple(position));uvs.append((.5+.5*ring*math.cos(angle),.5+.5*ring*math.sin(angle)))
                lighting.append(tuple(lighting_normal));values.append(float(data['patch_value'][index]))
        for part in range(segments):
            nxt=(part+1)%segments
            polygons.append((start,start+1+part,start+1+nxt))
            polygons.append((start+1+part,start+11+part,start+11+nxt,start+1+nxt))
    mesh=bpy.data.meshes.new('MT_LowReliefDabs');mesh.from_pydata(vertices,[],polygons);mesh.update()
    normals(mesh,lighting)
    uv=mesh.uv_layers.new(name='BrushUV')
    for loop in mesh.loops:uv.data[loop.index].uv=uvs[loop.vertex_index]
    attribute=mesh.attributes.new('MT_BrushValue','FLOAT','POINT');attribute.data.foreach_set('value',values)
    obj=bpy.data.objects.new('MT_CurvedBrushDabs',mesh);scene.collection.objects.link(obj);mesh.materials.append(material)
    write('04_Validation/curved_dabs.json',{'count':len(indices),'vertices':len(vertices),'faces':len(polygons),
          'rings':[0,.68,1],'segments':segments,'relief_m':[.018,.036],'upright_planar_cards':False,
          'method':'Curved footprint projected to common guide, broad irregular shapes, shared guide/patch lighting normal'})


def add_volume(scene):
    """Link one genuine volume cache into a technique-specific scene."""
    data=bpy.data.volumes.new('MT_OpticalData');data.filepath=str(ROOT/'08_Data/MT_OpticalFields.vdb')
    data.materials.append(bpy.data.materials['MT_OpticalPaint'])
    obj=bpy.data.objects.new('MT_OpticalCloud',data);scene.collection.objects.link(obj)
    return obj


def lighting(scene):
    """Use identical explicit key/fill light directions and energies for all candidate views."""
    light=bpy.data.lights.new(scene.name+'_Key','SUN');light.energy=3.0;light.angle=math.radians(4)
    obj=bpy.data.objects.new('MT_KeySun',light);scene.collection.objects.link(obj)
    obj.rotation_euler=(-Vector(SUNS[0])).to_track_quat('-Z','Y').to_euler()
    fill=bpy.data.lights.new(scene.name+'_Fill','SUN');fill.energy=.32;fill.use_shadow=False
    obj=bpy.data.objects.new('MT_SkyFill',fill);scene.collection.objects.link(obj)
    obj.rotation_euler=(-Vector((-.15,-.45,.85))).to_track_quat('-Z','Y').to_euler()


def compositor(scene):
    """Implement an actual anisotropic screen-space paint route as a separate hypothesis."""
    tree=bpy.data.node_groups.new('MT_ScreenSpacePaint','CompositorNodeTree')
    tree.interface.new_socket(name='Image',in_out='OUTPUT',socket_type='NodeSocketColor')
    layers=tree.nodes.new('CompositorNodeRLayers')
    layers.scene=scene
    kuwahara=tree.nodes.new('CompositorNodeKuwahara');kuwahara.inputs['Size'].default_value=4
    kuwahara.inputs['Uniformity'].default_value=4;kuwahara.inputs['Sharpness'].default_value=1.0
    kuwahara.inputs['Eccentricity'].default_value=1.25
    output=tree.nodes.new('NodeGroupOutput')
    tree.links.new(layers.outputs['Image'],kuwahara.inputs['Image']);tree.links.new(kuwahara.outputs['Image'],output.inputs['Image'])
    scene.compositing_node_group=tree


def build():
    """Create all five concrete representations without replacing any original scene or file."""
    if bpy.data.scenes.get(METHODS[0]):raise RuntimeError('Tournament already built.')
    if not (ROOT/'08_Data/MT_OpticalFields.vdb').exists():cache_volume()
    mesh_material(False);mesh_material(True);volume_material()
    source=bpy.data.scenes['CB_FinalCotton']
    for method in METHODS:
        scene=bpy.data.scenes.new(method);scene.use_fake_user=True
        scene.render.engine=source.render.engine;scene.world=source.world.copy()
        scene.render.resolution_x=1280;scene.render.resolution_y=1024;scene.render.resolution_percentage=100
        scene.render.image_settings.file_format='PNG';scene.render.image_settings.color_mode='RGBA'
        scene.view_settings.view_transform=source.view_settings.view_transform;scene.view_settings.exposure=0;scene.view_settings.gamma=1
        for name in ['volumetric_tile_size','volumetric_samples','use_volumetric_shadows','volumetric_shadow_samples']:
            setattr(scene.eevee,name,getattr(source.eevee,name))
        scene.eevee.taa_render_samples=128
        camera=source.camera.copy();camera.data=source.camera.data.copy();camera.name='MT_Camera';scene.collection.objects.link(camera);scene.camera=camera
        lighting(scene)
        if method in [METHODS[0],METHODS[4]]:add_body(scene,'MT_PaintedHull',material=bpy.data.materials['MT_SurfacePaint'])
        if method==METHODS[1]:
            print('BUILDING_CURVED_BASE',flush=True)
            add_body(scene,'MT_BrushInsetBase',inset=.03,material=bpy.data.materials['MT_SurfacePaint'])
            print('BUILDING_CURVED_DABS',flush=True)
            add_brushes(scene,bpy.data.materials['MT_CurvedPatchPaint'])
        if method==METHODS[2]:add_volume(scene)
        if method==METHODS[3]:
            add_body(scene,'MT_HybridInset',inset=.075,material=bpy.data.materials['MT_SurfacePaint']);add_volume(scene)
        if method==METHODS[4]:compositor(scene)
        scene['method']=method;scene['authoring_seed']=7117;scene['user_adoption']='Not selected yet'
        print('BUILT_METHOD',method,flush=True)
    bpy.context.window.scene=bpy.data.scenes[METHODS[0]]
    write('04_Validation/build.json',{'methods':METHODS,'shared_shape':'CB_OriginalHBackup,94250vertices',
          'common_palette':'same4artfamilies and normalized directional/fillbalance; volumeusesartistproxyandcache,meshusesEeveedirectvisibility',
          'fairness_limit':'Differentrepresentationsexposeinherentshading/occlusion/coverageandcompositordifferences;notclaimedequivalentGPUcostoridenticaldensityforall.',
          'original_assets_written':False})


def set_light(index):
    """Synchronize actual mesh light direction and the matching discrete volume cache channel."""
    direction=Vector(SUNS[index]).normalized()
    for scene in bpy.data.scenes:
        if scene.name not in METHODS:continue
        sun=next(o for o in scene.objects if o.type=='LIGHT' and o.data.type=='SUN' and o.data.energy>1)
        sun.rotation_euler=(-direction).to_track_quat('-Z','Y').to_euler()
    tree=bpy.data.materials['MT_OpticalPaint'].node_tree
    sun=tree.nodes['Editable sun direction; cache preset must correspond']
    for socket,value in zip(sun.inputs,direction):socket.default_value=value
    selected=tree.nodes['Selected sunlight visibility'];separate=tree.nodes['Cache channels Sun0 Sun1 Sun2']
    for link in list(selected.inputs[0].links):tree.links.remove(link)
    tree.links.new(separate.outputs[index],selected.inputs[0])


def render(method,view='Front',revision='R1',light_index=0):
    """Render registered full/close/edge/side views with actual scene settings recorded."""
    scene=bpy.data.scenes[method];bpy.context.window.scene=scene;set_light(light_index)
    direction=Vector((0,-1,.18));target=Vector((0,0,4.2));scale=14.2
    if view=='Close':direction=Vector((-.5,-1,.25));target=Vector((.5,-.5,5.3));scale=4.5
    if view=='Edge':target=Vector((-.7,0,8));scale=4.8
    if view=='Side':direction=Vector((.85,-.45,.2))
    scene.camera.location=target+direction.normalized()*26
    scene.camera.rotation_euler=(target-scene.camera.location).to_track_quat('-Z','Y').to_euler();scene.camera.data.ortho_scale=scale
    bpy.context.view_layer.update()
    scene.eevee.use_volume_custom_range=True;scene.eevee.volumetric_start=16;scene.eevee.volumetric_end=38
    folder=ROOT/'02_Renders'/revision;folder.mkdir(exist_ok=True)
    label=method+'_'+view+'_L'+str(light_index)
    scene.render.filepath=str(folder/(label+'.png'));bpy.ops.render.render(write_still=True)
    write('02_Renders/'+revision+'/'+label+'.json',{'method':method,'view':view,'light_index':light_index,'camera':list(scene.camera.location),
          'target':list(target),'scale':scale,'key_light_direction':SUNS[light_index],'key_energy':3,'fill_energy':.32,'resolution':[1280,1024],
          'view_transform':scene.view_settings.view_transform,'exposure':scene.view_settings.exposure,'taa_samples':scene.eevee.taa_render_samples,
          'volume_samples':scene.eevee.volumetric_samples,'volume_range':[16,38],
          'compositor':bool(scene.compositing_node_group),
          'compositor_sizes':[n.inputs['Size'].default_value for n in scene.compositing_node_group.nodes if n.type=='KUWAHARA'] if scene.compositing_node_group else []})
    print('RENDERED_METHOD',label,flush=True)


def render_round(revision='R1'):
    """Capture all methods rather than stopping after the first promising route."""
    for method in METHODS:
        for view in ['Front','Close','Edge','Side']:render(method,view,revision)
    print('ROUND_COMPLETE',revision,flush=True)
