"""Deliver one selected Blender asset, with reproducible views and explicit dependencies."""

exec(compile(open('D:/Dev/ClouDream/Tools/GeminiReview/build_c_nov11.py', encoding='utf-8').read(),
             'build_c_nov11.py', 'exec'))
import shutil


def motion(name):
    """Capture eight orbit and eight consecutive small-arc samples, without claiming runtime stability."""
    scene = bpy.data.scenes[name]
    for window in bpy.context.window_manager.windows:
        window.scene = scene
    target = Vector((0, 0, 4.2))
    set_light(scene, 0)
    scene.camera.data.ortho_scale = 14.2
    folder = ROOT / '02_Renders/Motion'
    folder.mkdir(exist_ok=True)
    poses = []
    for kind, count in [('Orbit', 8), ('Arc', 8)]:
        for index in range(count):
            degrees = index * 45
            if kind == 'Arc':
                degrees = index - 3.5
            angle = math.radians(degrees)
            direction = Vector((math.sin(angle), -math.cos(angle), .18)).normalized()
            scene.camera.location = target + direction * 26
            scene.camera.rotation_euler = (target - scene.camera.location).to_track_quat('-Z', 'Y').to_euler()
            scene.render.filepath = str(folder / (kind + '_' + str(index).zfill(2) + '.png'))
            scene.frame_set(index + 1)
            bpy.ops.render.render(write_still=True, scene=scene.name)
            poses.append(dict(kind=kind, index=index, degrees=degrees, camera=list(scene.camera.location)))
            write('04_Validation/motion_progress.json', dict(kind=kind, index=index + 1))
    scene.frame_set(1)
    write('04_Validation/motion_capture.json', dict(method=name, poses=poses,
          limits='Sixteen offline stills. Not measured real-time TAA, motion interpolation, fly-through or performance.'))
    print('NOV11_MOTION_CAPTURED', name, flush=True)


def arrange(tree):
    """Organize shader dependencies for inspection in the delivered native file."""
    levels = {node: 0 for node in tree.nodes}
    for iteration in range(len(tree.nodes)):
        changed = False
        for node in tree.nodes:
            parents = [link.from_node for socket in node.inputs for link in socket.links]
            if parents:
                level = max(levels[parent] for parent in parents) + 1
                if level > levels[node]:
                    levels[node] = level
                    changed = True
        if not changed:
            break
    counts = {}
    for node in tree.nodes:
        level = levels[node]
        row = counts.get(level, 0)
        node.location = (level * 260, -row * 210)
        node.width = 230
        counts[level] = row + 1


def save_asset(name):
    """Keep the selected scene only and point it at its two delivered VDB caches."""
    scene = bpy.data.scenes[name]
    bpy.ops.wm.save_as_mainfile(filepath='D:/Dev/ClouDream/.utmp/C_Nov11_Study.blend')
    fine = next(obj for obj in scene.objects if obj.type == 'VOLUME' and 'ShadingProxy' not in obj.name)
    proxy = next(obj for obj in scene.objects if obj.type == 'VOLUME' and 'ShadingProxy' in obj.name)
    shutil.copy2(bpy.path.abspath(fine.data.filepath), ROOT / '07_Data/C_FineOpacity.vdb')
    shutil.copy2(bpy.path.abspath(proxy.data.filepath), ROOT / '07_Data/C_PaintLighting.vdb')
    fine.data.filepath = str(ROOT / '07_Data/C_FineOpacity.vdb')
    proxy.data.filepath = str(ROOT / '07_Data/C_PaintLighting.vdb')
    render(name, 'Front', 'Selected', 0)
    for window in bpy.context.window_manager.windows:
        window.scene = scene
    keep = set(scene.objects)
    for other in list(bpy.data.scenes):
        if other != scene:
            bpy.data.scenes.remove(other)
    for obj in list(bpy.data.objects):
        if obj not in keep:
            bpy.data.objects.remove(obj, do_unlink=True)
    fine.name = 'C_FineOpacity'
    proxy.name = 'C_PaintLighting'
    fine.data.name = 'C_FineOpacity'
    proxy.data.name = 'C_PaintLighting'
    fine.parent.name = 'C_CloudAsset_MoveTogether'
    scene.name = 'C_PaintedVolume_R5'
    scene['selected_method'] = name
    scene['selected_revision'] = 'R5 / 2026-11-11'
    scene['render_contract'] = 'F12 renders isolated FineOpacity and BroadLighting layers plus compositor. Raw moment materials are not final colors.'
    fine.data.filepath = '//../07_Data/C_FineOpacity.vdb'
    proxy.data.filepath = '//../07_Data/C_PaintLighting.vdb'
    for text in list(bpy.data.texts):
        bpy.data.texts.remove(text)
    notes = bpy.data.texts.new('README_KO')
    notes.write('C 회화 구름 R5 / 독립 Blender 시제품\n'
        '열릴 때 보이는 이미지는 실제 검증 렌더의 내장 미리보기입니다. F12로 다시 렌더하세요.\n'
        '선별 방식: ' + name + '\n'
        '원래 .0165m FineOpacity와 별도 PaintLighting 볼륨을 서로 다른 View Layer에서 렌더합니다. 가시 메시/카드는 없습니다.\n'
        '원시 RGB는 명암/붓/에너지 모멘트입니다. 최종 색에는 컴포지터가 필수이며 일반 재질 미리보기는 최종 모습이 아닙니다.\n'
        '../07_Data/C_FineOpacity.vdb와 C_PaintLighting.vdb 상대 위치를 유지하세요.\n'
        'PNG 건필 마스크의 큰 붓면867개와 작은 비등방 붓면1733개가3D 조명 필드에 반영돼 있습니다.\n'
        'Set_Sun_Preset.py에서 apply_sun_preset(0/1/2)를 사용하세요. 세 방향 이외 조명은 재베이크해야 합니다.\n'
        'C_CloudAsset_MoveTogether 부모로 두 볼륨을 함께 이동하세요. 회전/스케일 일반화는 미검증입니다.\n'
        '남은 차이: 근접 갈필의 부드러운 번짐, 고립된 작은 반점, 측후면 구형 로브 반복. 목표 완성/원본 복원/게임 준비 판정이 아닙니다.\n')
    notes.use_fake_user = True
    helper = bpy.data.texts.new('Set_Sun_Preset.py')
    helper_source = Path('D:/Dev/ClouDream/Tools/GeminiReview/refinement_light_presets.py').read_text(encoding='utf-8')
    helper_source = helper_source.replace('Keep hybrid optical volume and curved paint dabs synchronized to the same baked sunlight preset.',
                                         'Keep the isolated FineOpacity and PaintLighting volumes synchronized to one baked sunlight preset.')
    helper.write(helper_source)
    helper.use_fake_user = True
    for collection in [bpy.data.materials, bpy.data.meshes, bpy.data.node_groups]:
        for block in collection:
            block.use_fake_user = False
    bpy.ops.outliner.orphans_purge(do_local_ids=True, do_linked_ids=False, do_recursive=True)
    for obj in [fine, proxy]:
        arrange(obj.data.materials[0].node_tree)
    arrange(scene.compositing_node_group)
    preview = bpy.data.images.load(str(ROOT / '02_Renders/Selected' / (name + '_Front_L0.png')), check_existing=False)
    preview.name = 'C_R5_VerifiedPreview'
    preview.pack()
    preview.use_fake_user = True
    for window in bpy.context.window_manager.windows:
        for area in window.screen.areas:
            if area.type == 'IMAGE_EDITOR':
                area.spaces.active.image = preview
    path = ROOT / '06_Final/C_PaintedVolume_R5.blend'
    bpy.ops.wm.save_as_mainfile(filepath=str(path), relative_remap=False)
    write('04_Validation/final_asset.json', dict(file=str(path), selected=name,
          scenes=len(bpy.data.scenes), objects=[(obj.name, obj.type) for obj in scene.objects],
          view_layers=[layer.name for layer in scene.view_layers], meshes=len(bpy.data.meshes),
          proxy_bytes=(ROOT / '07_Data/C_PaintLighting.vdb').stat().st_size,
          fine_bytes=(ROOT / '07_Data/C_FineOpacity.vdb').stat().st_size,
          render_requires_compositor=True))
    print('NOV11_FINAL_ASSET_SAVED', name, flush=True)


def reopen_check():
    """Render the actual delivered file and verify its embedded helper and external dependencies."""
    bpy.ops.wm.open_mainfile(filepath=str(ROOT / '06_Final/C_PaintedVolume_R5.blend'))
    scene = bpy.data.scenes['C_PaintedVolume_R5']
    for window in bpy.context.window_manager.windows:
        window.scene = scene
    helper = {}
    exec(bpy.data.texts['Set_Sun_Preset.py'].as_string(), helper)
    presets = []
    for index in [0, 1, 2]:
        helper['apply_sun_preset'](index)
        records = []
        for obj in scene.objects:
            if obj.type == 'VOLUME':
                tree = obj.data.materials[0].node_tree
                linked = tree.nodes['Selected sunlight visibility'].inputs[0].links[0]
                records.append(dict(object=obj.name, channel=linked.from_socket.name,
                                    file=bpy.path.abspath(obj.data.filepath)))
        assert all(record['channel'] == ['X', 'Y', 'Z'][index] for record in records)
        presets.append(dict(index=index, records=records))
    helper['apply_sun_preset'](0)
    render(scene.name, 'Front', 'Reopened', 0)
    write('04_Validation/reopened_contract.json', dict(presets=presets,
          files_exist=all(Path(record['file']).exists() for record in presets[0]['records']),
          scenes=len(bpy.data.scenes), meshes=len(bpy.data.meshes)))
    print('NOV11_REOPENED_RENDER_AND_PRESETS_VERIFIED', flush=True)
