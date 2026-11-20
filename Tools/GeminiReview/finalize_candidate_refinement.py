"""Preserve one explicitly labelled research prototype without replacing the prior selected cloud."""

exec(compile(open('D:/Dev/ClouDream/Tools/GeminiReview/build_candidate_refinement.py',encoding='utf-8').read(),'build_candidate_refinement.py','exec'))


def save_prototype(revision):
    """Restore the evaluated H variant exactly and deliver only that one experimental scene."""
    checkpoint='D:/Dev/ClouDream/.utmp/CR_CandidateStudy_R2.blend'
    if revision=='R1':checkpoint='D:/Dev/ClouDream/.utmp/CR_CandidateStudy.blend'
    bpy.ops.wm.open_mainfile(filepath=checkpoint)
    scene=bpy.data.scenes['H_OpticalBrush']
    volume=next(o for o in scene.objects if o.type=='VOLUME')
    cache=PRIOR/'08_Data/MT_OpticalFields.vdb'
    if revision=='R2_Geometry':
        volume.data.filepath=str(cache)
        obj=next(o for o in scene.objects if o.type=='MESH')
        shadow=np.load(ROOT/'07_Data/conformal_fields_R2.npz')['visibility']
        obj.data.attributes['mt_visibility'].data.foreach_set('vector',np.ascontiguousarray(shadow,dtype=np.float32).ravel())
    if revision=='R2_SoftBase':cache=ROOT/'07_Data/SoftBase.vdb'
    volume.data.filepath=str(cache)
    render('H_OpticalBrush','Front','PrototypeVerify')
    keep=set(scene.objects)
    for window in bpy.context.window_manager.windows:window.scene=scene
    for other in list(bpy.data.scenes):
        if other!=scene:bpy.data.scenes.remove(other)
    for obj in list(bpy.data.objects):
        if obj not in keep:bpy.data.objects.remove(obj,do_unlink=True)
    scene.name='OpticalBrush_LimitStudy'
    scene['prototype_revision']=revision
    scene['purpose']='Failed refinement boundary study; not recommended over previous C baseline'
    for text in list(bpy.data.texts):bpy.data.texts.remove(text)
    notes=bpy.data.texts.new('README_KO')
    notes.write('실제 보정 후 발전가능성 낮음으로 판정한 실패 원인 기록용 시제품. 기존 C 선별본을 교체하지 않습니다.\n'
                '불투명 코어 없이 곡면 붓조각 메시와 광학 볼륨을 결합했습니다.\n'
                '명암/외곽/비용 한계와 기각 기록은 작업 루트 REPORT_KO.md를 읽으세요.\n'
                '태양 캐시는 세 방향입니다. 내장 Set_Sun_Preset.py로 볼륨/패치 동기화.\n'
                '게임용 삼각형 예산·Unity 성능·시간 안정성 검증본이 아닙니다.\n')
    notes.use_fake_user=True
    helper=bpy.data.texts.new('Set_Sun_Preset.py')
    helper.write(Path('D:/Dev/ClouDream/Tools/GeminiReview/refinement_light_presets.py').read_text(encoding='utf-8'))
    helper.use_fake_user=True
    for mesh in bpy.data.meshes:mesh.use_fake_user=False
    for material in bpy.data.materials:material.use_fake_user=False
    for group in bpy.data.node_groups:group.use_fake_user=False
    bpy.ops.outliner.orphans_purge(do_local_ids=True,do_linked_ids=False,do_recursive=True)
    for screen in bpy.data.screens:
        for area in screen.areas:
            if area.type=='VIEW_3D':
                area.spaces.active.region_3d.view_perspective='CAMERA'
                area.spaces.active.shading.type='RENDERED'
    volume.data.filepath='//../07_Data/'+cache.name
    path=ROOT/'08_Record/OpticalBrush_LimitStudy.blend'
    bpy.ops.wm.save_as_mainfile(filepath=str(path),relative_remap=False)
    write('04_Validation/prototype_saved.json',{'file':str(path),'revision':revision,'scene':scene.name,
          'objects':[(o.name,o.type) for o in scene.objects],'scene_count':len(bpy.data.scenes),
          'mesh_triangles':sum(len(p.vertices)-2 for o in scene.objects if o.type=='MESH' for p in o.data.polygons),
          'previous_C_replaced':False,'research_only':True})
    print('ONE_RESEARCH_PROTOTYPE_SAVED',revision,flush=True)
