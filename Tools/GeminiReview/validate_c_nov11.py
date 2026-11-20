"""Verify native optical coverage, layer isolation and exact density preservation."""

exec(compile(open('D:/Dev/ClouDream/Tools/GeminiReview/build_c_nov11.py', encoding='utf-8').read(),
             'build_c_nov11.py', 'exec'))
import hashlib


def grid_hash(grid):
    """Hash every voxel in the active bounding box in bounded memory slabs."""
    minimum, maximum = grid.evalActiveVoxelBoundingBox()
    shape = np.array(maximum) - minimum + 1
    digest = hashlib.sha256()
    for start in range(0, int(shape[2]), 12):
        slab = np.zeros((int(shape[0]), int(shape[1]), min(12, int(shape[2]) - start)), dtype=np.float32)
        grid.copyToArray(slab, ijk=(minimum[0], minimum[1], minimum[2] + start))
        digest.update(slab.tobytes())
    return dict(bounds=[list(minimum), list(maximum)], active=grid.activeVoxelCount(), sha256=digest.hexdigest())


def density_audit():
    """Confirm both experimental caches contain identical original proxy density values."""
    original = grid_hash(vdb.read(str(BASE / '07_Data/C_PaintLighting.vdb'), 'density'))
    records = {}
    for name in ['high', 'nested']:
        current = grid_hash(vdb.read(str(ROOT / '07_Data' / ('C_' + name + '.vdb')), 'density'))
        assert original == current
        records[name] = current
    write('04_Validation/proxy_density_exact.json', dict(original=original, trials=records, exact=True))
    print('PROXY_DENSITY_ALL_VOXELS_IDENTICAL', flush=True)


def alpha_render(scene, path):
    """Read scene-linear native FineOpacity alpha independently of the final color composite."""
    tree = scene.compositing_node_group
    output = next(node for node in tree.nodes if node.type == 'GROUP_OUTPUT')
    previous = output.inputs[0].links[0].from_socket
    fine = next(node for node in tree.nodes if node.type == 'R_LAYERS' and node.layer == 'CP_FineOpacity')
    tree.links.new(fine.outputs['Image'], output.inputs[0])
    scene.render.image_settings.file_format = 'OPEN_EXR'
    scene.render.image_settings.color_depth = '32'
    scene.render.filepath = str(path)
    bpy.ops.render.render(write_still=True, scene=scene.name)
    image = bpy.data.images.load(str(path), check_existing=False)
    alpha = np.array(image.pixels[:], dtype=np.float32).reshape(image.size[1], image.size[0], 4)[..., 3].copy()
    bpy.data.images.remove(image)
    tree.links.new(previous, output.inputs[0])
    scene.render.image_settings.file_format = 'PNG'
    scene.render.image_settings.color_depth = '8'
    return alpha


def audit(name):
    """Compare the selected candidate with R4 at the registered Edge camera and inspect layer contracts."""
    scene = bpy.data.scenes[name]
    render(name, 'Edge', 'Validation', 0)
    control = bpy.data.scenes['C_PaintedVolume']
    control.camera.location = scene.camera.location
    control.camera.rotation_euler = scene.camera.rotation_euler
    control.camera.data.ortho_scale = scene.camera.data.ortho_scale
    for window in bpy.context.window_manager.windows:
        window.scene = control
    before = alpha_render(control, ROOT / '07_Data/R4_native_alpha.exr')
    for window in bpy.context.window_manager.windows:
        window.scene = scene
    after = alpha_render(scene, ROOT / '07_Data/selected_native_alpha.exr')
    delta = np.abs(before - after)
    layers = []
    for layer in scene.view_layers:
        layer.update()
        entries = [(obj.name, obj.type) for obj in layer.objects if obj.type in ['VOLUME', 'MESH']]
        assert len(entries) == 1
        layers.append(dict(layer=layer.name, render_objects=entries))
    sources = [(node.scene.name, node.layer) for node in scene.compositing_node_group.nodes if node.type == 'R_LAYERS']
    assert all(source[0] == scene.name for source in sources)
    write('04_Validation/' + name + '_optical_audit.json', dict(
        scene=name, view='Edge', alpha_pixel_identical=bool(np.array_equal(before, after)),
        mean_alpha_difference=float(delta.mean()), maximum_alpha_difference=float(delta.max()),
        alpha_range=[float(after.min()), float(after.max())], layers=layers, compositor_sources=sources,
        limits='Exact camera alpha only. Does not prove same perceived softness or temporal stability.'))
    print('SELECTED_OPTICAL_AUDIT', name, float(delta.max()), flush=True)
