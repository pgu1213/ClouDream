"""Refine the two strongest independent routes after visual comparison, through Blender MCP."""

exec(compile(open('D:/Dev/ClouDream/Tools/GeminiReview/build_method_tournament.py', encoding='utf-8').read(), 'build_method_tournament.py', 'exec'))


def continuous_noise(x, y, z, seed):
    """Evaluate continuous quintic value noise without block expansion or nearest-cell color steps."""
    axes = [x, y, z]
    integers = []
    fractions = []
    for axis in axes:
        floor = np.floor(axis)
        integers.append(floor.astype(np.int64).astype(np.uint32))
        t = (axis-floor).astype(np.float32)
        fractions.append(t*t*t*(t*(t*6-15)+10))
    result = np.zeros(np.broadcast_shapes(x.shape, y.shape, z.shape), dtype=np.float32)
    constants = [np.uint32(73856093), np.uint32(19349663), np.uint32(83492791)]
    for dx in range(2):
        for dy in range(2):
            for dz in range(2):
                hashed = np.uint32(seed)
                weight = 1.0
                for axis, offset in enumerate([dx, dy, dz]):
                    hashed = hashed ^ ((integers[axis]+np.uint32(offset))*constants[axis])
                    if offset:
                        weight = weight*fractions[axis]
                    else:
                        weight = weight*(1-fractions[axis])
                hashed = hashed ^ (hashed >> np.uint32(13))
                hashed = hashed*np.uint32(1274126177)
                hashed = hashed ^ (hashed >> np.uint32(16))
                result += (hashed & np.uint32(0x00ffffff)).astype(np.float32)/16777215*weight
    return result


def bake_broad_density():
    """Replace isotropic micro-beads with a continuous anisotropic billow field on the same guide SDF."""
    guide = np.load(ROOT/'08_Data/guide.npz')
    points = guide['points']
    triangles = guide['triangles'].astype(np.uint32)
    voxel = .0165
    transform = vdb.createLinearTransform(voxelSize=voxel)
    sdf = vdb.FloatGrid.createLevelSetFromPolygons(points, triangles=triangles, transform=transform, halfWidth=12)
    minimum = np.floor((points.min(axis=0)-.3)/voxel).astype(np.int32)
    maximum = np.ceil((points.max(axis=0)+.3)/voxel).astype(np.int32)
    shape = maximum-minimum+1
    density = vdb.FloatGrid(background=0)
    density.name = 'density'
    density.transform = transform
    density.gridClass = vdb.GridClass.FOG_VOLUME
    x = (minimum[0]+np.arange(shape[0], dtype=np.float32))[:, None, None]*voxel
    y = (minimum[1]+np.arange(shape[1], dtype=np.float32))[None, :, None]*voxel
    from mathutils import Euler
    rotation = np.array(Euler((.38, .57, .26)).to_matrix(), dtype=np.float32)
    for start in range(0, int(shape[2]), 24):
        end = min(start+24, int(shape[2]))
        distance = np.empty((int(shape[0]), int(shape[1]), end-start), dtype=np.float32)
        density_origin = (int(minimum[0]), int(minimum[1]), int(minimum[2])+start)
        sdf.copyToArray(distance, ijk=density_origin)
        z = (minimum[2]+np.arange(start, end, dtype=np.float32))[None, None, :]*voxel
        rx = rotation[0, 0]*x+rotation[0, 1]*y+rotation[0, 2]*z
        ry = rotation[1, 0]*x+rotation[1, 1]*y+rotation[1, 2]*z
        rz = rotation[2, 0]*x+rotation[2, 1]*y+rotation[2, 2]*z
        broad = continuous_noise(rx*4.0, ry*6.5, rz*4.8, 7121)
        fine = continuous_noise(rx*11, ry*15, rz*12, 7123)
        # Short broad depth variations replace the previous .085m radial kernel lattice.
        displacement = (broad-.35)*.16+(fine-.5)*.006
        envelope = np.clip((-distance+displacement+.018)/.048, 0, 1)
        envelope = envelope*envelope*(3-2*envelope)
        array = np.ascontiguousarray(envelope*36, dtype=np.float32)
        if not np.isfinite(array).all():
            raise RuntimeError('Invalid refined optical density.')
        density.copyFromArray(array, ijk=density_origin, tolerance=.0005)
    grids = [density]
    for name in ['mt_normal', 'mt_brush', 'mt_visibility']:
        grids.append(vdb.read(str(ROOT/'08_Data/MT_OpticalFields.vdb'), name))
    path = ROOT/'08_Data/MT_OpticalFields_R2.vdb'
    vdb.write(str(path), grids=grids)
    write('04_Validation/R2_density.json', {'voxel':voxel, 'active_voxels':density.activeVoxelCount(),
          'same_guide':True, 'density_changed':True, 'removed':'P10 .085m radial micro-kernel lattice',
          'replacement':'Rotated continuous broad anisotropic quintic noise; broad .16m displacement gain, fine .006m gain',
          'fade_m':.048, 'core_density':36, 'no_surface_overlay':True,
          'shadow_cache':'Must be recomputed from changed density before final evaluation'})
    print('R2_DENSITY_READY', path, flush=True)


def refined_palette(material_name, ramp_name):
    """Compress smoothly interpolated colors into wider value families and narrow irregular transitions."""
    color = bpy.data.materials[material_name].node_tree.nodes[ramp_name].color_ramp
    while len(color.elements)>1:
        color.elements.remove(color.elements[-1])
    stops = [(.05, (.045,.075,.18,1)), (.40, (.10,.17,.35,1)),
             (.45, (.13,.21,.43,1)), (.56, (.13,.21,.43,1)),
             (.61, (.32,.37,.55,1)), (.68, (.32,.37,.55,1)),
             (.72, (.86,.70,.54,1)), (.83, (.98,.82,.60,1))]
    for index, (position, value) in enumerate(stops):
        element = color.elements[0]
        if index:
            element = color.elements.new(position)
        element.position = position
        element.color = value
    color.interpolation = 'LINEAR'


def apply_refinements():
    """Install independently generated broader lighting fields and the refined optical cache in finalists."""
    attrs = np.load(ROOT/'08_Data/mesh_attributes_R2.npz')
    obj = bpy.data.scenes['A_SurfaceField'].objects['MT_PaintedHull']
    normals(obj.data, attrs['normals'])
    obj.data.attributes['MT_BrushValue'].data.foreach_set('value', attrs['value'])
    screen_obj = next(o for o in bpy.data.scenes['E_ScreenPaint'].objects if o.type=='MESH')
    normals(screen_obj.data, attrs['normals'])
    screen_obj.data.attributes['MT_BrushValue'].data.foreach_set('value', attrs['value'])
    mesh_tree = bpy.data.materials['MT_SurfacePaint'].node_tree
    mesh_tree.nodes['Small irregular tone-boundary shift'].inputs[1].default_value = .065
    mesh_tree.nodes['Keep body opaque away from grazing boundary'].inputs[1].default_value = 2.4
    refined_palette('MT_SurfacePaint', 'Cool shadow to warm paint planes')
    volume_tree = bpy.data.materials['MT_OpticalPaint'].node_tree
    volume_tree.nodes['Small tone-edge shift'].inputs[1].default_value = .065
    refined_palette('MT_OpticalPaint', 'Same art color families')
    optical_obj = next(o for o in bpy.data.scenes['C_TrueVolume'].objects if o.type=='VOLUME')
    optical_obj.data.filepath = str(ROOT/'08_Data/MT_OpticalFields_R2.vdb')
    for n in bpy.data.scenes['E_ScreenPaint'].compositing_node_group.nodes:
        if n.type=='KUWAHARA':n.inputs['Size'].default_value=6
    write('04_Validation/R2_changes.json', {'finalists':['C_TrueVolume','E_ScreenPaint'],
          'macro_local_mix':[.78,.22], 'normal_perturbation':.45, 'patch_width':[.22,.40], 'patch_aspect':[1.05,1.65],
          'brush_tone_strength':.065, 'palette':'Eight linear stops forming three broad plateaus with narrow ramps',
          'A_grazing_facing_gain':2.4, 'C_density':'Replaced micro-bead density; native .0165m remains',
          'source_material_shared':'B/D/E are record-only R1 captures; do not use their live mutated materials for R1 conclusions'})
    print('R2_REFINEMENTS_APPLIED', flush=True)


def export_refined_density():
    """Export the changed optical field at .033m for a fresh sun-path integration, with exact voxel-face bounds."""
    density = vdb.read(str(ROOT/'08_Data/MT_OpticalFields_R2.vdb'), 'density')
    minimum, maximum = density.evalActiveVoxelBoundingBox()
    minimum = np.array(minimum)
    shape = np.array(maximum)-minimum+1
    shape = ((shape+1)//2)*2
    array = np.empty(tuple(shape), dtype=np.float32)
    density.copyToArray(array, ijk=tuple(int(v) for v in minimum))
    reduced = array.reshape(int(shape[0]//2), 2, int(shape[1]//2), 2, int(shape[2]//2), 2).mean(axis=(1,3,5))
    np.savez_compressed(ROOT/'08_Data/density2_R2.npz', density=reduced.astype(np.float16))
    write('08_Data/density2_R2.json', {'minimum':((minimum-.5)*.0165).tolist(),
          'maximum':((minimum+shape-.5)*.0165).tolist(), 'shape':list(reduced.shape), 'voxel':.033})
    print('R2_DENSITY_EXPORT_READY', flush=True)


def install_refined_fields():
    """Combine the revised density, independent broad normals, and freshly integrated visibility caches."""
    path = ROOT/'08_Data/MT_OpticalFields_R2.vdb'
    density = vdb.read(str(path), 'density')
    previous = vdb.read(str(ROOT/'08_Data/MT_OpticalFields.vdb'), 'mt_brush')
    fields = np.load(ROOT/'08_Data/brush_field_R2.npz')['field'].astype(np.float32)
    visibility = np.load(ROOT/'08_Data/sun_visibility_R2.npz')['visibility'].astype(np.float32)
    grids = [density]
    for name, array in [('mt_normal',fields[...,:3]),('mt_brush',fields[...,3]),('mt_visibility',visibility)]:
        if array.ndim==4:
            grid = vdb.Vec3SGrid(background=(0,0,0))
            grid.copyFromArray(np.ascontiguousarray(array), tolerance=(.0001,.0001,.0001))
        else:
            grid = vdb.FloatGrid(background=0)
            grid.copyFromArray(np.ascontiguousarray(array), tolerance=.0001)
        grid.name = name
        grid.transform = previous.transform
        grids.append(grid)
    vdb.write(str(path), grids=grids)
    print('R2_FRESH_FIELDS_INSTALLED', flush=True)
