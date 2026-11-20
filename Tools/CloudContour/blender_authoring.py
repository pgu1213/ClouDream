"""Blender MCP authoring: simplify a unified contour surface, retain real LOD meshes, and bake their signed distance."""
import bpy
import bmesh
import json
import math
from pathlib import Path
import numpy as np
from mathutils import Vector
from mathutils.bvhtree import BVHTree

ROOT=Path('D:/AI/Codex/CloudContourDetail_2026-11-12')
JOBS=[]


def ensure_scene():
    """Keep the startup scene untouched and create a separate neutral mesh-authoring scene."""
    scene=bpy.data.scenes.get('CloudContourStudy')
    if scene is None:
        scene=bpy.data.scenes.new('CloudContourStudy')
    bpy.context.window.scene=scene
    return scene


def triangles(mesh):
    """Return explicit triangle indices for export and independent silhouette measurements."""
    mesh.calc_loop_triangles()
    return np.asarray([tuple(t.vertices) for t in mesh.loop_triangles],dtype=np.int32)


def simplify(obj,budget):
    """Spend a bounded triangle budget on a single joined surface, avoiding hundreds of independent puff draw objects."""
    bpy.context.view_layer.objects.active=obj
    for selected in list(bpy.context.selected_objects):
        selected.select_set(False)
    obj.select_set(True)
    current=len(triangles(obj.data))
    modifier_type=next(i.identifier for i in bpy.ops.object.modifier_add.get_rna_type().properties['type'].enum_items if i.identifier=='DECIMATE')
    modifier=obj.modifiers.new('Silhouette budget',modifier_type)
    modifier.ratio=min(1,budget/current)
    modifier.use_collapse_triangulate=True
    bpy.ops.object.modifier_apply(modifier=modifier.name)
    bm=bmesh.new()
    bm.from_mesh(obj.data)
    bmesh.ops.recalc_face_normals(bm,faces=list(bm.faces))
    if bm.calc_volume(signed=True)<0:
        bmesh.ops.reverse_faces(bm,faces=list(bm.faces))
    bm.to_mesh(obj.data)
    bm.free()
    for polygon in obj.data.polygons:
        polygon.use_smooth=True
    obj.data.update()
    obj.data.validate(clean_customdata=True)


def build(variant,source):
    """Create LOD0/1/2, remove only tiny disconnected extraction debris, and retain exact geometry for SDF baking."""
    scene=ensure_scene()
    folder=ROOT/'03_Authoring'/variant/source
    recipe=json.loads((folder/'recipe.json').read_text(encoding='utf-8'))
    data=np.load(folder/'surface.npz')
    mesh=bpy.data.meshes.new(variant+'_'+source+'_UnifiedSurface')
    mesh.from_pydata(data['vertices'].tolist(),[],data['faces'].tolist())
    mesh.update()
    bm=bmesh.new()
    bm.from_mesh(mesh)
    bmesh.ops.remove_doubles(bm,verts=list(bm.verts),dist=.00001)
    unseen=set(bm.faces)
    components=[]
    while unseen:
        start=unseen.pop()
        component=[start]
        stack=[start]
        while stack:
            face=stack.pop()
            for edge in face.edges:
                for neighbor in edge.link_faces:
                    if neighbor in unseen:
                        unseen.remove(neighbor)
                        component.append(neighbor)
                        stack.append(neighbor)
        components.append(component)
    largest=max(len(c) for c in components)
    debris=[face for component in components if len(component)<max(24,largest*.0008) for face in component]
    if debris:
        # Entire disconnected components are removed; no retained surface is cut open.
        for face in debris:
            bm.faces.remove(face)
        loose=[vertex for vertex in bm.verts if not vertex.link_faces]
        for vertex in loose:
            bm.verts.remove(vertex)
    bmesh.ops.recalc_face_normals(bm,faces=list(bm.faces))
    bm.to_mesh(mesh)
    bm.free()
    mesh.update()
    obj=bpy.data.objects.new(variant+'_'+source+'_LOD0',mesh)
    scene.collection.objects.link(obj)
    simplify(obj,recipe['target_triangles'])
    vertices=np.asarray([tuple(v.co) for v in obj.data.vertices],dtype=np.float32)
    faces=triangles(obj.data)
    tree=BVHTree.FromPolygons(vertices.tolist(),faces.tolist(),all_triangles=True)
    rng=np.random.default_rng(1184)
    sample=data['vertices'][rng.choice(len(data['vertices']),min(6000,len(data['vertices'])),replace=False)]
    distances=[tree.find_nearest(Vector(point))[3] for point in sample]
    budgets=[recipe['target_triangles'],recipe['target_triangles']//2,recipe['target_triangles']//4]
    lods=[obj]
    for lod in [1,2]:
        other=bpy.data.objects.new(variant+'_'+source+'_LOD'+str(lod),obj.data.copy())
        scene.collection.objects.link(other)
        simplify(other,budgets[lod])
        other.hide_render=True
        other.hide_set(True)
        lods.append(other)
    records=[]
    for lod,item in enumerate(lods):
        bm=bmesh.new()
        bm.from_mesh(item.data)
        records.append(dict(lod=lod,triangles=len(triangles(item.data)),vertices=len(item.data.vertices),
            boundary_edges=sum(edge.is_boundary for edge in bm.edges),nonmanifold_edges=sum(not edge.is_manifold for edge in bm.edges),
            signed_volume=bm.calc_volume(signed=True)))
        bm.free()
        np.savez_compressed(folder/f'LOD{lod}.npz',vertices=np.asarray([tuple(v.co) for v in item.data.vertices],dtype=np.float32),faces=triangles(item.data))
        for selected in list(bpy.context.selected_objects):
            selected.select_set(False)
        item.hide_set(False)
        item.select_set(True)
        bpy.context.view_layer.objects.active=item
        export_folder=ROOT/'04_Blender/Models'/variant
        export_folder.mkdir(parents=True,exist_ok=True)
        bpy.ops.export_scene.gltf(filepath=str(export_folder/(source+'_LOD'+str(lod)+'.glb')),use_selection=True,use_active_scene=True,export_apply=True)
        if lod>0:
            item.hide_set(True)
    records.append(dict(sampled_surface_error_max=float(max(distances)),sampled_surface_error_p95=float(np.percentile(distances,95))))
    (folder/'mesh_metrics.json').write_text(json.dumps(records,indent=2),encoding='utf-8')
    for item in lods:
        item.location.x=['S02','M01','L02'].index(source)*13
        item.location.y=['Balanced','Dense'].index(variant)*10
    JOBS.append(dict(folder=folder,tree=tree,recipe=recipe,index=0,total=int(np.prod(recipe['dimensions'])),
        values=np.empty(int(np.prod(recipe['dimensions'])),dtype=np.float32)))
    print(variant,source,'mesh',records,flush=True)
    return records


def tick():
    """Bake exact ray-parity signs; nearest-face normals alone are invalid in deep concave contour pockets."""
    if not JOBS:
        (ROOT/'03_Authoring/sdf_complete.json').write_text(json.dumps(dict(complete=True)),encoding='utf-8')
        return None
    job=JOBS[0]
    recipe=job['recipe']
    width,height,depth=recipe['dimensions']
    minimum=recipe['minimum']
    pitch=recipe['pitch']
    stop=min(job['index']+20000,job['total'])
    ray_direction=Vector((.93017,.23173,.28439)).normalized()
    for index in range(job['index'],stop):
        x=index%width
        y=(index//width)%height
        z=index//(width*height)
        point=Vector((minimum[0]+(x+.5)*pitch[0],minimum[1]+(y+.5)*pitch[1],minimum[2]+(z+.5)*pitch[2]))
        nearest,normal,face,distance=job['tree'].find_nearest(point)
        ray_origin=point.copy()
        crossings=0
        for crossing in range(128):
            hit,hit_normal,hit_face,hit_distance=job['tree'].ray_cast(ray_origin,ray_direction,40)
            if hit is None:
                break
            crossings+=1
            ray_origin=hit+ray_direction*.0001
        if crossings==128:
            raise RuntimeError('Mesh parity exceeded safe crossing budget')
        sign=1
        if crossings%2:
            sign=-1
        job['values'][index]=distance*sign
    job['index']=stop
    if stop==job['total']:
        job['values'].astype('<f4').tofile(job['folder']/'mesh_sdf.f32')
        JOBS.pop(0)
    progress=[dict(variant=j['recipe']['variant'],source=j['recipe']['source'],done=j['index'],total=j['total']) for j in JOBS]
    (ROOT/'03_Authoring/sdf_progress.json').write_text(json.dumps(progress),encoding='utf-8')
    return .02


def begin_bake():
    """Start the asynchronous, real low-poly-mesh voxelization after all authoring variants exist."""
    if not bpy.app.timers.is_registered(tick):
        bpy.app.timers.register(tick,first_interval=.1)
