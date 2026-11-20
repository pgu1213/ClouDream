"""Create a reviewable Blender asset with one visible volume and an independent rebake source."""

import bpy
import hashlib
from pathlib import Path

BASE = Path('D:/Dev/ClouDream/Tools/GeminiReview/bake_cotton_volume.py')
exec(compile(BASE.read_text(encoding='utf-8'), str(BASE), 'exec'))


def build_asset():
    """Separate the selected cloud from experiments and retain a hidden editable 19-lobe guide."""
    study = bpy.data.scenes['CB_BoundaryStudy']
    if bpy.data.scenes.get('CB_FinalCotton'):
        raise RuntimeError('Do not silently replace an existing final asset scene.')
    scene = bpy.data.scenes.new('CB_FinalCotton')
    scene.render.engine = study.render.engine
    scene.render.resolution_x = 1280
    scene.render.resolution_y = 1024
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = 'PNG'
    scene.render.image_settings.color_mode = 'RGBA'
    scene.view_settings.view_transform = study.view_settings.view_transform
    scene.view_settings.exposure = 0
    scene.view_settings.gamma = 1
    scene.world = study.world.copy()
    for name in ['taa_render_samples', 'volumetric_tile_size', 'volumetric_samples', 'use_volumetric_shadows',
                 'volumetric_shadow_samples', 'use_volume_custom_range', 'volumetric_start', 'volumetric_end']:
        setattr(scene.eevee, name, getattr(study.eevee, name))
    for obj in study.objects:
        if obj.type in {'CAMERA', 'LIGHT'}:
            duplicate = obj.copy()
            duplicate.data = obj.data.copy()
            duplicate.name = 'CB_Final_' + obj.name
            scene.collection.objects.link(duplicate)
            if duplicate.type == 'CAMERA':
                scene.camera = duplicate
    previous = bpy.data.objects['CB_BakedOpticalCloud']
    cloud = previous.copy()
    cloud.data = previous.data.copy()
    cloud.name = 'CB_FinalVolume'
    cloud.data.name = 'CB_FinalDensityData'
    cloud.data.filepath = '//../07_Volume/Cotton_P10.vdb'
    cloud.hide_render = False
    scene.collection.objects.link(cloud)
    original = bpy.data.objects['CF_Cloud_Editable']
    source = original.copy()
    source.data = original.data.copy()
    source.name = 'CB_AuthoringShape'
    scene.collection.objects.link(source)
    modifier = next(item for item in source.modifiers if item.type == 'NODES')
    modifier.node_group = modifier.node_group.copy()
    modifier.node_group.name = 'CB_AuthoringShapeGenerator'
    source.hide_render = True
    source.display_type = 'WIRE'
    source['editing_help'] = 'Edit this independent source or Tower_Growth/Wind_Lean/Spread; rebake via finalize_cotton_boundary.rebake_authoring(). The visible VDB is static until rebaked.'
    cloud['representation'] = 'One real optical density/color volume; no opaque core, no cards, no hair, no overlay shell.'
    cloud['bake_profile'] = 'P10 .0165m voxels, smooth radial cotton clusters, filtered color normal, density36, fade.060'
    cloud['dynamic_relighting'] = False
    scene['baked_frame'] = 1
    scene['live_deformation'] = False
    scene.frame_start = 1
    scene.frame_end = 1
    bpy.context.window.scene = scene
    scene.frame_set(1)
    source.hide_set(True)
    for obj in scene.objects:
        obj.select_set(False)
    cloud.select_set(True)
    bpy.context.view_layer.objects.active = cloud
    text = bpy.data.texts.new('CB_사용안내_KO')
    text.write('''솜털 경계 연구 — P10

CB_FinalCotton 씬의 CB_FinalVolume만 렌더됩니다. 본체 메시/플레인/헤어 코팅은 없습니다.
07_Volume/Cotton_P10.vdb의 실제 density와 linear RGB color를 사용합니다.
.blend와 07_Volume 폴더의 상대 위치를 유지하십시오.

이 파일은 프레임1에서 구운 정적 에셋입니다. 색 그리드의 아트 라이팅도 베이크돼 있습니다.
실시간 변형/동적 재조명/Unity 최적화를 구현한 것으로 오해하면 안 됩니다.

CB_AuthoringShape는 독립 복사한 19로브 가이드이며 기본3078정점과 변형 키3개를 보존합니다.
눈 아이콘으로 표시한 뒤 입력 메시나 키를 편집할 수 있습니다. 변경은 VDB에 자동 반영되지 않습니다.
GPT의 finalize_cotton_boundary.py rebake_authoring()로 밀도/색 데이터를 다시 만듭니다.
평가/기각 기록과 남은 차이는 작업 폴더 REPORT_KO.md 및 Gemini_Reviews_KO.md를 읽으십시오.
''')
    final_view()
    return scene


def final_view(direction=(0, -1, .18), target=(0, 0, 4.2), scale=14.2):
    """Register the final asset to the same tested camera and finite optical depth range."""
    bpy.context.window.scene = bpy.data.scenes['CB_FinalCotton']
    view(direction, target, scale)
    bpy.context.view_layer.update()
    tight_volume_range()


def final_render(name, direction=(0, -1, .18), target=(0, 0, 4.2), scale=14.2):
    """Render the actual final scene, independently of the experimental scene's visibility switches."""
    scene = bpy.data.scenes['CB_FinalCotton']
    final_view(direction, target, scale)
    scene.render.filepath = str(ROOT / '02_Renders' / (name + '.png'))
    bpy.ops.render.render(write_still=True)
    write_json('02_Renders/' + name + '.json', {'scene': scene.name, 'representation': 'Final P10 single baked optical volume',
        'direction': direction, 'target': target, 'scale': scale, 'film_transparent': scene.render.film_transparent,
        'steps': scene.eevee.volumetric_samples, 'resolution_percentage': scene.render.resolution_percentage,
        'range': [scene.eevee.volumetric_start, scene.eevee.volumetric_end],
        'volume_file': bpy.data.objects['CB_FinalVolume'].data.filepath})


def verify_asset(label='final_asset'):
    """Check render visibility, cache portability, actual grid types, and source independence."""
    scene = bpy.data.scenes['CB_FinalCotton']
    cloud = bpy.data.objects['CB_FinalVolume']
    cloud.data.grids.load()
    source = bpy.data.objects['CB_AuthoringShape']
    previous = bpy.data.objects.get('CF_Cloud_Editable')
    path = Path(bpy.path.abspath(cloud.data.filepath)).resolve()
    assert path.is_file()
    visible_meshes = [obj.name for obj in scene.objects if obj.type == 'MESH' and not obj.hide_render]
    visible_volumes = [obj.name for obj in scene.objects if obj.type == 'VOLUME' and not obj.hide_render]
    assert visible_meshes == []
    assert visible_volumes == ['CB_FinalVolume']
    grids = {grid.name: grid.data_type for grid in cloud.data.grids}
    assert grids == {'color': 'VECTOR_FLOAT', 'density': 'FLOAT'}
    info = {'file': bpy.data.filepath, 'active_scene': bpy.context.scene.name,
        'visible_meshes': visible_meshes, 'visible_volumes': visible_volumes,
        'volume_relative_path': cloud.data.filepath, 'volume_resolved_path': str(path),
        'volume_bytes': path.stat().st_size,
        'grids': grids, 'source_vertices': len(source.data.vertices), 'source_lobes': source.get('source_lobe_count'),
        'shape_keys': [key.name for key in source.data.shape_keys.key_blocks],
        'source_independent': source.get('source_data_independent', False),
        'generator_independent': source.get('source_generator_independent', False),
        'is_live_deformation': False, 'is_dynamic_relighting': False, 'post_blur': False,
        'actual_volume_samples': scene.eevee.volumetric_samples,
        'volume_samples_RNA_hard_max': scene.eevee.bl_rna.properties['volumetric_samples'].hard_max,
        'render_resolution_percentage': scene.render.resolution_percentage,
        'film_transparent': scene.render.film_transparent,
        'preserved_scene_names': [item.name for item in bpy.data.scenes]}
    with path.open('rb') as stream:
        info['volume_sha256'] = hashlib.file_digest(stream, 'sha256').hexdigest()
    if previous:
        info['source_independent'] = source.data != previous.data
        info['generator_independent'] = source.modifiers[0].node_group != previous.modifiers[0].node_group
    assert info['source_independent'] and info['generator_independent']
    write_json('04_Validation/' + label + '.json', info)
    print('VERIFIED FINAL', info)


def save_final():
    """Open on the chosen camera and save a separate final file with relative VDB paths."""
    final_view()
    for screen in bpy.data.screens:
        for area in screen.areas:
            if area.type == 'VIEW_3D':
                space = area.spaces.active
                modes = [item.identifier for item in space.shading.bl_rna.properties['type'].enum_items]
                if 'RENDERED' in modes:
                    space.shading.type = 'RENDERED'
                if space.region_3d:
                    space.region_3d.view_perspective = 'CAMERA'
    bpy.ops.wm.save_as_mainfile(filepath=str(ROOT / '01_Blender/CottonCloud_Final.blend'))


def rebake_authoring(name='EditedCotton', frame=1):
    """Regenerate the chosen optical volume after explicitly editing the hidden independent guide."""
    scene = bpy.data.scenes['CB_FinalCotton']
    bpy.context.window.scene = scene
    scene.frame_set(frame)
    source = bpy.data.objects['CB_AuthoringShape']
    source.hide_set(False)
    bpy.context.view_layer.update()
    namespace = {}
    script = Path('D:/Dev/ClouDream/Tools/GeminiReview/bake_micro_cotton.py')
    exec(compile(script.read_text(encoding='utf-8'), str(script), 'exec'), namespace)
    try:
        path = namespace['bake_micro'](name, voxel=.0165, source_object=source.name)
    finally:
        source.hide_set(True)
    cloud = bpy.data.objects['CB_FinalVolume']
    cloud.data.grids.unload()
    cloud.data.filepath = bpy.path.relpath(str(path))
    cloud.data.grids.load()
    scene['baked_frame'] = frame
    return path


def update_selected_cache():
    """Upgrade a staged final scene to the reviewed micro-cluster cache without duplicating its authoring source."""
    scene = bpy.data.scenes['CB_FinalCotton']
    cloud = bpy.data.objects['CB_FinalVolume']
    cloud.data.grids.unload()
    cloud.data.filepath = '//../07_Volume/Cotton_P10.vdb'
    cloud.data.grids.load()
    cloud['bake_profile'] = 'P10 .0165m voxels, smooth radial cotton clusters, density36, fade.060'
    configure_volume_samples(scene, 256)
    scene['selected_candidate'] = 'P10'
    text = bpy.data.texts.get('CB_사용안내_KO')
    if text:
        contents = text.as_string().replace('— P9', '— P10').replace('Cotton_P9.vdb', 'Cotton_P10.vdb')
        text.clear()
        text.write(contents)


def source_proof():
    """Verify that the editable hidden input evaluates to the preserved H shape before any rebake."""
    source = bpy.data.objects['CB_AuthoringShape']
    bpy.context.window.scene = bpy.data.scenes['CB_FinalCotton']
    source.hide_set(False)
    bpy.context.view_layer.update()
    graph = bpy.context.evaluated_depsgraph_get()
    evaluated = source.evaluated_get(graph)
    mesh = evaluated.to_mesh()
    helper = {}
    path = Path('D:/Dev/ClouDream/Tools/GeminiReview/build_cloud_shader_study.py')
    exec(compile(path.read_text(encoding='utf-8'), str(path), 'exec'), helper)
    digest = helper['geometry_hash'](mesh)
    triangles = sum(len(face.vertices) - 2 for face in mesh.polygons)
    evaluated.to_mesh_clear()
    source.hide_set(True)
    expected = '6402ce430eefb39dd44288ad041fcdcfe1354e6f38e52fe1a54dda59d6be48e1'
    assert digest == expected
    write_json('04_Validation/authoring_source_proof.json', {'geometry_sha256': digest,
        'matches_preserved_H': True, 'evaluated_triangles': triangles,
        'input_vertices': len(source.data.vertices), 'source_lobes': source.get('source_lobe_count')})


def render_validation_set():
    """Capture the chosen actual scene, optical alpha, and a limited volume-sampling comparison."""
    scene = bpy.data.scenes['CB_FinalCotton']
    update_selected_cache()
    final_render('Final_Cotton_Front')
    final_render('Final_Cotton_Edge', target=(-.7, 0, 8), scale=4.8)
    final_render('Final_Cotton_Close', direction=(-.5, -1, .25), target=(.5, -.5, 5.3), scale=4.5)
    scene.render.film_transparent = True
    final_render('Final_Alpha_Front')
    final_render('Final_Alpha_Edge', target=(-.7, 0, 8), scale=4.8)
    scene.render.film_transparent = False
    configure_volume_samples(scene, 192)
    final_render('Final_Quality192_Edge', target=(-.7, 0, 8), scale=4.8)
    configure_volume_samples(scene, 256)
    source_proof()
    save_final()
    verify_asset('final_asset_P10')


def orientation_samples():
    """Capture eight static camera directions; these are not a temporal-stability or performance pass."""
    import math
    scene = bpy.data.scenes['CB_FinalCotton']
    scene.render.resolution_percentage = 50
    for index in range(8):
        angle = index * math.tau / 8
        final_render('Final_Orbit_' + str(index), direction=(math.sin(angle), -math.cos(angle), .18))
    scene.render.resolution_percentage = 100
    final_view()
    save_final()


