"""Blender MCP source adapters and topology checks for varied cloud shapes."""

import sys
sys.path.insert(0, 'D:/Dev/ClouDream/Tools/GeminiReview')
from cloud_suite_config import ROOT, STYLE, style_hash
import bpy
import bmesh
import numpy as np
import openvdb as vdb
import json
from mathutils import Matrix, Vector

FORMS = [
    ('S01', 'Small', 'Compact puff', 3.0, [(-1, 0, .7, 1.1, .85, .7), (.1, .1, .7, 1.25, 1, .9), (.4, 0, 1.8, .85, .8, 1)]),
    ('S02', 'Small', 'Wind ribbon', 4.0, [(-2, 0, .7, 1.4, .65, .5), (-.6, .1, .8, 1.4, .7, .65), (.8, 0, 1, 1.2, .7, .7), (2, 0, 1.3, 1.1, .6, .6)]),
    ('S03', 'Small', 'Separated wisps', 3.5, [(-1.3, 0, .6, .9, .75, .6), (-.3, .1, 1, 1.05, .8, .8), (.6, .2, 1.5, .7, .7, .8), (2, 0, .5, .45, .45, .3)]),
    ('M01', 'Medium', 'Rising tower', 10., [(-1.8, 0, .8, 1.7, 1.1, .7), (0, 0, 1, 1.9, 1.4, 1), (.4, .1, 2.5, 1.4, 1.1, 1.4), (.1, .1, 4.1, 1.35, 1.1, 1.3), (-1.7, -.2, 2.1, 1, .9, 1.1), (1.8, .2, .9, 1.1, .9, .7)]),
    ('M02', 'Medium', 'Anvil', 12., [(-1.8, 0, .6, 1.4, 1, .6), (-.2, 0, 1, 1.5, 1.2, 1), (.1, 0, 2.6, 1, 1, 1.4), (-.3, 0, 4, 1.8, 1.2, .7), (1.5, 0, 4.1, 1.5, 1.1, .55), (-1.9, .1, 4.1, 1.5, 1, .65)]),
    ('M03', 'Medium', 'Open ring', 9., 'torus'),
    ('L01', 'Large', 'Multiple rising cells', 26., [(-3, 0, .8, 2, 1.4, .7), (-.7, 0, .8, 2.1, 1.5, .8), (1.9, 0, .7, 2.2, 1.6, .7), (-2.8, .2, 2.3, 1.5, 1.2, 1.5), (-2.5, .2, 4.1, 1.3, 1.1, 1.4), (.1, .3, 2.2, 1.7, 1.3, 1.5), (.5, .3, 4, 1.25, 1.1, 1.3), (2.2, -.2, 2.1, 1.2, 1, 1.25)]),
    ('L02', 'Large', 'Broad layered bank', 32., [(-3, 0, .8, 2.4, 1.5, .8), (0, 0, 1.1, 2.7, 1.8, 1), (3, .2, .9, 2.4, 1.5, .85), (-1.7, .2, 2.1, 1.8, 1.4, .8), (1.4, .3, 2.4, 2.1, 1.5, .7), (3.6, .3, 1.6, 1.3, 1.1, .6)]),
    ('L03', 'Large', 'Arched bridge', 22., [(-3, 0, .8, 1.2, 1.1, 1), (-2.6, 0, 2.2, 1.1, 1, 1.3), (-1.6, 0, 3.6, 1.3, 1.1, 1.1), (0, 0, 4.1, 1.5, 1.2, .9), (1.8, 0, 3.6, 1.25, 1, 1.1), (2.8, 0, 2.3, 1.1, .9, 1.3), (3.2, 0, .9, 1.4, 1.1, 1)]),
    ('T01', 'Stress', 'Suzanne foreign mesh', 10., 'suzanne'),
    ('C00', 'Control', 'Previous shape through generic baker', 10., 'previous')]


def authoring_scene():
    """Create a separate working scene so the user's R5 file remains untouched."""
    scene = bpy.data.scenes.get('CloudSuite_Sources')
    if scene is None:
        scene = bpy.data.scenes.new('CloudSuite_Sources')
    for window in bpy.context.window_manager.windows:
        window.scene = scene
    return scene


def make_lobes(lobes):
    """Construct closed ellipsoid components; only this input shape specification varies per cloud."""
    bm = bmesh.new()
    for x, y, z, sx, sy, sz in lobes:
        sphere = bmesh.ops.create_uvsphere(bm, u_segments=32, v_segments=20, radius=1)
        transform = Matrix.Translation((x, y, z)) @ Matrix.Diagonal((sx, sy, sz, 1))
        bmesh.ops.transform(bm, matrix=transform, verts=sphere['verts'])
    mesh = bpy.data.meshes.new('CloudSuite_LobeInput')
    bm.to_mesh(mesh)
    bm.free()
    return mesh


def export_form(identifier):
    """Normalize arbitrary mesh coordinates and record topology/scale independently of styling."""
    spec = next(item for item in FORMS if item[0] == identifier)
    key, category, label, world_extent, source = spec
    scene = authoring_scene()
    if isinstance(source, list):
        mesh = make_lobes(source)
        obj = bpy.data.objects.new(key + '_Input', mesh)
        scene.collection.objects.link(obj)
    elif source == 'torus':
        bpy.ops.mesh.primitive_torus_add(major_segments=96, minor_segments=24, major_radius=2.6, minor_radius=.75,
                                       rotation=(np.pi / 2, 0, .14))
        obj = bpy.context.object
        obj.name = key + '_Input'
        bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)
    elif source == 'suzanne':
        bpy.ops.mesh.primitive_monkey_add()
        obj = bpy.context.object
        obj.name = key + '_Input'
        modifier = obj.modifiers.new('Source subdivision', 'SUBSURF')
        modifier.levels = 1
        bpy.ops.object.modifier_apply(modifier=modifier.name)
    else:
        data = np.load('D:/AI/Codex/CloudMethodTournament_2026-11-07/08_Data/guide.npz')
        mesh = bpy.data.meshes.new(key + '_OldGuide')
        mesh.from_pydata(data['points'].tolist(), [], data['triangles'].tolist())
        obj = bpy.data.objects.new(key + '_Input', mesh)
        scene.collection.objects.link(obj)
    adapt_object(obj, key, category, label, world_extent, isinstance(source, list))


def adapt_object(obj, key, category, label, world_extent, unite_components=False):
    """Normalize any evaluated mesh and enforce a finite, oriented, closed-volume input contract."""
    import re
    if not re.fullmatch(r'[A-Za-z0-9_]+', key):
        raise ValueError('Asset identifier must be a simple name inside the suite data folder')
    bpy.context.view_layer.objects.active = obj
    obj.select_set(True)
    points = np.array([tuple(obj.matrix_world @ vertex.co) for vertex in obj.data.vertices])
    if len(points) < 4 or not np.isfinite(points).all():
        raise ValueError(key + ': finite volumetric mesh input required')
    center = (points.min(0) + points.max(0)) * .5
    extent = float(np.ptp(points, axis=0).max())
    if extent < 1e-6:
        raise ValueError(key + ': degenerate source extent')
    normalized = (points - center) * (STYLE['canonical_extent'] / extent)
    obj.data.vertices.foreach_set('co', normalized.astype(np.float32).ravel())
    obj.matrix_world = Matrix.Identity(4)
    if unite_components:
        obj.data.remesh_voxel_size = .07
        bpy.ops.object.voxel_remesh()
        smooth = obj.modifiers.new('Common union surface relaxation', 'SMOOTH')
        smooth.factor = .6
        smooth.iterations = 3
        bpy.ops.object.modifier_apply(modifier=smooth.name)
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    boundary = [edge for edge in bm.edges if edge.is_boundary]
    repaired_edges = len(boundary)
    if boundary:
        bmesh.ops.holes_fill(bm, edges=boundary, sides=0)
    bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
    remaining = sum(not edge.is_manifold for edge in bm.edges)
    bm.to_mesh(obj.data)
    bm.free()
    if remaining:
        raise ValueError(key + ': input is not a closed two-manifold after explicit boundary repair')
    obj.data.calc_loop_triangles()
    points = np.array([tuple(vertex.co) for vertex in obj.data.vertices], dtype=np.float32)
    normals = np.array([tuple(vertex.normal) for vertex in obj.data.vertices], dtype=np.float32)
    faces = np.array([tuple(face.vertices) for face in obj.data.loop_triangles], dtype=np.int32)
    triangles = points[faces]
    areas = np.linalg.norm(np.cross(triangles[:, 1] - triangles[:, 0], triangles[:, 2] - triangles[:, 0]), axis=1) * .5
    signed_volume = float(np.sum(np.sum(triangles[:, 0] * np.cross(triangles[:, 1], triangles[:, 2]), axis=1)) / 6)
    if abs(signed_volume) < 1e-4:
        raise ValueError(key + ': closed volume too small; an open sheet cannot be silently treated as a cloud solid')
    folder = ROOT / '07_Data' / key
    folder.mkdir(exist_ok=True)
    np.savez_compressed(folder / 'guide.npz', points=points, normals=normals, triangles=faces)
    contract = dict(id=key, category=category, label=label, world_extent=world_extent,
                    world_scale=world_extent / STYLE['canonical_extent'], original_center=center.tolist(),
                    original_extent=extent, canonical_bounds=[points.min(0).tolist(), points.max(0).tolist()],
                    source_vertices=len(points), triangles=len(faces), surface_area=float(areas.sum()),
                    signed_volume=signed_volume,
                    boundary_edges_repaired=repaired_edges, non_manifold_edges=remaining,
                    style_sha256=style_hash(), style_overrides={}, source_type='evaluated_mesh',
                    warning='Boundary repair changes open input geometry; thin details require voxel-resolution validation')
    (folder / 'source.json').write_text(json.dumps(contract, indent=2))
    obj.hide_render = True
    obj.select_set(False)
    print('SOURCE_READY', key, len(points), 'repair', repaired_edges, flush=True)


def export_existing_object(object_name, identifier, world_extent=10.):
    """Export a user-selected foreign mesh with evaluated modifiers and world transforms applied."""
    original = bpy.data.objects[object_name]
    if original.type != 'MESH':
        raise TypeError('Convert the selected source to a mesh before exporting')
    if world_extent <= 0:
        raise ValueError('Physical cloud extent must be positive')
    depsgraph = bpy.context.evaluated_depsgraph_get()
    evaluated = original.evaluated_get(depsgraph)
    mesh = bpy.data.meshes.new_from_object(evaluated, depsgraph=depsgraph)
    duplicate = bpy.data.objects.new(identifier + '_Input', mesh)
    duplicate.matrix_world = original.matrix_world.copy()
    authoring_scene().collection.objects.link(duplicate)
    adapt_object(duplicate, identifier, 'Custom', original.name, float(world_extent))
    export_sdf(identifier)
    return ROOT / '07_Data' / identifier


def export_sdf(identifier):
    """Bake a fresh signed-distance field for each guide; never reuse old cloud density or shadow caches."""
    folder = ROOT / '07_Data' / identifier
    data = np.load(folder / 'guide.npz')
    points = data['points']
    voxel = STYLE['density_voxel']
    transform = vdb.createLinearTransform(voxelSize=voxel)
    sdf = vdb.FloatGrid.createLevelSetFromPolygons(points, triangles=data['triangles'].astype(np.uint32),
                                                transform=transform, halfWidth=24)
    minimum = np.floor((points.min(0) - .32) / voxel).astype(int)
    maximum = np.ceil((points.max(0) + .32) / voxel).astype(int)
    shape = tuple(int(value) for value in maximum - minimum + 1)
    if np.prod(shape, dtype=np.int64) > 180000000:
        raise ValueError('Requested normalized SDF exceeds the explicit voxel budget')
    array = np.empty(shape, dtype=np.float32)
    sdf.copyToArray(array, ijk=tuple(int(value) for value in minimum))
    if not np.any(array < 0):
        raise ValueError(identifier + ': no closed interior was resolved in the SDF')
    np.save(folder / 'sdf.npy', array.astype(np.float16))
    meta = dict(minimum=(minimum * voxel - voxel * .5).tolist(),
                maximum=(maximum * voxel + voxel * .5).tolist(), shape=list(shape), voxel=voxel,
                sdf_negative_fraction=float(np.mean(array < 0)), sdf_halfwidth=24)
    (folder / 'grid.json').write_text(json.dumps(meta, indent=2))
    print('SDF_READY', identifier, shape, flush=True)


def bake_thickness(identifier):
    """Measure local inside-to-opposite-surface thickness without using a cloud name or ellipsoid model."""
    from mathutils.bvhtree import BVHTree
    folder = ROOT / '07_Data' / identifier
    data = np.load(folder / 'guide.npz')
    points = data['points']
    normals = data['normals']
    faces = data['triangles']
    tree = BVHTree.FromPolygons(points.tolist(), faces.tolist(), all_triangles=True)
    triangles = points[faces]
    areas = np.linalg.norm(np.cross(triangles[:, 1] - triangles[:, 0], triangles[:, 2] - triangles[:, 0]), axis=1) * .5
    volume = abs(float(np.sum(np.sum(triangles[:, 0] * np.cross(triangles[:, 1], triangles[:, 2]), axis=1))) / 6)
    fallback = float(np.clip(6 * volume / areas.sum(), .15, 4.))
    thickness = np.empty(len(points), dtype=np.float32)
    misses = 0
    for index, (point, normal) in enumerate(zip(points, normals)):
        direction = -Vector(normal).normalized()
        location, hit_normal, face_index, distance = tree.ray_cast(Vector(point) + direction * .003, direction, 20.)
        if location is None or distance < .005:
            thickness[index] = fallback
            misses += 1
        else:
            thickness[index] = distance + .003
    np.save(folder / 'thickness.npy', thickness)
    contract = dict(samples=len(points), misses=misses, fallback=fallback,
                    thickness_quantiles=np.quantile(thickness, [.01, .1, .5, .9, .99]).tolist(),
                    below_four_density_voxels=float(np.mean(thickness < STYLE['density_voxel'] * 4)),
                    method='Inward vertex-normal BVH ray to opposite surface; misses use global6V/A and are reported',
                    limitation='Sampled vertex-normal thickness is not a proof that every local feature is resolved')
    (folder / 'thickness.json').write_text(json.dumps(contract, indent=2))
    print('GEOMETRY_THICKNESS_READY', identifier, misses, flush=True)
