"""Save one self-contained C painted-volume prototype with explicit two-pass rendering dependencies."""

exec(compile(open('D:/Dev/ClouDream/Tools/GeminiReview/build_c_deferred.py',encoding='utf-8').read(),'build_c_deferred.py','exec'))


def arrange(tree):
    """Lay out shader/compositor DAGs by dependency depth so the actual data contract can be inspected."""
    levels={node:0 for node in tree.nodes}
    for _ in range(len(tree.nodes)):
        changed=False
        for node in tree.nodes:
            parents=[link.from_node for socket in node.inputs for link in socket.links]
            if parents:
                depth=max(levels[parent] for parent in parents)+1
                if depth>levels[node]:levels[node]=depth;changed=True
        if not changed:break
    counts={}
    for node in tree.nodes:
        level=levels[node]
        row=counts.get(level,0)
        node.location=(level*260,-row*210)
        node.width=230
        counts[level]=row+1


def pack_proxy():
    """Keep only grids referenced by the selected dry-brush shader, preserving their transforms and values."""
    source=str(ROOT/'07_Data/C_LatchedFields.vdb')
    names=['density','mt_brush','cp_dry','cp_dry_normal','cp_dry_visibility']
    grids=[vdb.read(source,name) for name in names]
    path=ROOT/'07_Data/C_PaintLighting.vdb'
    vdb.write(str(path),grids=grids)
    write('04_Validation/packed_proxy.json',{'path':str(path),'grids':names,'bytes':path.stat().st_size,
          'removed':'Unused soft-brush and unused original proxy normal/visibility grids only',
          'fine_density':'Untouched separate C_FineOpacity.vdb'})


def save_asset(revision='R4'):
    """Restore the evaluated best revision and remove every other experiment from the delivered native file."""
    checkpoint='D:/Dev/ClouDream/.utmp/C_PaintedFinalStudy.blend'
    if revision=='R3':checkpoint='D:/Dev/ClouDream/.utmp/C_PaintedPlanesStudy.blend'
    bpy.ops.wm.open_mainfile(filepath=checkpoint)
    scene=bpy.data.scenes['C_PaintedPlanes']
    fine=next(o for o in scene.objects if o.type=='VOLUME' and 'ShadingProxy' not in o.name)
    proxy=next(o for o in scene.objects if o.type=='VOLUME' and 'ShadingProxy' in o.name)
    fine.data.filepath=str(ROOT/'07_Data/C_FineOpacity.vdb')
    proxy.data.filepath=str(ROOT/'07_Data/C_PaintLighting.vdb')
    scene.frame_set(1)
    render('C_PaintedPlanes','Front','Selected',0)
    keep=set(scene.objects)
    for window in bpy.context.window_manager.windows:window.scene=scene
    for other in list(bpy.data.scenes):
        if other!=scene:bpy.data.scenes.remove(other)
    for obj in list(bpy.data.objects):
        if obj not in keep:bpy.data.objects.remove(obj,do_unlink=True)
    root=bpy.data.objects.new('C_CloudAsset_MoveTogether',None)
    scene.collection.objects.link(root)
    root['contract']='FineOpacity and PaintLighting move as one asset; light presets are authored in the original orientation.'
    for obj in [fine,proxy]:obj.parent=root
    scene.name='C_PaintedVolume'
    scene['selected_revision']=revision
    scene['status']='Improved painterly C prototype; target still incomplete; Unity not ported'
    scene['render_contract']='F12 renders both view layers and the compositor. Raw moment RGB is not the final appearance.'
    fine.data.filepath='//../07_Data/C_FineOpacity.vdb'
    proxy.data.filepath='//../07_Data/C_PaintLighting.vdb'
    for text in list(bpy.data.texts):bpy.data.texts.remove(text)
    notes=bpy.data.texts.new('README_KO')
    notes.write('C 볼륨 기반 회화 보정 시제품 / '+revision+'\n'
        '열릴 때 보이는 이미지는 실제 검증 렌더의 내장 미리보기입니다. F12로 다시 렌더하세요.\n'
        '한 씬/한 구름 자산에 FineOpacity, PaintLighting 두 볼륨과 두 View Layer를 사용합니다. 각 레이어에는 볼륨 하나만 렌더됩니다.\n'
        '원시 볼륨 재질 RGB는 명암/붓/광학 에너지 모멘트이므로 일반 재질 미리보기 색은 완성 화면이 아닙니다.\n'
        '최종 색에는 컴포지터가 필수입니다. VDB 하나를 다른 엔진에 가져오는 것만으로 같은 결과가 나오지 않습니다.\n'
        '../07_Data/C_FineOpacity.vdb와 C_PaintLighting.vdb 상대 위치를 유지하세요.\n'
        'DryGouache PNG의 실제 알파가3D 명암 필드에 베이크돼 있습니다. PNG가 화면에 붙은 플레인은 없습니다.\n'
        'Set_Sun_Preset.py의 apply_sun_preset(0/1/2)로 두 재질을 같이 바꾸세요. 자유 회전 조명은 재베이크가 필요합니다.\n'
        '배치는 C_CloudAsset_MoveTogether 루트로 이동하세요. 회전/스케일 변화에 대한 조명/광학 보정은 미검증입니다.\n'
        '근접 붓끝 번짐과 일부 큰 구형 로브 반복은 남습니다. 게임 성능/Unity/실시간 TAA 합격판정이 아닙니다.\n')
    notes.use_fake_user=True
    helper=bpy.data.texts.new('Set_Sun_Preset.py')
    helper.write(Path('D:/Dev/ClouDream/Tools/GeminiReview/refinement_light_presets.py').read_text(encoding='utf-8'))
    helper.use_fake_user=True
    for material in bpy.data.materials:material.use_fake_user=False
    for mesh in bpy.data.meshes:mesh.use_fake_user=False
    for group in bpy.data.node_groups:group.use_fake_user=False
    bpy.ops.outliner.orphans_purge(do_local_ids=True,do_linked_ids=False,do_recursive=True)
    arrange(scene.compositing_node_group)
    for volume in [fine,proxy]:arrange(volume.data.materials[0].node_tree)
    preview=bpy.data.images.load(str(ROOT/'02_Renders/Selected/C_PaintedPlanes_Front_L0.png'),check_existing=False)
    preview.name='C_PaintedVolume_VerifiedPreview'
    preview.pack()
    preview.use_fake_user=True
    for window in bpy.context.window_manager.windows:
        areas=[area for area in window.screen.areas if area.type=='VIEW_3D']
        if areas:
            area=areas[0]
            for candidate in areas[1:]:
                if candidate.width*candidate.height>area.width*area.height:area=candidate
            area.type='IMAGE_EDITOR'
            area.spaces.active.image=preview
            region=next(region for region in area.regions if region.type=='WINDOW')
            with bpy.context.temp_override(window=window,area=area,region=region):
                bpy.ops.image.view_all(fit_view=True)
    path=ROOT/'06_Final/C_PaintedVolume.blend'
    bpy.ops.wm.save_as_mainfile(filepath=str(path),relative_remap=False)
    write('04_Validation/final_asset.json',{'path':str(path),'revision':revision,'scenes':len(bpy.data.scenes),
          'view_layers':[layer.name for layer in scene.view_layers],
          'objects':[(o.name,o.type) for o in scene.objects],
          'rendered_meshes':sum(o.type=='MESH' for o in scene.objects),'view_layers_required':True,
          'images_packed':True,'interactive_material_preview_is_final':False})
    print('C_PAINTED_VOLUME_SAVED',revision,flush=True)
