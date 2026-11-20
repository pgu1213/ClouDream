"""Blender MCP entry points for isolated C lighting refinement trials."""

exec(compile(open('D:/Dev/ClouDream/Tools/GeminiReview/build_c_deferred.py', encoding='utf-8').read(),
             'build_c_deferred.py', 'exec'))

ROOT = Path('D:/AI/Codex/CloudC_Refinement_2026-11-11')
BASE = Path('D:/AI/Codex/CloudC_DeferredPaint_2026-11-07')


def set_light(scene, index):
    """Synchronize cached artist lighting for both volume and lighting-only surface controls."""
    direction = Vector(SUNS[index]).normalized()
    for obj in scene.objects:
        if obj.type == 'LIGHT' and obj.data.type == 'SUN' and obj.data.energy > 1:
            obj.rotation_euler = (-direction).to_track_quat('-Z', 'Y').to_euler()
        if obj.type not in ['VOLUME', 'MESH'] or not obj.data.materials:
            continue
        tree = obj.data.materials[0].node_tree
        node = tree.nodes.get('Editable sun direction; cache preset must correspond')
        if node is None:
            continue
        for socket, value in zip(node.inputs, direction):
            socket.default_value = value
        selected = tree.nodes['Selected sunlight visibility']
        for link in list(selected.inputs[0].links):
            tree.links.remove(link)
        tree.links.new(tree.nodes['Cache channels Sun0 Sun1 Sun2'].outputs[index], selected.inputs[0])


def clone(name, source_name='C_PaintedVolume'):
    """Duplicate the asset, collections, camera, materials and compositor with explicit layer isolation."""
    source = bpy.data.scenes[source_name]
    scene = source.copy()
    scene.name = name
    scene.use_fake_user = True
    objects = {}
    for obj in source.objects:
        duplicate = obj.copy()
        if obj.data:
            duplicate.data = obj.data.copy()
        objects[obj] = duplicate
        if obj.type == 'VOLUME':
            duplicate.data.filepath = bpy.path.abspath(obj.data.filepath)
            materials = [material.copy() for material in obj.data.materials]
            duplicate.data.materials.clear()
            for material in materials:
                duplicate.data.materials.append(material)
    for obj, duplicate in objects.items():
        if obj.parent in objects:
            duplicate.parent = objects[obj.parent]
    for obj in list(scene.collection.objects):
        scene.collection.objects.unlink(obj)
    for collection in list(scene.collection.children):
        scene.collection.children.unlink(collection)
    for obj in source.collection.objects:
        scene.collection.objects.link(objects[obj])
    for collection in source.collection.children:
        copied = bpy.data.collections.new(name + '_' + collection.name)
        scene.collection.children.link(copied)
        for obj in collection.objects:
            copied.objects.link(objects[obj])
        for layer in scene.view_layers:
            excluded = source.view_layers[layer.name].layer_collection.children[collection.name].exclude
            layer.layer_collection.children[copied.name].exclude = excluded
    scene.camera = objects[source.camera]
    scene.world = source.world.copy()
    scene.compositing_node_group = source.compositing_node_group.copy()
    for node in scene.compositing_node_group.nodes:
        if node.type == 'R_LAYERS':
            node.scene = scene
    for layer in scene.view_layers:
        layer.update()
        assert sum(obj.type == 'VOLUME' for obj in layer.objects) == 1
    return scene


def pack_fields():
    """Write two proxy caches, preserving the original proxy density exactly."""
    meta = json.loads((ROOT / '04_Validation/high_field_contract.json').read_text())
    voxel = meta['voxel'][0]
    matrix = np.eye(4)
    matrix[0, 0] = voxel
    matrix[1, 1] = voxel
    matrix[2, 2] = voxel
    matrix[3, :3] = np.array(meta['minimum']) + voxel * .5
    transform = vdb.createLinearTransform(matrix=matrix.tolist())
    original = str(BASE / '07_Data/C_PaintLighting.vdb')
    records = []
    for mode in ['high', 'nested']:
        grids = [vdb.read(original, name) for name in ['density', 'mt_brush', 'cp_dry']]
        for suffix, grid_name in [('n', 'cp_dry_normal'), ('v', 'cp_dry_visibility')]:
            values = np.load(ROOT / '07_Data' / (mode + '_' + suffix + '.npy'), mmap_mode='r')
            grid = vdb.Vec3SGrid(background=(0, 0, 0))
            grid.name = grid_name
            grid.transform = transform
            grid.copyFromArray(values.astype(np.float32), tolerance=(.0001, .0001, .0001))
            grids.append(grid)
        path = ROOT / '07_Data' / ('C_' + mode + '.vdb')
        vdb.write(str(path), grids=grids)
        records.append(dict(mode=mode, file=str(path), bytes=path.stat().st_size,
                            lighting_voxel=voxel, original_proxy_density_unchanged=True))
        print('PACKED', mode, path.stat().st_size, flush=True)
    write('04_Validation/field_caches.json', records)


def build():
    """Make one-variable resolution and hierarchy controls plus a bright-plane lighting control."""
    for name, mode in [('C_High', 'high'), ('C_Nested', 'nested')]:
        scene = clone(name)
        proxy = next(obj for obj in scene.objects if obj.type == 'VOLUME' and 'ShadingProxy' in obj.name)
        proxy.data.filepath = str(ROOT / '07_Data' / ('C_' + mode + '.vdb'))
        scene['experiment'] = mode
    scene = clone('C_LightRange', 'C_Nested')
    proxy = next(obj for obj in scene.objects if obj.type == 'VOLUME' and 'ShadingProxy' in obj.name)
    tree = proxy.data.materials[0].node_tree
    tree.nodes['Half Lambert gain'].inputs[1].default_value = .63
    tree.nodes['Half Lambert bias'].inputs[1].default_value = .37
    scene['experiment'] = 'Nested plus stronger directional range, anchored maximum remains 1'
    scene = clone('C_WarmShoulder', 'C_Nested')
    set_palette(scene.compositing_node_group.nodes['Post-integration art palette'], [
        (.08, (.035, .052, .15, 1)), (.29, (.075, .115, .27, 1)),
        (.43, (.15, .23, .43, 1)), (.57, (.28, .34, .54, 1)),
        (.72, (.74, .55, .43, 1)), (.83, (.90, .71, .51, 1)),
        (.93, (.99, .89, .70, 1)), (.995, (1, .96, .82, 1))])
    scene['experiment'] = 'Nested plus wider warm highlight palette, original directional mapping'
    bpy.ops.wm.save_as_mainfile(filepath='D:/Dev/ClouDream/.utmp/C_Nov11_Study.blend')
    print('NOV11_TRIALS_READY', flush=True)


def capture_first():
    """Render identical views before drawing conclusions about detail or frontal-light contrast."""
    for name in ['C_High', 'C_Nested', 'C_LightRange', 'C_WarmShoulder']:
        for view in ['Front', 'Close', 'Edge', 'Side']:
            render(name, view, 'Trials', 0)
        render(name, 'Front', 'Trials', 2)
        render(name, 'Close', 'Trials', 2)
    bpy.ops.wm.save_as_mainfile(filepath='D:/Dev/ClouDream/.utmp/C_Nov11_Study.blend')


def baseline():
    """Save a private working copy and capture a fresh R4 control without touching the delivery."""
    for obj in bpy.context.scene.objects:
        if obj.type == 'VOLUME':
            obj.data.filepath = bpy.path.abspath(obj.data.filepath)
    bpy.ops.wm.save_as_mainfile(filepath='D:/Dev/ClouDream/.utmp/C_Nov11_Control.blend')
    render('C_PaintedVolume', 'Front', 'Baseline', 0)
    render('C_PaintedVolume', 'Close', 'Baseline', 0)
    bpy.ops.wm.save_as_mainfile(filepath='D:/Dev/ClouDream/.utmp/C_Nov11_Control.blend')


def shallow_trial():
    """Test whether depth averaging, rather than field spacing, limits visible brush edges."""
    scene = clone('C_Shallow', 'C_Nested')
    proxy = next(obj for obj in scene.objects if obj.type == 'VOLUME' and 'ShadingProxy' in obj.name)
    tree = proxy.data.materials[0].node_tree
    tree.nodes['Shallow lighting moment shell only; native opacity unchanged'].inputs[1].default_value = 6.0
    scene['experiment'] = 'Nested with proxy extinction/emission gain6 instead of1.8; fine density unchanged'
    for view in ['Front', 'Close', 'Edge', 'Side']:
        render('C_Shallow', view, 'Trials', 0)
    render('C_Shallow', 'Front', 'Trials', 2)
    bpy.ops.wm.save_as_mainfile(filepath='D:/Dev/ClouDream/.utmp/C_Nov11_Study.blend')


def surface_trial():
    """Test surface lighting moments without putting a hard mesh into the output opacity."""
    scene = clone('C_SurfaceLight', 'C_Nested')
    proxy = next(obj for obj in scene.objects if obj.type == 'VOLUME' and 'ShadingProxy' in obj.name)
    collection = proxy.users_collection[0]
    material = proxy.data.materials[0].copy()
    data = np.load(ROOT / '07_Data/surface_proxy.npz')
    mesh = bpy.data.meshes.new('C_OnlyLightingGuide')
    mesh.from_pydata(data['points'].tolist(), [], data['triangles'].tolist())
    mesh.update()
    for name, key in [('cp_dry_normal', 'normal'), ('cp_dry_visibility', 'visibility')]:
        attribute = mesh.attributes.new(name=name, type='FLOAT_VECTOR', domain='POINT')
        attribute.data.foreach_set('vector', np.ascontiguousarray(data[key], dtype=np.float32).ravel())
    obj = bpy.data.objects.new('C_LightingGuide_NotOpacity', mesh)
    collection.objects.link(obj)
    obj.parent = proxy.parent
    mesh.materials.append(material)
    collection.objects.unlink(proxy)
    tree = material.node_tree
    tree.nodes['Soft overlapping3D patch normal'].attribute_name = 'cp_dry_normal'
    tree.nodes['Three discrete sun visibility caches'].attribute_name = 'cp_dry_visibility'
    output = next(node for node in tree.nodes if node.type == 'OUTPUT_MATERIAL')
    for socket in output.inputs:
        for link in list(socket.links):
            tree.links.remove(link)
    emission = tree.nodes.new('ShaderNodeEmission')
    emission.name = 'Lighting moments only; mesh never supplies output opacity'
    emission.inputs['Strength'].default_value = 1
    tree.links.new(tree.nodes['Optical moments: light, brush, unit carrier'].outputs[0], emission.inputs['Color'])
    tree.links.new(emission.outputs[0], output.inputs['Surface'])
    for view in ['Front', 'Close', 'Edge', 'Side']:
        render('C_SurfaceLight', view, 'Surface', 0)
    render('C_SurfaceLight', 'Front', 'Surface', 2)
    bpy.ops.wm.save_as_mainfile(filepath='D:/Dev/ClouDream/.utmp/C_Nov11_Study.blend')


def pack_lite():
    """Measure a smaller cache option by filtering the completed high-resolution nested field."""
    source = str(BASE / '07_Data/C_PaintLighting.vdb')
    reference = vdb.read(source, 'cp_dry_normal')
    grids = [vdb.read(source, name) for name in ['density', 'mt_brush', 'cp_dry']]
    for suffix, name in [('n', 'cp_dry_normal'), ('v', 'cp_dry_visibility')]:
        values = np.load(ROOT / '07_Data' / ('nested_' + suffix + '.npy'), mmap_mode='r')
        shape = values.shape
        filtered = values.reshape(shape[0] // 2, 2, shape[1] // 2, 2, shape[2] // 2, 2, 3).mean(axis=(1, 3, 5), dtype=np.float32)
        if suffix == 'n':
            filtered /= np.maximum(np.linalg.norm(filtered, axis=-1, keepdims=True), 1e-7)
        grid = vdb.Vec3SGrid(background=(0, 0, 0))
        grid.name = name
        grid.transform = reference.transform
        grid.copyFromArray(filtered, tolerance=(.0001, .0001, .0001))
        grids.append(grid)
    path = ROOT / '07_Data/C_nested_lite.vdb'
    vdb.write(str(path), grids=grids)
    write('04_Validation/lite_contract.json', dict(file=str(path), bytes=path.stat().st_size,
          field_voxel=.0495, method='2x2x2 box-filtered .02475m nested field, normals renormalized; same proxy density',
          limits='Quality must be judged from fresh renders; smaller file is not measured GPU performance.'))
    print('LITE_CACHE_READY', path.stat().st_size, flush=True)


def lite_trial(source='C_Nested'):
    """Compare only the lighting cache resolution against the currently strongest full-resolution shader."""
    scene = clone('C_Lite', source)
    proxy = next(obj for obj in scene.objects if obj.type == 'VOLUME' and 'ShadingProxy' in obj.name)
    proxy.data.filepath = str(ROOT / '07_Data/C_nested_lite.vdb')
    for view in ['Front', 'Close', 'Edge']:
        render('C_Lite', view, 'Lite', 0)
    render('C_Lite', 'Front', 'Lite', 2)
    bpy.ops.wm.save_as_mainfile(filepath='D:/Dev/ClouDream/.utmp/C_Nov11_Study.blend')
