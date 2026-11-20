"""Capture multi-light and multi-angle evidence, then save only the selected cloud scene."""

exec(compile(open('D:/Dev/ClouDream/Tools/GeminiReview/build_method_tournament.py',encoding='utf-8').read(), 'build_method_tournament.py', 'exec'))


def restore_volume_r1():
    """Restore the valid original optical control exactly, allowing a failed refinement to be rejected."""
    scene = bpy.data.scenes['C_TrueVolume']
    scene.compositing_node_group = None
    obj = next(o for o in scene.objects if o.type=='VOLUME')
    obj.data.filepath = str(ROOT/'08_Data/MT_OpticalFields.vdb')
    tree = bpy.data.materials['MT_OpticalPaint'].node_tree
    tree.nodes['Small tone-edge shift'].inputs[1].default_value = .035
    palette = tree.nodes['Same art color families'].color_ramp
    while len(palette.elements)>1:
        palette.elements.remove(palette.elements[-1])
    for index, (position, color) in enumerate([(.08,(.045,.075,.18,1)),(.42,(.115,.19,.41,1)),(.57,(.28,.34,.54,1)),(.70,(.98,.82,.60,1))]):
        element = palette.elements[0]
        if index:
            element = palette.elements.new(position)
        element.position = position
        element.color = color
    palette.interpolation = 'LINEAR'
    set_light(0)
    print('VOLUME_R1_EXACTLY_RESTORED', flush=True)


def capture_motion(method, folder='FinalCandidate'):
    """Record eight orbit samples with fixed world-space fields; these are not a temporal-stability certification."""
    scene = bpy.data.scenes[method]
    bpy.context.window.scene = scene
    set_light(0)
    target = Vector((0,0,4.2))
    out = ROOT/'02_Renders'/folder
    out.mkdir(exist_ok=True)
    poses = []
    for index in range(8):
        angle = index*math.tau/8
        direction = Vector((math.sin(angle),-math.cos(angle),.18)).normalized()
        scene.camera.location = target+direction*26
        scene.camera.rotation_euler = (target-scene.camera.location).to_track_quat('-Z','Y').to_euler()
        scene.camera.data.ortho_scale = 14.2
        scene.render.filepath = str(out/(method+'_Orbit_'+str(index).zfill(2)+'.png'))
        bpy.ops.render.render(write_still=True)
        poses.append({'index':index,'angle_degrees':index*45,'camera':list(scene.camera.location)})
        print('ORBIT_RENDERED',method,index,flush=True)
    write('02_Renders/'+folder+'/'+method+'_orbit.json', {'poses':poses,'sun':SUNS[0],
          'meaning':'Eight separated view samples; not continuous animation, no temporal stability/performance pass.'})


def audit_methods():
    """Audit the actual rendered material slots and compositor scene sources instead of relying on intended code."""
    records = []
    for name in METHODS:
        scene = bpy.data.scenes[name]
        items = []
        for obj in scene.objects:
            if obj.type=='MESH':
                slots = [material.name if material else None for material in obj.data.materials]
                indices = sorted(set(p.material_index for p in obj.data.polygons))
                if indices!=[0] or len(slots)!=1:
                    raise RuntimeError('Invalid material binding: '+obj.name)
                items.append({'object':obj.name,'vertices':len(obj.data.vertices),
                              'triangles':sum(len(p.vertices)-2 for p in obj.data.polygons),
                              'materials':slots,'polygon_indices':indices,'custom_normals':obj.data.has_custom_normals})
            if obj.type=='VOLUME':
                items.append({'object':obj.name,'cache':obj.data.filepath,'materials':[m.name for m in obj.data.materials]})
        render_sources = []
        if scene.compositing_node_group:
            for node in scene.compositing_node_group.nodes:
                if node.type=='R_LAYERS':
                    render_sources.append(node.scene.name)
                    if node.scene!=scene:
                        raise RuntimeError('Wrong compositor scene: '+name)
        records.append({'scene':name,'objects':items,'render_layer_sources':render_sources})
    write('04_Validation/actual_bindings_audit.json',records)
    print('ALL_FIVE_BINDINGS_VERIFIED',flush=True)


def save_selected(method, revision):
    """Remove unselected scenes and objects from the deliverable while preserving their source and render records."""
    scene = bpy.data.scenes[method]
    render(method,'Front','Selected',0)
    selected_objects = set(scene.objects)
    for window in bpy.context.window_manager.windows:
        window.scene = scene
    for other in list(bpy.data.scenes):
        if other!=scene:
            bpy.data.scenes.remove(other)
    for obj in list(bpy.data.objects):
        if obj not in selected_objects:
            bpy.data.objects.remove(obj,do_unlink=True)
    scene.name = 'Cloud_Selected'
    scene['selected_method'] = method
    scene['selected_revision'] = revision
    scene['user_adoption'] = 'Selected relative best of actually built trials; target style remains incomplete'
    for obj in scene.objects:
        if obj.type=='VOLUME':
            obj.data.filepath = '//../08_Data/'+Path(obj.data.filepath).name
    for text in list(bpy.data.texts):
        bpy.data.texts.remove(text)
    if any(obj.type=='VOLUME' for obj in scene.objects):
        helper = bpy.data.texts.new('Set_Sun_Preset.py')
        helper.write(Path('D:/Dev/ClouDream/Tools/GeminiReview/selected_cloud_lighting.py').read_text(encoding='utf-8'))
        helper.use_fake_user = True
    notes = bpy.data.texts.new('README_KO')
    notes.write('실제 다섯 방식 비교에서 상대적으로 가장 가까운 후보 하나만 남긴 파일입니다. 목표 화풍은 미완성입니다.\n'
                'VDB의 ../08_Data 상대 위치를 유지하세요. 표면 플레인/불투명 코어/헤어는 없습니다(볼륨 선택 시).\n'
                '볼륨 조명은 세 방향 캐시입니다. Set_Sun_Preset.py의 apply_sun_preset(0/1/2)를 사용하세요.\n'
                'Sun 오브젝트만 회전해도 임의 방향 차폐가 갱신되지는 않습니다. 다른 방향과 형상 편집은 다시 굽습니다.\n'
                '검증 범위와 다른 방법의 기각 이유는 작업 루트 REPORT_KO.md를 읽으세요.\n')
    notes.use_fake_user = True
    # Release unused study data; only selected scene and its dependencies are delivered.
    for material in bpy.data.materials:
        material.use_fake_user = False
    for mesh in bpy.data.meshes:
        mesh.use_fake_user = False
    for tree in bpy.data.node_groups:
        tree.use_fake_user = False
    bpy.ops.outliner.orphans_purge(do_local_ids=True,do_linked_ids=False,do_recursive=True)
    for screen in bpy.data.screens:
        for area in screen.areas:
            if area.type=='VIEW_3D':
                area.spaces.active.region_3d.view_perspective = 'CAMERA'
                area.spaces.active.shading.type = 'RENDERED'
                area.spaces.active.shading.use_scene_world_render = True
                area.spaces.active.shading.use_scene_lights_render = True
    path = ROOT/'06_Final/Cloud_Selected.blend'
    bpy.ops.wm.save_as_mainfile(filepath=str(path),relative_remap=False)
    write('04_Validation/selected_scene.json', {'method':method,'revision':revision,'scene':scene.name,
          'scene_count':len(bpy.data.scenes),'objects':[{'name':o.name,'type':o.type} for o in scene.objects],
          'file':str(path),'only_one_method_delivered':True})
    print('SELECTED_ONLY_SAVED',str(path),flush=True)
