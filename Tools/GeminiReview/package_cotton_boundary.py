"""Package the selected cotton boundary, exact evaluation evidence, and explicit remaining limits."""

import hashlib
import json
import shutil
from pathlib import Path
from PIL import Image, ImageChops, ImageDraw, ImageStat

ROOT = Path('D:/AI/Codex/CloudCottonBoundary_2026-11-05')
WORKSPACE = Path('D:/Dev/ClouDream')


def digest(path):
    """Hash large sparse-volume files in bounded memory."""
    with path.open('rb') as stream:
        return hashlib.file_digest(stream, 'sha256').hexdigest()


def write_json(relative, data):
    """Save facts separately from visual recommendations."""
    (ROOT / relative).write_text(json.dumps(data, ensure_ascii=False, indent=2), encoding='utf-8')


def board(entries, name, columns=2, width=640):
    """Compose labeled original renders without blurring or warping their content."""
    height = int(width * .8)
    rows = (len(entries) + columns - 1) // columns
    output = Image.new('RGB', (columns * width, rows * (height + 36)), '#151b27')
    draw = ImageDraw.Draw(output)
    for index, (label, path) in enumerate(entries):
        image = Image.open(path).convert('RGB')
        image.thumbnail((width, height))
        x = index % columns * width
        y = index // columns * (height + 36)
        draw.text((x + 12, y + 11), label, fill='white')
        output.paste(image, (x + (width - image.width) // 2, y + 36 + (height - image.height) // 2))
    output.save(ROOT / '02_Renders' / name)


def opacity_stats(path):
    """Count actual rendered alpha transition pixels; this is not a perceptual quality score."""
    image = Image.open(path)
    histogram = image.getchannel('A').histogram()
    return {'pixels_alpha_5_to_95_percent': sum(histogram[13:243]),
            'pixels_alpha_above_95_percent': sum(histogram[243:]), 'total_pixels': sum(histogram)}


def pixel_comparison(first, second):
    """Compare final/reopened pixels to the exact files submitted to Gemini."""
    difference = ImageChops.difference(Image.open(first).convert('RGB'), Image.open(second).convert('RGB'))
    return {'pixel_identical': difference.getbbox() is None, 'mean_absolute_RGB_0_to_255': ImageStat.Stat(difference).mean}


def preserve_check(root, relative):
    """Check old H/R5 files against their previously delivered manifests."""
    manifest = json.loads((root / 'manifest_sha256.json').read_text(encoding='utf-8'))
    record = next(item for item in manifest['files'] if item['path'] == relative)
    actual = digest(root / relative)
    assert actual == record['sha256']
    return {'path': str(root / relative), 'sha256': actual, 'matches_previous_manifest': True}


def reviews():
    """Retain all five Argon High records while correcting technical prose errors independently."""
    phases = ['원본 경계/H/G 사전 시각 분석', 'P6 코어+외피 볼륨 평가', 'P8 단일 볼륨 평가',
              'P9 필터 보강 평가', 'P10 미세 솜뭉치 평가']
    runs = sorted((ROOT / '03_Evaluation/runs').glob('*-visual-review'))
    assert len(runs) == 5
    records = []
    text = ['# Gemini Argon High 시각 분석·평가', '',
            '사용자 구독 계정의 Argon High만 사용했다. Gemini는 이미지 분석/평가, GPT는 설계·코드·Blender 조작을 맡았다.',
            '모델 관측·원인 가설·개선 제안은 구분하며, 원본 제품의 구현 증명이 아니다.', '']
    for phase, run in zip(phases, runs):
        review = json.loads((run / 'review.accepted.json').read_text(encoding='utf-8'))
        audit = json.loads((run / 'event_audit.json').read_text(encoding='utf-8'))
        assert audit['runtime_model'] == 'gemini-4-argon-high'
        assert audit['all_selected_images_read'] and audit['only_read_or_completion_tools_observed']
        assert not review['missing_image_ids']
        records.append({'phase': phase, 'run': run.name, 'verdict': review['verdict'],
                        'runtime_model': audit['runtime_model'], 'seen_images': len(review['seen_images']),
                        'all_selected_images_read': True})
        text += [f'## {phase}', '', f"실행: `{run.name}` / 반환 판정: `{review['verdict']}`", '', review['summary'], '', '### 개별 관측', '']
        for finding in review['findings']:
            text += [f"- **{finding['id']} / {finding['priority']}** — {finding['image_id']} {finding['region_xywh']}",
                     '  - 관측: ' + finding['observation'], '  - 가설: ' + finding['hypothesis'],
                     '  - 제안: ' + finding['suggestion'], '']
        text += ['### 판정할 수 없는 항목', '', *['- ' + item for item in review['not_assessable']], '']
    assert records[-1]['verdict'] == 'ready_for_gpt_review'
    text += ['## GPT가 확인한 메타데이터 정정', '',
             '초기 요청문에서 볼륨 샘플512/1024를 실제 적용값처럼 적은 것은 오류다. 이 Blender5.2의 RNA 상한은256이며 실제 PNG별 JSON은256을 기록한다. '
             'P9/P10 비교는 동일한 실제256 설정에서 이루어졌다. Control1024라는 파일명은 과거 요청값 이름일 뿐이다. '
             '이 정정은 이미지나 색상·밀도 데이터를 바꾸지 않는다. 평가 이미지와 재개봉한 최종 씬 렌더는 픽셀 단위로 일치한다. '
             '512 대1024를 유효한 샘플 품질 시험으로 계산하지 않는다.', '',
             '또한 원본 GIF의 미세 입자가 어느 정도까지 실제 솜털이고 어느 정도가 압축/디더링/샘플 노이즈인지는 미확인이다. '
             '일부 모델 답변의 cm 크기 추정은 실측값이 아니며, 상대적인 실루엣 군집감만 채택했다.', '']
    (ROOT / 'Gemini_Reviews_KO.md').write_text('\n'.join(text), encoding='utf-8')
    return records


def package():
    """Assemble the final handoff and verify every delivered file without deleting preserved scenes."""
    renders = ROOT / '02_Renders'
    records = reviews()
    board([('H / opaque mesh - front', renders / 'H_Control_Front.png'),
           ('P10 / single optical volume - front', renders / 'Final_Cotton_Front.png'),
           ('H / hard boundary - close edge', renders / 'H_Control_Edge.png'),
           ('P10 / micro-cotton density boundary', renders / 'Final_Cotton_Edge.png')], 'Before_After_Boundary.png')
    board([('H', renders / 'H_Control_Edge.png'), ('P9', renders / 'P9_Control1024_Edge.png'),
           ('P10', renders / 'Final_Cotton_Edge.png')], 'Boundary_Progression.png', columns=3, width=480)
    previous = Path('D:/AI/Codex/CloudPaint_ShaderStudy_2026-11-04')
    board([('H / surface closeup', previous / '02_Renders/H_StrokePaint_Close.png'),
           ('P10 / volume closeup', renders / 'Final_Cotton_Close.png')], 'Detail_Comparison.png')
    board([(f'View {index} / {index * 45} degrees', renders / f'Final_Orbit_{index}.png') for index in range(8)],
          'Final_8Directions.png', columns=4, width=360)
    frames = [Image.open(renders / f'Final_Orbit_{index}.png').convert('RGB') for index in range(8)]
    palette_sheet = Image.new('RGB', (640 * 4, 512 * 2))
    for index, frame in enumerate(frames):
        palette_sheet.paste(frame, (index % 4 * 640, index // 4 * 512))
    shared_palette = palette_sheet.quantize(colors=256)
    animation = [frame.quantize(palette=shared_palette, dither=Image.Dither.NONE) for frame in frames]
    animation[0].save(renders / 'Final_8Directions.gif', save_all=True, append_images=animation[1:],
                      duration=350, loop=0, disposal=2, optimize=False)
    alpha_image = Image.new('RGB', (1280, 548), '#151b27')
    draw = ImageDraw.Draw(alpha_image)
    for index, name in enumerate(['H_Alpha_Front', 'Final_Alpha_Front']):
        image = Image.open(renders / (name + '.png')).getchannel('A').convert('RGB')
        image.thumbnail((640, 512))
        alpha_image.paste(image, (index * 640, 36))
        draw.text((index * 640 + 12, 10), name + ' / actual alpha', fill='white')
    alpha_image.save(renders / 'Alpha_Comparison.png')
    native = json.loads((ROOT / '04_Validation/native_reopened_P10.json').read_text(encoding='utf-8'))
    bake = json.loads((ROOT / '04_Validation/P10_bake.json').read_text(encoding='utf-8'))
    proof = json.loads((ROOT / '04_Validation/authoring_source_proof.json').read_text(encoding='utf-8'))
    assert native['active_scene'] == 'CB_FinalCotton' and native['visible_meshes'] == []
    assert native['visible_volumes'] == ['CB_FinalVolume']
    assert native['actual_volume_samples'] == native['volume_samples_RNA_hard_max'] == 256
    assert proof['matches_preserved_H']
    comparisons = {
        'reviewed_front_vs_final': pixel_comparison(renders / 'P10_Cotton_Front.png', renders / 'Final_Cotton_Front.png'),
        'reviewed_edge_vs_final': pixel_comparison(renders / 'P10_Cotton_Edge.png', renders / 'Final_Cotton_Edge.png'),
        'final_vs_reopened': pixel_comparison(renders / 'Final_Cotton_Front.png', renders / 'Final_Reopened_Front.png'),
        'actual192_vs256_static_edge': pixel_comparison(renders / 'Final_Quality192_Edge.png', renders / 'Final_Quality256_Edge.png')}
    for key in ['reviewed_front_vs_final', 'reviewed_edge_vs_final', 'final_vs_reopened']:
        assert comparisons[key]['pixel_identical']
    preserved = [preserve_check(previous, '01_Blender/Cloud_ShaderStudy.blend'),
                 preserve_check(Path('D:/AI/Codex/CloudPaint_Rebuild_2026-11-04'), '03_Blender/CloudPaintStudy.blend')]
    for index in range(8):
        data = json.loads((renders / f'Final_Orbit_{index}.json').read_text(encoding='utf-8'))
        assert data['volume_file'].replace('\\', '/').endswith('Cotton_P10.vdb')
    stats = {'H': opacity_stats(renders / 'H_Alpha_Front.png'),
             'P10': opacity_stats(renders / 'Final_Alpha_Front.png')}
    checks = {'selected': 'P10', 'reviews': records, 'native_reopen': native,
              'source_proof': proof, 'pixel_comparisons': comparisons, 'alpha_statistics': stats,
              'preserved_originals': preserved,
              'actual_volume_samples': 256, 'sampling_request_errata': 'Earlier512/1024 requests were clamped; historic labels are not distinct applied quality settings.',
              'orientation_samples': 8, 'orientation_sample_resolution': [640, 512],
              'temporal_pass': False, 'unity_modified': False,
              'final_cache_bytes': native['volume_bytes'], 'png_count': len(list(renders.glob('*.png')))}
    write_json('04_Validation/verification_summary.json', checks)
    write_json('04_Validation/automatic_review_record.json', {
        'action': 'Batch remove non-final Blender scenes/objects and orphan purge in the delivery copy',
        'result': 'Rejected before execution',
        'stated_reason': 'Explicit approval of deletion scope was absent and prior assets/experiments must be preserved.',
        'response': 'Cleanup abandoned. No deletion workaround executed. Existing scenes remain; active scene is CB_FinalCotton.',
        'task_completion': 'The requested improved asset and evaluation evidence are delivered without deleting scenes.'})
    write_json('04_Validation/volume_data_contract.json', {
        'file': '07_Volume/Cotton_P10.vdb', 'voxel_size_world_units': .0165,
        'index_origin': bake['index_origin'], 'dense_extent_voxels': bake['dense_extent_voxels'],
        'density': 'FLOAT, final optical density0..36, background0, sparse OpenVDB',
        'color': 'VECTOR_FLOAT, linear RGB art-light color, background(0,0,0)',
        'rendering': 'Absorption/extinction plus proportional color emission .98*density; no surface shader and no recovered vendor SSS.',
        'animation': 'Static frame1; authoring keys require rebake.', 'lighting': 'Color illumination baked; not dynamically relit.',
        'game_status': 'High-quality Blender study; no Unity import/LOD/texture compression/GPU benchmark performed.'})
    (ROOT / 'implementation_decisions.md').write_text('''# GPT의 채택·기각 기록

1. 사용자 우선순위에 따라 외곽 솜털을 먼저 다뤘다. 기본 로브·골짜기 조형은 후순위다. 원본 GIF의 입자 노이즈를 그대로 복제하지 않고 응집된 작은 솜뭉치와 광학 두께 감소를 목표로 정했다.
2. P1/P2: 실제 Volume 데이터에 MeshToVolume과 짧은 VolumeDisplace를 연결해 이전 미출력 문제를 벗어났다. 넓은 P3 외피는 흰 후광이 됐다. 초기 P3–P5의 normal grid를 VECTOR라고 가정한 오류도 발견했다. 이 런타임의 정확한 enum은 VECTOR_FLOAT이며 P6에서 실제 vector grid로 교정했다. 수정 전 결과를 올바른 법선 볼륨의 증거로 쓰지 않았다.
3. P6: 불투명 인셋 코어+볼륨 외피가 노란 후광/이중 윤곽, 내부 비닐막, 각진 파편처럼 보이는 결함을 만들었다. Gemini 관측을 받아 이 구조를 기각했다. 파편의 정확한 내부 원인은 확정하지 않고, 코어가 따로 존재하지 않는 구조로 바꿨다.
4. P7: 셰이더에서 sparse SDF를 직접 읽어 모양을 만드는 시도는 바운딩 영역에 노이즈 안개가 나타나 실패했다. inactive/background 샘플 의미가 원인일 가능성은 있지만 확정하지 않았다. 이 경로를 채택하지 않고 실제 최종 density/color 그리드를 굽는 OpenVDB 경로로 전환했다.
5. P8: 단일 밀도장으로 코어/외피 겹침과 후광·코어 파편을 구조적으로 제거했다. 다만 .03m 복셀로 noise23/52와 직접 차분 법선/곡률을 계산해 격자 균열·계단·스펀지 질감이 나타났다. 모든 볼륨 방식의 한계라고 일반화하지 않았다.
6. P9: 저해상도보다 촘촘한 주파수를 제거하고 3D SDF 색상 필드를 필터링했다. Gemini는 격자·스펀지화 해결과 단일 볼륨 기준 채택을 인정했지만 과도한 거품/블러를 P0로 지적했다. 이미지 블러를 적용한 것은 아니며, 과한 광학/색상 평활화가 주는 인상이 문제였다.
7. P10: .0165m 복셀에서 분해할 수 있는 .085m 단위의 jittered 방사형 솜뭉치 커널을 27개 이웃에서 부드럽게 합쳤다. 코어 표면이나 헤어/플레인은 없다. 짧은 .060m 밀도 전이, 밀도36, 오목/하향 억제, 양의 클러스터 색 붓결, 중간 강도 캐비티를 적용했다. 메모리는10복셀 halo를 둔24슬라이스 스트리밍으로 제한했다. 접합부의 필터/미분 이음새를 피하도록 halo를 충분히 두었다.
8. 최종 Gemini 평가: H/P9 대비 외곽 우선 목표의 실질적 개선, 수풀·격자·노란 이중 윤곽 재발 없음, P10을 후속 기준으로 채택 가능(ready_for_gpt_review)이라고 추천했다. GPT는 실제 캐시/씬/노드/전후 픽셀을 확인해 P10을 채택했다. 원본 완성·게임 준비 판정으로 확대하지 않는다.
9. 남은 P1/P2: 명암 경계의 구슬 같은 등방성 점묘, 보풀 크기의 균일함과 중간 위계 부족, 측후면 기본 구형 로브 반복을 공개한다. 외곽 우선 목표가 개선된 현재 단계에서는 이 문제를 숨기지 않고 후속 범위로 남긴다.
10. 정적 베이크 한계: 밀도와 색은 실제 VDB에 저장된다. source3078정점/19로브/변형 키3개와 독립 생성기를 보존했으나 VDB가 자동 변형되는 것은 아니다. source를 바꾸면 다시 굽는다. 색에는 아트 라이팅이 구워져 있어 동적 재조명도 아니다. Unity에는 아직 가져가지 않았다.
11. 렌더 설정 정정: 초기 프롬프트의512/1024 샘플 설명은 잘못됐다. 실제 RNA 상한은256이며 이미지별 JSON이 실값256을 기록한다. P9/P10은 동등한 실제 조건에서 비교됐다. 요청값512 대1024는 품질 비교로 세지 않는다. 코드가 RNA 상한을 조회하고 실제 적용값을 기록하도록 수정했고 실제192/256 정지 비교만 추가했다. GPU 성능/시간 안정성 판정은 하지 않는다.
12. 자동 승인 검토: 기존 씬/오브젝트 일괄 삭제+orphan purge 제안은 삭제 범위의 명시적 승인 부재로 실행 전에 거부됐다. 삭제를 우회하지 않았고 해당 함수를 전달 소스에서 제거했다. 기존 씬을 보존하고 최종 씬 CB_FinalCotton이 열리는 파일로 제공한다. 원본 H/R5 파일도 이전 manifest와 해시가 일치한다.
''', encoding='utf-8')
    cache_mb = native['volume_bytes'] / 1000000
    report = f'''# 솜털 경계 보강 — P10

2026-11-05. **플레인·헤어·코어 외피 코팅 없이, 하나의 실제 3D 밀도 볼륨으로 솜털 경계를 보강했다.** 사용자가 우선한 외곽 표현을 기준으로 Gemini는 P10이 H의 메시 절단면과 P9의 뭉개진 거품 인상을 넘어서는 실질적 개선이며 후속 Blender 기준으로 채택 가능하다고 평가했다. 최종 반환 판정은 **ready_for_gpt_review**다. 원본과 동일하거나 게임 런타임 준비 완료라는 뜻은 아니다.

## 바로 확인할 자료

- `01_Blender/CottonCloud_Final.blend` — 활성 씬 **CB_FinalCotton**, 가시 볼륨 **CB_FinalVolume**. 가시 메시0개/볼륨1개. 기존 비교 씬은 보존돼 있다.
- `07_Volume/Cotton_P10.vdb` — 실제 최종 density + linear RGB color 캐시, 약 **{cache_mb:.1f}MB**. .blend와 이 폴더의 상대 위치를 유지해야 한다.
- `02_Renders/Before_After_Boundary.png` — H 대 P10 전체 및 같은 외곽 확대 카메라 비교.
- `02_Renders/Detail_Comparison.png`, `Boundary_Progression.png` — 근접 및 H→P9→P10 비교.
- `02_Renders/Final_8Directions.png`, `Final_8Directions.gif` — 동일 밀도장을8방향에서 본 표본. GIF는256색 미리보기이므로 미세 입자 판정은 PNG 원본으로 한다.
- `Gemini_Reviews_KO.md`, `03_Evaluation` — 사전 분석1회와 후보 평가4회의 요약/원문·패킷·실제 모델·구독 검사·이미지 읽기 감사 기록.
- `implementation_decisions.md`, `04_Validation`, `05_Source` — GPT의 채택·기각·정정, 실제 수치, 재현 스크립트와 계약.
- `01_Blender/CloudCottonBoundary.blend` — 중간 실험을 보존한 연구 씬. 검증 중 실패한 P1–P9도 원본/PNG/계약으로 남겼다. 권장 결과는 P10이다.

## 이번 접근과 보정 내용

불투명 코어 위에 안개를 덧대는 방식은 두 겹 윤곽과 비닐막이 생겨 기각했다. 최종 결과는 가이드의 signed distance를 토대로 회전된3D 군집장에서 짧은 방사형 솜뭉치들을 부드럽게 합친 **하나의 밀도장**이다. 가장자리에서 광학 두께가0으로 감쇠하고 내부는 고밀도로 이어진다. 이미지 후처리 블러는 없다. 색은 곡면/거시 법선과 캐비티를 이용한 별도 아트 라이팅 필드다. 물리적 다중 산란이나 Cloud Paint의 원본 셰이더를 복원한 것으로 주장하지 않는다.

P8의 해상도 이하 노이즈와 직접 차분 격자 실금을 제거했고, P9의 과한 평활화에서 벗어나 P10에 해상도로 분해 가능한 미세 군집과 짧은 감쇠를 넣었다. 노멀 범프나 플레인 코팅을 더하지 않았다. 기본 가이드의 메시·로브는 유지했으며 실제 보이는 외곽은 밀도장으로 바뀌었다. 따라서 이 작업을 같은 렌더 기하 위 재질 교체라고 표현하지 않는다.

## 확인한 사항

- 재개봉 후 상대 VDB 경로가 정상 로드됐고 실제 그리드는 density FLOAT / color VECTOR_FLOAT다. 최종 씬에 렌더되는 메시나 카드가 없다.
- Gemini가 본 P10 정면·외곽 확대와 최종 씬 렌더, 재개봉 후 정면의 RGB 픽셀이 전부 일치했다.
- 숨겨진 독립 가이드 `CB_AuthoringShape`는3078정점/19로브와 Tower_Growth·Wind_Lean·Spread를 보존한다. 가이드의 평가된188,496삼각형 기하 해시는 기존 H와 일치한다.
- VDB의 밀도0~36과 색 값은 유한값이다. 원본 H/R5 파일은 이전 전달 manifest와 해시가 일치한다.
- 실제 알파5~95% 픽셀은 H {stats['H']['pixels_alpha_5_to_95_percent']:,}개, P10 {stats['P10']['pixels_alpha_5_to_95_percent']:,}개였다. 이는 광학 전이 기록이며 품질 점수가 아니다.
- P9/P10의 실제 볼륨 샘플은256으로 같았다. 초기 요청문512/1024는 RNA 상한으로 제한된 요청값을 잘못 설명한 것이므로 정정했다. 해당 요청값 비교를 성과로 계산하지 않는다. 실제192/256 정지 이미지 비교도 GPU/시간 안정성 통과를 뜻하지 않는다.

## 편집과 재현

가이드를 보이게 한 뒤 입력 메시나 변형 키를 수정하고 `finalize_cotton_boundary.py`의 `rebake_authoring()`을 Blender MCP로 실행하면 새로운 density/color VDB를 만들 수 있다. 이 가시 에셋은 **프레임1 정적 베이크**이며 타임라인이나 키 편집에 자동으로 변형되지 않는다. 아트 라이팅 색도 베이크돼 있어 조명 방향을 실시간으로 바꾸는 기능은 없다. 재현 순서는 `05_Source/REPLAY_KO.md`를 읽는다. 모든 Blender 작성·베이크·렌더는 Blender MCP를 통해 수행했다.

## 남은 차이와 모호한 부분

1. **근접 명암 경계의 구슬 같은 점묘(P1)** — 미세 방사형 커널과 양의 색 붓결이 독립된 원형 알갱이처럼 보이는 부분이 남는다. 원본의 여러 방향으로 겹친 면적인 붓터치와 완전히 같지 않다.
2. **균일한 미세 보풀과 부족한 중간 위계(P1)** — 솜털은 생겼지만 기본 로브의 호 위에 같은 크기의 잔보풀이 촘촘히 놓인 인상이 남는다. 원본처럼 여러 보풀이 비대칭으로 뭉쳐 큰 윤곽을 깨는 중간 규모와 테두리 직후 깊은 음영 낙차가 더 필요하다.
3. **측후면 로브 반복(P2)** — 기본 가이드의 비슷한 구형 로브와 수평 잘록함이 남는다. 이번에는 사용자의 요청에 따라 경계를 우선했다.
4. 원본 GIF의1~2픽셀 입자가 실제 의도된 솜털인지 압축/디더링/뷰포트 샘플링 노이즈인지는 미확인이다. 원본 소스나 실측이 없으므로 절대 cm 규모도 확정하지 않는다. 원본과 같은 노드/코드/셰이더 공유 여부도 모른다.
5. **실시간 게임용 최적화·Unity 이식은 미수행**이다. 캐시가 약{cache_mb:.1f}MB인 Blender 품질 기준 원형이며, 이 크기를 게임에서 그대로 쓰도록 권장한 것이 아니다. LOD·압축·저해상도 SDF+공유 미세 밀도장·GPU 비용은 후속 설계가 필요하다.
6. 8방향 PNG/GIF는 추가 평가 자료다. 전체 연속 회전의 미세 깜빡임,151프레임 변형, 관통 비행, 날씨/광역 운해 안정성을 통과 판정하지 않았다. 이번에는 Unity/기존 운해/날씨 코드에 손대지 않았다.

## 보존 및 자동 승인 검토

최종 파일에서 다른 씬/오브젝트를 일괄 삭제하고 orphan purge로 정리하려던 동작은 **삭제 범위의 명시적 승인 부재**를 이유로 자동 승인 검토가 실행 전에 거부했다. 이 삭제를 우회하지 않았으며, 정리를 생략하고 기존 씬을 보존했다. 파일은 최종 씬 CB_FinalCotton이 활성화된 상태로 열린다. 구름 보강 결과와 평가 자료의 전달에는 영향이 없다.
'''
    (ROOT / 'REPORT_KO.md').write_text(report, encoding='utf-8')
    source_names = ['build_cotton_boundary.py', 'bake_cotton_volume.py', 'bake_micro_cotton.py', 'finalize_cotton_boundary.py',
                    'prepare_cotton_boundary.py', 'package_cotton_boundary.py', 'build_cloud_shader_study.py',
                    'review.py', 'review.schema.json', 'cli-lock.json', 'requirements.txt', 'Install-ReviewCLI.ps1']
    for name in source_names:
        shutil.copy2(WORKSPACE / 'Tools/GeminiReview' / name, ROOT / '05_Source' / name)
    for name in ['README.md', 'SHARED_GOALS_KO.md', 'REVIEW_PROTOCOL_KO.md']:
        shutil.copy2(WORKSPACE / 'Docs/GeminiVisualReview' / name, ROOT / '05_Source' / name)
    (ROOT / '05_Source/REPLAY_KO.md').write_text('''# 재현

최종 .blend와 07_Volume의 상대 경로를 유지한다. Blender5.2의 bundled openvdb/NumPy를 사용했고 별도 유료 API는 쓰지 않았다.

- 기존 H를 연 뒤 build_cotton_boundary.py를 Blender MCP execute_blender_code로 읽어 build()하고 P1/P2를 비교했다. refine_local_boundary()와 coherent_cotton_profile()은 P3–P6 연구다. P3 초기는 normal grid enum 오류가 있었고 이후 VECTOR_FLOAT로 교정했다. unified_density_profile()의 P7은 실패 경로라 최종 재현에 필요 없다.
- bake_cotton_volume.py의 bake()/install()/render_baked()가 P8/P9의 단일 실제 density/color VDB를 생성한다.
- 최종은 bake_micro_cotton.py의 bake_micro('P10', voxel=.0165)다. Blender MCP 안에서 실행한다. 연산이 긴 경우 MCP 응답 시간 제한과 무관하게 progress JSON·bake JSON·VDB가 완성됐는지 먼저 확인하고 중복 실행하지 않는다.
- finalize_cotton_boundary.py의 build_asset() 또는 이미 있는 씬에서는 update_selected_cache(), render_validation_set(), orientation_samples(), save_final(), verify_asset()를 실행한다. 이전 씬을 삭제하는 함수는 없다.
- 최종 파일에서 source를 편집한 뒤 rebake_authoring('새이름', frame=1)을 호출하면 독립 가이드로 다시 구울 수 있다. 빛은 색에 구워져 있으므로 다른 아트 라이팅은 색 그리드 재베이크가 필요하다.
- .py의 ROOT/BASE는 현재 작업 경로를 명시한다. 다른 위치에서는 이를 바꾼다. 평가 도구는 구독 Argon High 모델/사용량/실제 이미지 읽기 검사를 수행한다. 요청서의 과거512/1024 표기는 metadata errata를 읽고 actual256으로 이해한다.

실험을 전부 다시 실행해야 최종 파일을 열 수 있는 것은 아니다. 최종 VDB와 .blend만 정상 상대 위치에 있으면 렌더 가능하다.
''', encoding='utf-8')
    reference_packet = ROOT / '03_Evaluation/packets/20261105-115717-110014-prepared/references'
    for name in ['gif-frame-0000.png', 'gif-frame-0046.png']:
        shutil.copy2(reference_packet / name, ROOT / '06_Reference' / name)
    (ROOT / 'RESEARCH_NOTES_KO.md').write_text('''# 조사 근거와 한계

원본은 사용자 GIF 및 기존 Cloud Paint/RealCloud 영상 분석 자료다. 기존 해석은 CloudPaint_FrameworkCheck_2026-11-04와 CloudPaint_Rebuild_2026-11-04에 보존돼 있다.

공식 [Blender 볼륨 객체 개발 문서](https://developer.blender.org/docs/features/objects/volume/)와 [Mesh to Volume 설명](https://docs.blender.org/manual/en/latest/modeling/modifiers/generate/mesh_to_volume.html)을 검색했다. 이번 본문 조회는402 오류여서 내용을 읽었다고 주장하지 않는다. 실제 구현의 데이터 타입·모디파이어 속성·상한은 Blender 런타임 RNA와 bundled OpenVDB의 메서드 문서를 조회해 확인했다.

RealCloud/Cloud Paint의 원본 노드·셰이더 소스는 갖고 있지 않다. 단일 밀도장과 미세 커널 군집은 GPT가 새로 설계한 구현이며, 원본이 반드시 같은 VDB 구조라는 증거는 아니다. GIF의 압축 입자를 의도된 질감으로 확정하지 않는다.
''', encoding='utf-8')
    files = []
    for path in sorted(ROOT.rglob('*')):
        if path.is_file() and path.name not in {'manifest_sha256.json', 'delivery_check.json'}:
            files.append({'path': path.relative_to(ROOT).as_posix(), 'bytes': path.stat().st_size, 'sha256': digest(path)})
    write_json('manifest_sha256.json', {'files': files})
    mismatches = [item['path'] for item in files if digest(ROOT / item['path']) != item['sha256']]
    write_json('delivery_check.json', {'checked_files': len(files), 'mismatches': mismatches,
                                     'total_bytes': sum(item['bytes'] for item in files)})
    assert not mismatches
    print(json.dumps({'files': len(files), 'pngs': checks['png_count'], 'gemini_runs': len(records),
                      'final_verdict': records[-1]['verdict'], 'cache_MB': cache_mb,
                      'pixel_checks': comparisons, 'mismatches': mismatches}, ensure_ascii=False))


if __name__ == '__main__':
    package()
