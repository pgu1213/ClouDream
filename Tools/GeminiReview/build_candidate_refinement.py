"""Construct conformal brush and fixed-density optical candidates via Blender MCP."""

import bpy
import numpy as np
import openvdb as vdb
import json
import math
from pathlib import Path
from mathutils import Vector
from mathutils.bvhtree import BVHTree

ROOT=Path('D:/AI/Codex/CloudCandidateRefinement_2026-11-07')
PRIOR=Path('D:/AI/Codex/CloudMethodTournament_2026-11-07')
METHODS=['B_Conformal','C_FieldPaint','H_OpticalBrush']
SUNS=[(-.72,-.05,.69),(.72,-.05,.69),(-.25,-.85,.46)]


def write(name,data):
    """Record actual construction and rendering contracts."""
    (ROOT/name).write_text(json.dumps(data,ensure_ascii=False,indent=2),encoding='utf-8')


def project_dabs(revision='R1'):
    """Project every dab vertex to the guide, shrinking incompatible corners rather than retaining tangent-plane flaps."""
    guide=np.load(PRIOR/'08_Data/guide.npz')
    data=np.load(PRIOR/'08_Data/mesh_attributes.npz')
    tree=BVHTree.FromPolygons([Vector(p) for p in guide['points']],[tuple(f) for f in guide['triangles']],all_triangles=True)
    vertices=[]
    directions=[]
    uv=[]
    indices=[]
    polygons=[]
    anchors=[]
    shrunk=0
    rng=np.random.default_rng(7118)
    segments=16
    rings=[0,.38,.72,1.0]
    selected=np.arange(len(data['centers']))
    suffix=''
    if revision=='R2':
        segments=48
        rings=[0,.125,.25,.375,.5,.625,.75,.875,1]
        selected=selected[::2]
        suffix='_R2'
    for local_index,index in enumerate(selected):
        origin=Vector(data['centers'][index])
        center,normal,_,_=tree.find_nearest(origin)
        anchors.append(tuple(center))
        u=Vector(data['u'][index])
        u=(u-normal*u.dot(normal)).normalized()
        v=normal.cross(u).normalized()
        width=float(data['width'][index])*.96
        length=float(data['length'][index])*.96
        if revision=='R2':
            width=min(width,.24)
            length=min(length,.36)
        start=len(vertices)
        for ring in rings:
            count=segments
            if ring==0:count=1
            for part in range(count):
                angle=part*math.tau/segments
                variation=1.0
                if ring==1:variation=rng.uniform(.90,1.08)
                delta=(u*(math.cos(angle)*length)+v*(math.sin(angle)*width))*ring*variation
                position=center
                surface_normal=normal
                for scale in [1,.75,.5,.25,0]:
                    point,candidate_normal,_,_=tree.find_nearest(center+delta*scale)
                    if point is not None and candidate_normal.dot(normal)>.35:
                        position=point
                        surface_normal=candidate_normal
                        if scale<1:shrunk+=1
                        break
                vertices.append(tuple(position))
                directions.append(tuple(surface_normal))
                uv.append((.5+.5*ring*math.cos(angle),.5+.5*ring*math.sin(angle)))
                indices.append(local_index)
        for part in range(segments):
            nxt=(part+1)%segments
            polygons.append((start,start+1+part,start+1+nxt))
            for ring_index in range(len(rings)-2):
                a=start+1+ring_index*segments
                b=a+segments
                polygons.append((a+part,b+part,b+nxt,a+nxt))
    np.savez_compressed(ROOT/('07_Data/projected_dabs'+suffix+'.npz'),points=np.array(vertices,dtype=np.float32),
                        normals=np.array(directions,dtype=np.float32),uv=np.array(uv,dtype=np.float32),
                        ids=np.array(indices,dtype=np.int32),polygons=np.array([list(p)+[-1]*(4-len(p)) for p in polygons]),
                        anchors=np.array(anchors,dtype=np.float32),source_ids=selected)
    write('04_Validation/dab_projection'+suffix+'.json',{'patches':len(anchors),'vertices':len(vertices),'faces':len(polygons),
          'shrunk_corners':shrunk,'rings':rings,'segments':segments,'all_vertices_projected':True,
          'tangent_plane_fallback':False,'geometry_basis':'Actual guide triangle normal, not artist macro normal'})
    print('CONFORMAL_PROJECTION_READY',len(vertices),flush=True)


def scene_copy(name):
    """Copy only the previous valid selected scene and make editable data independent."""
    source=bpy.data.scenes.get('Cloud_Selected')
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


def palette(material,stops):
    """Set explicit linear art-color stops without creating hidden material-slot dependencies."""
    ramp=material.node_tree.nodes['Same art color families'].color_ramp
    while len(ramp.elements)>1:ramp.elements.remove(ramp.elements[-1])
    for index,(position,color) in enumerate(stops):
        element=ramp.elements[0]
        if index:element=ramp.elements.new(position)
        element.position=position
        element.color=color
    ramp.interpolation='LINEAR'


def math_node(tree,name,operation,a,b):
    """Connect scalar math with either node sockets or literal values."""
    node=tree.nodes.new('ShaderNodeMath')
    node.name=name
    node.label=name
    node.operation=operation
    for index,value in enumerate([a,b]):
        if hasattr(value,'node'):tree.links.new(value,node.inputs[index])
        else:node.inputs[index].default_value=value
    return node.outputs[0]


def surface_material(source,name,patches=False,opacity=1):
    """Use the optical candidate's shared illumination fields on low-relief meshes without physical patch self-shadow seams."""
    material=source.copy()
    material.name=name
    material.surface_render_method='DITHERED'
    tree=material.node_tree
    output=next(n for n in tree.nodes if n.type=='OUTPUT_MATERIAL')
    for link in list(output.inputs['Volume'].links):tree.links.remove(link)
    color=tree.nodes['Same art color families'].outputs['Color']
    emission=tree.nodes.new('ShaderNodeEmission')
    tree.links.new(color,emission.inputs['Color'])
    if not patches:
        tree.links.new(emission.outputs[0],output.inputs['Surface'])
        return material
    uv=tree.nodes.new('ShaderNodeTexCoord')
    centered=tree.nodes.new('ShaderNodeVectorMath')
    centered.operation='SUBTRACT'
    centered.inputs[1].default_value=(.5,.5,0)
    tree.links.new(uv.outputs['UV'],centered.inputs[0])
    radius=tree.nodes.new('ShaderNodeVectorMath')
    radius.operation='LENGTH'
    tree.links.new(centered.outputs[0],radius.inputs[0])
    geometry=tree.nodes.new('ShaderNodeNewGeometry')
    noise=tree.nodes.new('ShaderNodeTexNoise')
    noise.inputs['Scale'].default_value=16
    noise.inputs['Detail'].default_value=2
    tree.links.new(geometry.outputs['Position'],noise.inputs['Vector'])
    radius_value=math_node(tree,'Organic footprint','ADD',radius.outputs['Value'],math_node(tree,'Edge irregularity','MULTIPLY',noise.outputs['Fac'],.045))
    feather=tree.nodes.new('ShaderNodeMapRange')
    feather.name='Wide soft brush edge'
    feather.interpolation_type='SMOOTHERSTEP'
    feather.inputs['From Min'].default_value=.34
    feather.inputs['From Max'].default_value=.51
    feather.inputs['To Min'].default_value=1
    feather.inputs['To Max'].default_value=0
    tree.links.new(radius_value,feather.inputs['Value'])
    dot=tree.nodes.new('ShaderNodeVectorMath')
    dot.operation='DOT_PRODUCT'
    tree.links.new(geometry.outputs['True Normal'],dot.inputs[0])
    tree.links.new(geometry.outputs['Incoming'],dot.inputs[1])
    facing=math_node(tree,'Absolute physical facing','ABSOLUTE',dot.outputs['Value'],0)
    fade=tree.nodes.new('ShaderNodeMapRange')
    fade.name='Suppress edge-on paper geometry'
    fade.interpolation_type='SMOOTHERSTEP'
    fade.inputs['From Min'].default_value=.20
    fade.inputs['From Max'].default_value=.55
    tree.links.new(facing,fade.inputs['Value'])
    alpha=math_node(tree,'Opacity cap','MULTIPLY',math_node(tree,'Fringe fade','MULTIPLY',feather.outputs[0],fade.outputs[0]),opacity)
    transparent=tree.nodes.new('ShaderNodeBsdfTransparent')
    mix=tree.nodes.new('ShaderNodeMixShader')
    tree.links.new(alpha,mix.inputs[0])
    tree.links.new(transparent.outputs[0],mix.inputs[1])
    tree.links.new(emission.outputs[0],mix.inputs[2])
    tree.links.new(mix.outputs[0],output.inputs['Surface'])
    tree.nodes['Small tone-edge shift'].inputs[1].default_value=.065
    return material


def attributes(mesh,normal,brush,visibility):
    """Keep actual shared mesh/volume lighting attributes separate from physical geometric normals."""
    for name,kind,values in [('mt_normal','FLOAT_VECTOR',normal),('mt_brush','FLOAT',brush),('mt_visibility','FLOAT_VECTOR',visibility)]:
        attribute=mesh.attributes.new(name,kind,'POINT')
        if kind=='FLOAT_VECTOR':attribute.data.foreach_set('vector',np.ascontiguousarray(values,dtype=np.float32).ravel())
        else:attribute.data.foreach_set('value',np.ascontiguousarray(values,dtype=np.float32))


def add_dabs(scene,material,revision='R1'):
    """Create one curved dab mesh whose vertices follow the optical boundary rather than unprojected plane corners."""
    suffix=''
    if revision=='R2':suffix='_R2'
    data=np.load(ROOT/('07_Data/conformal_fields'+suffix+'.npz'))
    projected=np.load(ROOT/('07_Data/projected_dabs'+suffix+'.npz'))
    faces=[tuple(int(v) for v in row if v>=0) for row in projected['polygons']]
    mesh=bpy.data.meshes.new(scene.name+'_ConformalDabs')
    mesh.from_pydata(data['positions'],[],faces)
    mesh.materials.append(material)
    uv=mesh.uv_layers.new(name='BrushUV')
    for polygon in mesh.polygons:
        polygon.use_smooth=True
        polygon.material_index=0
    loop_vertices=np.empty(len(mesh.loops),dtype=np.int32)
    mesh.loops.foreach_get('vertex_index',loop_vertices)
    uv.data.foreach_set('uv',np.ascontiguousarray(projected['uv'][loop_vertices],dtype=np.float32).ravel())
    attributes(mesh,data['normals'],data['brush'],data['visibility'])
    mesh.update()
    obj=bpy.data.objects.new(scene.name+'_PaintDabs',mesh)
    scene.collection.objects.link(obj)


def build():
    """Build three independent candidates and audit material bindings immediately after creation."""
    source=bpy.data.materials['MT_OpticalPaint']
    field_material=source.copy()
    field_material.name='CR_FieldPaint'
    field_material.node_tree.nodes['Small tone-edge shift'].inputs[1].default_value=.085
    for name in METHODS:
        write('04_Validation/build_progress.json',{'scene':name,'stage':'copy-scene'})
        scene=scene_copy(name)
        volume=next(o for o in scene.objects if o.type=='VOLUME')
        if name=='C_FieldPaint':
            volume.data.filepath=str(ROOT/'07_Data/FieldPaint.vdb')
            volume.data.materials.clear()
            volume.data.materials.append(field_material)
        if name=='B_Conformal':
            write('04_Validation/build_progress.json',{'scene':name,'stage':'base-mesh'})
            bpy.data.objects.remove(volume,do_unlink=True)
            guide=np.load(PRIOR/'08_Data/guide.npz')
            base=np.load(ROOT/'07_Data/conformal_fields.npz')
            mesh=bpy.data.meshes.new('CR_ConformalBase')
            mesh.from_pydata(guide['points'],[],guide['triangles'])
            mesh.materials.append(surface_material(source,'CR_SharedCore'))
            for polygon in mesh.polygons:polygon.use_smooth=True
            attributes(mesh,base['base_normals'],base['base_brush'],base['base_visibility'])
            obj=bpy.data.objects.new('CR_ConformalBase',mesh)
            scene.collection.objects.link(obj)
            write('04_Validation/build_progress.json',{'scene':name,'stage':'conformal-dabs'})
            add_dabs(scene,surface_material(source,'CR_SoftDabs',True,.85))
        if name=='H_OpticalBrush':
            volume.data.filepath=str(PRIOR/'08_Data/MT_OpticalFields.vdb')
            add_dabs(scene,surface_material(source,'CR_OpticalDabs',True,.55))
        scene['technique']=name
        scene['adoption']='Potential trial; not accepted baseline'
    audit=[]
    for name in METHODS:
        scene=bpy.data.scenes[name]
        for obj in scene.objects:
            if obj.type=='MESH':
                if len(obj.data.materials)!=1 or any(p.material_index!=0 for p in obj.data.polygons):
                    raise RuntimeError('Material slot mismatch '+obj.name)
                audit.append({'scene':name,'mesh':obj.name,'vertices':len(obj.data.vertices),'faces':len(obj.data.polygons),
                              'material':obj.data.materials[0].name,'all_polygon_material_indices':0})
    write('04_Validation/material_audit.json',audit)
    print('THREE_CANDIDATES_CREATED',flush=True)


def install_field_cache():
    """Keep native density byte-for-byte at grid level while replacing only the independent style fields."""
    fields=np.load(ROOT/'07_Data/paint_fields.npz')
    path=str(PRIOR/'08_Data/MT_OpticalFields.vdb')
    density=vdb.read(path,'density')
    transform=vdb.read(path,'mt_normal').transform
    grids=[density]
    for name,key in [('mt_normal','normal'),('mt_brush','brush'),('mt_visibility','visibility')]:
        data=fields[key].astype(np.float32)
        if data.ndim==4:
            grid=vdb.Vec3SGrid(background=(0,0,0))
            grid.copyFromArray(np.ascontiguousarray(data),tolerance=(.0001,.0001,.0001))
        else:
            grid=vdb.FloatGrid(background=0)
            grid.copyFromArray(np.ascontiguousarray(data),tolerance=.0001)
        grid.name=name
        grid.transform=transform
        grids.append(grid)
    vdb.write(str(ROOT/'07_Data/FieldPaint.vdb'),grids=grids)
    write('04_Validation/field_cache.json',{'native_density_preserved':True,'density_voxel':.0165,
          'density_active_voxels':density.activeVoxelCount(),'style_voxel':.0495,'surface_mesh_overlay':False})


def light(scene,index):
    """Synchronize actual sunlight and every material's corresponding discrete visibility channel."""
    direction=Vector(SUNS[index]).normalized()
    for obj in scene.objects:
        if obj.type=='LIGHT' and obj.data.type=='SUN' and obj.data.energy>1:
            obj.rotation_euler=(-direction).to_track_quat('-Z','Y').to_euler()
        if obj.type not in ['MESH','VOLUME']:continue
        for material in obj.data.materials:
            tree=material.node_tree
            for socket,value in zip(tree.nodes['Editable sun direction; cache preset must correspond'].inputs,direction):socket.default_value=value
            selected=tree.nodes['Selected sunlight visibility']
            for link in list(selected.inputs[0].links):tree.links.remove(link)
            tree.links.new(tree.nodes['Cache channels Sun0 Sun1 Sun2'].outputs[index],selected.inputs[0])


def render(method,view,revision='R1',sun=0):
    """Capture registered controls with unchanged prior camera, light, sampling and exposure settings."""
    scene=bpy.data.scenes[method]
    for window in bpy.context.window_manager.windows:
        window.scene=scene
    light(scene,sun)
    direction=Vector((0,-1,.18))
    target=Vector((0,0,4.2))
    scale=14.2
    if view=='Close':
        direction=Vector((-.5,-1,.25));target=Vector((.5,-.5,5.3));scale=4.5
    if view=='Edge':target=Vector((-.7,0,8));scale=4.8
    if view=='Side':direction=Vector((.85,-.45,.2))
    scene.camera.location=target+direction.normalized()*26
    scene.camera.rotation_euler=(target-scene.camera.location).to_track_quat('-Z','Y').to_euler()
    scene.camera.data.ortho_scale=scale
    folder=ROOT/'02_Renders'/revision
    folder.mkdir(exist_ok=True)
    label=method+'_'+view+'_L'+str(sun)
    scene.render.filepath=str(folder/(label+'.png'))
    bpy.ops.render.render(write_still=True,scene=scene.name)
    write('02_Renders/'+revision+'/'+label+'.json',{'scene':method,'view':view,'sun':sun,'camera':list(scene.camera.location),
          'target':list(target),'scale':scale,'view_transform':scene.view_settings.view_transform,'exposure':scene.view_settings.exposure,
          'resolution':[scene.render.resolution_x,scene.render.resolution_y],'volume_samples':scene.eevee.volumetric_samples,
          'volume_tile':scene.eevee.volumetric_tile_size,'compositor':bool(scene.compositing_node_group)})
    print('REFINEMENT_RENDERED',label,flush=True)
