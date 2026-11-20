"""Blender MCP validation and delivery of the shared-policy multi-shape cloud library."""

exec(compile(open('D:/Dev/ClouDream/Tools/GeminiReview/render_cloud_suite.py', encoding='utf-8').read(),
             'render_cloud_suite.py', 'exec'))
import hashlib
import math

IDS = ['S01', 'S02', 'S03', 'M01', 'M02', 'M03', 'L01', 'L02', 'L03', 'T01', 'C00']


def shader_signature(tree):
    """Compare all actual shader parameters, excluding only analytically derived inverse physical scale."""
    nodes = []
    for node in tree.nodes:
        values = []
        for index, socket in enumerate(node.inputs):
            if socket.is_linked or not hasattr(socket, 'default_value'):
                continue
            value = socket.default_value
            if node.name == 'Inverse world-scale optical compensation' and index == 1:
                value = '1/world_scale'
            elif not isinstance(value, (str, int, float, bool)):
                try:
                    value = list(value)
                except TypeError:
                    value = str(type(value))
            values.append((index, value))
        item = dict(name=node.name, type=node.bl_idname, values=values,
                    operation=getattr(node, 'operation', None), attribute=getattr(node, 'attribute_name', None))
        if node.type == 'VALTORGB':
            item['ramp'] = [(element.position, list(element.color)) for element in node.color_ramp.elements]
        nodes.append(item)
    links = sorted((link.from_node.name, link.from_socket.identifier, link.to_node.name, link.to_socket.identifier)
                   for link in tree.links)
    return hashlib.sha256(json.dumps(dict(nodes=nodes, links=links), sort_keys=True).encode()).hexdigest()


def audit():
    """Inspect actual materials and isolated passes, preventing per-shape hidden material tuning."""
    records = []
    hashes = {}
    for key in IDS:
        scene = bpy.data.scenes['Cloud_' + key + '_R2']
        light(scene, 0)
        layers = []
        for layer in scene.view_layers:
            layer.update()
            volumes = [obj for obj in layer.objects if obj.type == 'VOLUME']
            assert len(volumes) == 1
            volume = volumes[0]
            assert volume.data.render.space == 'WORLD'
            tree = volume.data.materials[0].node_tree
            compensation = tree.nodes['Inverse world-scale optical compensation'].inputs[1].default_value
            assert abs(compensation * scene['world_scale'] - 1) < 1e-6
            signature = shader_signature(tree)
            hashes.setdefault(layer.name, set()).add(signature)
            layers.append(dict(name=layer.name, object=volume.name, data=bpy.path.abspath(volume.data.filepath),
                               material_sha256=signature, density_space=volume.data.render.space,
                               inverse_scale=compensation))
        sources = [(node.scene.name, node.layer) for node in scene.compositing_node_group.nodes if node.type == 'R_LAYERS']
        assert all(name == scene.name for name, layer in sources)
        assert scene['style_sha256'] == hash_for('R2')
        assert scene['style_overrides'] == '{}'
        records.append(dict(id=key, style_sha256=scene['style_sha256'], layers=layers,
                            source_layers=sources, meshes=sum(obj.type == 'MESH' for obj in scene.objects)))
    assert all(len(values) == 1 for values in hashes.values())
    write('04_Validation/shared_material_audit.json', dict(records=records,
          distinct_fine_shaders=len(hashes['CP_FineOpacity']), distinct_paint_shaders=len(hashes['CP_BroadLighting']),
          excluded_parameter='Only 1/world_scale; no palette, normals, shadow or brush per-asset overrides'))
    print('ALL_ELEVEN_SHARED_MATERIALS_VERIFIED', flush=True)


def transform_probe():
    """Exercise the arbitrary-object adapter with large translation and uniform scaling."""
    namespace = {}
    exec(compile(open('D:/Dev/ClouDream/Tools/GeminiReview/build_cloud_suite_sources.py', encoding='utf-8').read(),
                 'build_cloud_suite_sources.py', 'exec'), namespace)
    scene = namespace['authoring_scene']()
    original = bpy.data.objects['S02_Input']
    temporary = []
    for key, amount, location in [('XA', 1., (0, 0, 0)), ('XB', 7.3, (103.2, -45., 12.))]:
        obj = original.copy()
        obj.data = original.data.copy()
        obj.name = key + '_TransformProbe'
        obj.scale = (amount, amount, amount)
        obj.location = location
        scene.collection.objects.link(obj)
        temporary.append(obj)
        namespace['export_existing_object'](obj.name, key, 10.)
    before = np.load(ROOT / '07_Data/XA/guide.npz')
    after = np.load(ROOT / '07_Data/XB/guide.npz')
    delta = np.abs(before['points'] - after['points'])
    assert np.array_equal(before['triangles'], after['triangles'])
    assert float(delta.max()) < .00005
    write('04_Validation/input_transform_adapter.json', dict(triangles_identical=True,
          max_canonical_vertex_difference=float(delta.max()), mean_difference=float(delta.mean()),
          transform='Translation103.2,-45,12 and uniform scale7.3, compared to identity input',
          note='Input normalization tested, not post-bake arbitrary rotation or nonuniform scaling.'))
    for obj in list(scene.objects):
        if obj in temporary or obj.name in ['XA_Input', 'XB_Input']:
            bpy.data.objects.remove(obj, do_unlink=True)
    print('ARBITRARY_OBJECT_ADAPTER_TRANSFORM_VERIFIED', float(delta.max()), flush=True)


def lineup():
    """Render actual 3D sizes in one common camera, without normalizing their apparent image width."""
    scene = clone('CloudSuite_ActualSizeLineup', 'Cloud_S01_R2')
    fine_collection = next(collection for collection in scene.collection.children
                           if any(obj.type == 'VOLUME' for obj in collection.objects)
                           and not scene.view_layers['CP_FineOpacity'].layer_collection.children[collection.name].exclude)
    paint_collection = next(collection for collection in scene.collection.children
                            if any(obj.type == 'VOLUME' for obj in collection.objects) and collection != fine_collection)
    roots = [obj for obj in scene.objects if obj.type == 'EMPTY']
    roots[0].location.x = -26
    for key, x in [('M01', -15.), ('L01', 9.)]:
        source = bpy.data.scenes['Cloud_' + key + '_R2']
        root = bpy.data.objects.new(key + '_LineupRoot', None)
        scene.collection.objects.link(root)
        root.location.x = x
        for layer_name, collection in [('CP_FineOpacity', fine_collection), ('CP_BroadLighting', paint_collection)]:
            original = next(obj for obj in source.view_layers[layer_name].objects if obj.type == 'VOLUME')
            obj = original.copy()
            obj.data = original.data.copy()
            obj.data.materials.clear()
            for material in original.data.materials:
                obj.data.materials.append(material.copy())
            obj.parent = root
            collection.objects.link(obj)
    light(scene, 0)
    target = Vector((-2., 0, 0))
    scene.camera.location = target + Vector((0, -1, .18)).normalized() * 70
    scene.camera.rotation_euler = (target - scene.camera.location).to_track_quat('-Z', 'Y').to_euler()
    scene.camera.data.ortho_scale = 60
    scene.camera.data.clip_start = .01
    scene.camera.data.clip_end = 200
    scene.render.resolution_x = 1600
    scene.render.resolution_y = 720
    scene.eevee.volumetric_start = 45
    scene.eevee.volumetric_end = 95
    scene.render.filepath = str(ROOT / '02_Renders/Actual_Size_Lineup.png')
    for window in bpy.context.window_manager.windows:
        window.scene = scene
    bpy.ops.render.render(write_still=True, scene=scene.name)
    scene['display_only'] = 'S01 3m, M01 10m, L01 26m in one camera; self-shadow caches per cloud, no cross-cloud shadow guarantee'
    print('ACTUAL_WORLD_SIZE_LINEUP_RENDERED', flush=True)


def save_library():
    """Deliver only the selected shared-policy assets and a separate editable source-mesh library."""
    audit()
    source = bpy.data.scenes['CloudSuite_Sources']
    bpy.data.libraries.write(str(ROOT / '06_Blender/Source_Meshes.blend'), {source},
                            path_remap='RELATIVE', fake_user=True, compress=True)
    for key in IDS:
        capture(key, 'Front', 0, 'R2_WORLD')
    bpy.ops.wm.save_as_mainfile(filepath='D:/Dev/ClouDream/.utmp/CloudSuite_AllTrials.blend')
    keep_scenes = {bpy.data.scenes['Cloud_' + key + '_R2'] for key in IDS}
    if bpy.data.scenes.get('CloudSuite_ActualSizeLineup'):
        keep_scenes.add(bpy.data.scenes['CloudSuite_ActualSizeLineup'])
    start = bpy.data.scenes['Cloud_S01_R2']
    for window in bpy.context.window_manager.windows:
        window.scene = start
    for scene in list(bpy.data.scenes):
        if scene not in keep_scenes:
            bpy.data.scenes.remove(scene)
    keep_objects = {obj for scene in keep_scenes for obj in scene.objects}
    for obj in list(bpy.data.objects):
        if obj not in keep_objects:
            bpy.data.objects.remove(obj, do_unlink=True)
    for scene in keep_scenes:
        if scene.name.startswith('Cloud_'):
            key = scene['cloud_id']
            meta = json.loads((ROOT / '07_Data' / key / 'source.json').read_text())
            scene.name = meta['category'] + '_' + key
            scene['world_extent_m'] = meta['world_extent']
        for obj in scene.objects:
            if obj.type == 'VOLUME':
                absolute = Path(bpy.path.abspath(obj.data.filepath))
                obj.data.filepath = '//../' + absolute.relative_to(ROOT).as_posix()
                obj.data.render.space = 'WORLD'
    for text in list(bpy.data.texts):
        bpy.data.texts.remove(text)
    notes = bpy.data.texts.new('README_KO')
    notes.write('소형3종/중형3종/대형3종 + Suzanne/기존형태 대조, R2 공통정책\n'
                'Scene 목록의 Small/Medium/Large 이름을 선택하고 F12로 최종 결과를 렌더하세요.\n'
                '원시 재질 RGB는 조명 모멘트이며 최종 색에는 두 View Layer와 컴포지터가 필요합니다.\n'
                '현재 갤러리는 내장 실제 렌더 미리보기입니다. 07_Data 폴더 상대 위치를 유지하세요.\n'
                '공유기능.py의 select_cloud, set_sun_preset, resize_cloud를 사용하세요.\n'
                '메시마다 밀도/법선/차폐를 새로 구웠고 색/노출/브러시 예외는 없습니다.\n'
                '광원4방향은 캐시입니다. 새 방향은 --sun=x,y,z로 다시 구워야 합니다.\n'
                '임의 메시/박막/회전/비균일스케일/실시간/Unity 품질 보장이 아닙니다.\n')
    notes.use_fake_user = True
    helper = bpy.data.texts.new('공유기능.py')
    helper.write(Path('D:/Dev/ClouDream/Tools/GeminiReview/cloud_suite_user_helpers.py').read_text(encoding='utf-8'))
    helper.use_fake_user = True
    for collection in [bpy.data.meshes, bpy.data.materials, bpy.data.node_groups, bpy.data.images]:
        for block in collection:
            block.use_fake_user = False
    bpy.ops.outliner.orphans_purge(do_local_ids=True, do_linked_ids=False, do_recursive=True)
    image = bpy.data.images.load(str(ROOT / '08_Record/Cloud_SML_Gallery.jpg'), check_existing=False)
    image.pack()
    image.use_fake_user = True
    for window in bpy.context.window_manager.windows:
        for area in window.screen.areas:
            if area.type == 'IMAGE_EDITOR':
                area.spaces.active.image = image
    path = ROOT / '06_Blender/Cloud_Shape_Library.blend'
    bpy.ops.wm.save_as_mainfile(filepath=str(path), relative_remap=False, compress=True)
    write('04_Validation/final_library.json', dict(file=str(path),
          scenes=[scene.name for scene in bpy.data.scenes], cloud_count=len(IDS),
          cloud_style_sha256=hash_for('R2'), rendered_meshes=len(bpy.data.meshes),
          extra_lineup_scene=True, requires_compositor=True))
    print('CLOUD_SUITE_LIBRARY_SAVED', flush=True)


def reopen():
    """Render selected real scenes from the delivered file and test its embedded controls."""
    bpy.ops.wm.open_mainfile(filepath=str(ROOT / '06_Blender/Cloud_Shape_Library.blend'))
    helper = {}
    exec(bpy.data.texts['공유기능.py'].as_string(), helper)
    checks = []
    folder = ROOT / '02_Renders/Reopened'
    folder.mkdir(exist_ok=True)
    for key in ['S02', 'M02', 'L01']:
        scene = helper['select_cloud'](key)
        for index in range(4):
            helper['set_sun_preset'](index)
        helper['set_sun_preset'](0)
        scene.render.filepath = str(folder / (key + '.png'))
        bpy.ops.render.render(write_still=True, scene=scene.name)
        checks.append(dict(id=key, scene=scene.name,
                           cache_exists=all(Path(bpy.path.abspath(obj.data.filepath)).exists()
                                            for obj in scene.objects if obj.type == 'VOLUME')))
    helper['select_cloud']('S01')
    write('04_Validation/reopened_scenes.json', checks)
    print('THREE_SIZE_CLASSES_REOPENED', flush=True)
