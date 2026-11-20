"""Bundle explicit results, limitations, and evidence without executing Gemini advice."""

import hashlib
import json
import shutil
from pathlib import Path
from PIL import Image, ImageChops, ImageDraw, ImageStat

ROOT = Path('D:/AI/Codex/CloudPaint_ShaderStudy_2026-11-04')
WORKSPACE = Path('D:/Dev/ClouDream')


def write_json(relative, data):
    """Write reviewable numerical facts in UTF-8."""
    (ROOT / relative).write_text(json.dumps(data, ensure_ascii=False, indent=2), encoding='utf-8')


def digest(path):
    """Hash file bytes for preservation and delivery checks."""
    return hashlib.sha256(path.read_bytes()).hexdigest()


def contact(names, filename, columns, width=440):
    """Compose labeled originals without changing the underlying native renders."""
    rows = (len(names) + columns - 1) // columns
    height = int(width * .8) + 36
    board = Image.new('RGB', (columns * width, rows * height), '#151b26')
    draw = ImageDraw.Draw(board)
    for index, name in enumerate(names):
        image = Image.open(ROOT / '02_Renders' / (name + '.png')).convert('RGB')
        image.thumbnail((width, height - 36))
        x = index % columns * width
        y = index // columns * height
        board.paste(image, (x, y + 30))
        draw.text((x + 12, y + 10), name, fill='white')
    board.save(ROOT / '02_Renders' / filename)


def record_reviews():
    """Preserve Gemini conclusions separately from GPT's implementation decisions."""
    runs = sorted((ROOT / '03_Evaluation/runs').glob('*-visual-review'))
    records = []
    text = ['# Gemini Argon High 시각 평가 원문 요약', '',
            '구독 계정으로 실행한 3회 평가다. 코드/Blender 조작은 GPT가 수행했다. 응답은 관측·가설이며 원본 구현의 증명이 아니다.', '']
    for index, run in enumerate(runs, 1):
        review = json.loads((run / 'review.accepted.json').read_text(encoding='utf-8'))
        audit = json.loads((run / 'event_audit.json').read_text(encoding='utf-8'))
        assert audit['runtime_model'] == 'gemini-4-argon-high'
        assert audit['all_selected_images_read']
        assert audit['only_read_or_completion_tools_observed']
        assert not review['missing_image_ids']
        records.append({'run': run.name, 'verdict': review['verdict'], 'model': audit['runtime_model'],
                        'image_count': len(review['seen_images']), 'all_selected_images_read': True})
        text += [f'## 평가 {index} — {run.name}', '', review['summary'], '', '### 개별 지적', '']
        for finding in review['findings']:
            text += [f"- **{finding['id']} / {finding['priority']}** — {finding['image_id']} {finding['region_xywh']}",
                     '  - 관측: ' + finding['observation'], '  - 가설: ' + finding['hypothesis'],
                     '  - 제안: ' + finding['suggestion'], '']
        text += ['### 판정할 수 없는 항목', '', *['- ' + item for item in review['not_assessable']], '']
    text += ['## GPT의 사실 정정', '',
             '평가 3 요약 일부에서 범프 후보를 B라고 부른 것은 후보명 오기다. B는 원래 R5이고 추가 Bump 노드가 없다. '
             '추가 범프 후보는 D다. 재개봉 검사에서 B/F/G/H의 Bump 노드는 0개, D는 1개로 확인했다. '
             '또한 한 실험의 결과를 모든 볼륨·모든 투명도·모든 범프 방식에 대한 일반적 금지로 확대하지 않는다.', '']
    (ROOT / 'Gemini_Reviews_KO.md').write_text('\n'.join(text), encoding='utf-8')
    return records


def package():
    """Create the final evidence set and check the actual chosen asset against reviewed input."""
    failed = ROOT / '04_Validation/Volume_Experiments'
    failed.mkdir(exist_ok=True)
    for name in ['E_Debug.png', 'E_PaintedVolume_Front.png', 'E_PaintedVolume_Front.json']:
        source = ROOT / '02_Renders' / name
        if source.exists():
            source.replace(failed / name)
    checkpoint = ROOT / '01_Blender/Cloud_ShaderStudy.blend1'
    if checkpoint.exists():
        checkpoint.replace(ROOT / '04_Validation/Cloud_ShaderStudy.recovery.blend1')
    reviews = record_reviews()
    contact(['B_R5Surface_Front', 'H_StrokePaint_Front', 'B_R5Surface_Close', 'H_StrokePaint_Close'],
            'Before_After.png', 2, 640)
    contact(['Final_Deform_' + str(frame) for frame in [1, 31, 61, 91, 121]], 'Final_Deformations.png', 5, 360)
    contact(['Final_Motion_' + str(frame) for frame in range(10, 19)], 'Final_Consecutive_Frames.png', 3, 440)
    renders = ROOT / '02_Renders'
    difference = ImageChops.difference(Image.open(renders / 'H_StrokePaint_Front.png').convert('RGB'),
                                      Image.open(renders / 'Final_Editable_Front.png').convert('RGB'))
    assert difference.getbbox() is None
    old_root = Path('D:/AI/Codex/CloudPaint_Rebuild_2026-11-04')
    old_manifest = json.loads((old_root / 'manifest_sha256.json').read_text(encoding='utf-8'))
    old_record = next(item for item in old_manifest['files'] if item['path'] == '03_Blender/CloudPaintStudy.blend')
    old_hash = digest(old_root / old_record['path'])
    assert old_hash == old_record['sha256']
    reopened = json.loads((ROOT / '04_Validation/native_reopen.json').read_text(encoding='utf-8'))
    assert reopened['active_scene'] == 'CF_FinalAsset'
    assert reopened['source_mesh_independent'] and reopened['shape_keys_independent'] and reopened['generator_independent']
    assert len(reopened['retained_materials']) == 8
    assert not reopened['final_scene_volume_objects']
    topology = []
    for path in sorted((ROOT / '04_Validation').glob('Final_*.json')):
        data = json.loads(path.read_text(encoding='utf-8'))
        if 'connected_components' in data:
            assert data['connected_components'] == 1
            assert data['boundary_edges'] == data['nonmanifold_edges'] == 0
            assert data['positions_normals_finite']
            topology.append({'record': path.name, 'frame': data['frame'], 'triangles': data['triangles']})
    frozen = json.loads((ROOT / '04_Validation/frozen_input.json').read_text(encoding='utf-8'))
    controls = []
    for path in sorted(renders.glob('*.json')):
        data = json.loads(path.read_text(encoding='utf-8'))
        if 'geometry_sha256' in data:
            assert data['geometry_sha256'] == frozen['geometry_sha256']
            controls.append(path.name)
    proof = {'selected': 'CF_H_StrokePaint', 'gemini_reviews': reviews,
             'native_reopen_passed': True, 'retained_comparison_materials': reopened['retained_materials'],
             'strict_geometry_comparisons': controls, 'strict_geometry_hash': frozen['geometry_sha256'],
             'reviewed_H_vs_live_final_RGB_pixel_identical': True,
             'mean_RGB_absolute_difference': ImageStat.Stat(difference).mean,
             'original_R5_preserved': True, 'original_R5_sha256': old_hash,
             'topology_records': topology, 'static_and_deformation_png_count': len(list(renders.glob('*.png'))),
             'temporal_visual_review': '9 half-resolution consecutive frames supplied as additional evidence, NOT submitted to the three static shader reviews; no temporal pass claimed',
             'unity_modified': False}
    write_json('04_Validation/verification_summary.json', proof)
    (ROOT / 'implementation_decisions.md').write_text('''# GPT 구현 판단

1. A–D: R5 평가 메시의 위치·면 인덱스를 고정했다. 실제 장면 조명도 같지만 B/D 계열은 고정 방향 아트 라이팅이며 물리 조명에 반응하는 A/C와 동일 모델은 아니다. E는 같은 입력에서 밀도/기울기 그리드를 만드는 별도 표현 실험으로, 동일 렌더 기하 비교에 넣지 않았다.
2. 평가 1 F1/F4 채택: D의 추가 고주파 범프를 기각했다. B에서 F를 새로 만들어 붓터치를 색 램프 직전의 스칼라 명암 전이에만 적용했다. F3 채택: 거시 법선 비중 .18→.42, 캐비티 대비 .70/.30→.82/.18로 조정했다.
3. 평가 1 F2 검증: G의 좁은 grazing 투명도를 F와 비교했다. 평가 2의 내부 능선 이중 윤곽 지적을 받아 G를 기각했다. 최종 H는 불투명하다. 모든 외곽 기법이 불가능하다는 뜻은 아니다.
4. 평가 2의 셀 반점·하이라이트 평탄화·측후면 고립광 지적 채택: H에서 F의 감산형 셀 색 경로를 출력에서 제거하고 양의 방향성 노이즈 스트로크를 중첩했다. 전이 폭 .26→.34, 명부 램프 종점 .86→.99, 명부 저대비 변화 .045, 거시 광원 방향 게이트를 적용했다. 새 범프/카드/표면 코팅은 없다.
5. 평가 3: Gemini가 H를 후속 Blender 연구 기준으로 추천했다. GPT는 정면/근접/측후면 자료와 실제 노드 구조를 확인하고 H를 채택했다. ready_for_gpt_review는 모델의 검토 추천이며 완성/게임 준비 판정이 아니다. 수직 결·잔여 얼룩·차가운 명부·V자 골짜기·구형 외곽은 남은 한계로 공개한다.
6. 기하 핀치 제거/로브 위계 갱신은 이번 고정 기하 실험과 분리해 보류했다. 볼륨 C는 저조명 대조군, E는 출력 미해결로 기각이 아니라 미완성이다. 원본 RealCloud/Cloud Paint의 밀도식·셰이더·노드 공유 여부를 확정하지 않는다.
7. 편집본: R5 입력 메시·변형 키·노드 그룹을 독립 복사하고 Set Material에 H를 할당했다. 기본 프레임의 기하 해시와 H 정면 평가 이미지/편집본 렌더의 RGB 전체 픽셀이 일치한다. 5개 변형 표본과 연속9프레임의 연결성/유한값을 검사했다. 9프레임은 추가 평가 자료이며 Gemini 시각 안정성 검사를 받은 것이 아니다.
8. 복구: 선택용 Material 입력을 실행 중인 복사 GN 모디파이어에 추가하던 경로에서 Blender가 종료됐다(WinError10054 후 프로세스 부재). 정확한 엔진 원인은 미확정이다. 직전 저장본으로 재시작했고 해당 인터페이스 추가를 제거했다. 새 복사 노드 그룹의 기존 Set Material만 변경하는 경로가 정상 완료됐으며 저장본 재개봉까지 검증했다. 미사용 재질이 재개봉 때 누락되지 않도록 8개 비교 재질의 보존 플래그도 설정하고 실제 재개봉으로 확인했다.
9. 평가문 교정: 평가3 일부 요약은 B를 범프 후보로 잘못 지칭한다. 실제 추가 Bump는 D에만 1개다. Gemini의 관측과 코드 사실을 구분해 채택했다.
''', encoding='utf-8')
    report = f'''# Cloud Paint 고정 형상 셰이더 보강

작업 시작 2026-11-04, 마무리 2026-11-05. 폴더 날짜는 시작일을 유지한다.

## 결과

R5의 형상을 고정하고 생성 기하와 화풍 층을 분리해 비교했다. 최종 채택은 **H / StrokePaint**다. 추가 범프와 grazing 투명도를 제외하고, 거시 명암 통합·명암 전이의 밝은 방향성 붓터치·명부 계조·측후면 고립광 억제를 보강했다. Gemini Argon High 구독 평가 3회를 거쳤고 마지막 판정은 **ready_for_gpt_review**였다. 이는 후속 Blender 기준 추천이며 원본과 동일하거나 게임용 완성이라는 뜻이 아니다.

## 열어볼 자료

- `01_Blender/Cloud_ShaderStudy.blend`: 활성 씬 `CF_FinalAsset`, 오브젝트 `CF_Cloud_Editable`, 재질 `CF_H_StrokePaint`. 별도 씬 `CF_ShaderComparison`에 A–H 비교 실험이 남아 있다. 재개봉 검증 완료.
- `02_Renders/Before_After.png`: 같은 카메라/형상의 R5 대 H 전체·근접 비교. `StrokePaint_Comparison.png`는 B/F/H 다방향 비교. 고해상도 원본 별도 보존.
- `02_Renders/Final_Deformations.png`: 프레임1/31/61/91/121 상태. `Final_Consecutive_Frames.png`: 연속10–18프레임, 640×512 원본. 상태 표본은1280×1024. 전체 렌더/보드 PNG {proof['static_and_deformation_png_count']}개.
- `Gemini_Reviews_KO.md`, `implementation_decisions.md`: 모델의 평가와 GPT의 채택·기각·정정을 분리했다.
- `03_Evaluation`: 공통 목표/GIF 참조가 포함된 제출 패킷, 이미지 해시, 요청서, 실제 모델·구독 검사, 원시 이벤트와 응답, 이미지 읽기 감사 로그.
- `04_Validation`: 기하/재개봉/원본 보존 검증, 실패 볼륨 실험과 복구 체크포인트.
- `05_Source`: GPT 작성 Blender 스크립트와 평가 도구·계약의 스냅샷. 모든 Blender 생성/변경/렌더는 MCP로 실행했다.

## 편집 방법

`CF_Cloud_Editable`의 Basis 가이드 메시를 편집하거나 `Tower_Growth`, `Wind_Lean`, `Spread` 변형 키를 조절한다. 타임라인1–151에 기존 변형 키프레임이 보존돼 있다. 모디파이어의 복사 노드 그룹 `CF_EditableShapeToCloud`에서 기존 `Set Material` 노드로 H/F/B를 고를 수 있다. 런타임 Material 입력을 새로 추가하는 방식은 복구 후 제외했다. H 재질은 절차형이라 별도 그림 텍스처가 필요 없다. 입력3078정점/19로브를 유지하고 최종 평가 표면을 실시간 재생성한다.

## 검증 범위

고정 형상 비교 렌더 {len(controls)}개의 위치/면 해시가 모두 일치한다. 기본 자세는94,250정점/188,496삼각형, 연결성1개, 경계/비다양체0개, 좌표·법선 유한값이다. 편집본도 같은 기하 해시이며 평가 H 정면과 편집본 정면의 RGB 픽셀이 전부 일치한다. 변형 및 연속 표본도 연결성/유한값 검사를 통과했다. 변형 시 토폴로지와 삼각형 수는 변하므로 고정 토폴로지 애니메이션으로 오해하면 안 된다. 원본 R5 SHA-256은 이전 manifest와 일치한다.

## 정확히 재현하지 못한 부분과 남은 한계

- 원본 소스가 없어 RealCloud와 Cloud Paint가 실제 같은 노드/코드를 공유하는지, 최종 밀도·노멀·붓터치 함수가 무엇인지는 미확인이다. 이번 결과는 채택한 원리를 토대로 GPT가 새로 작성한 독립 구현이다.
- Gemini가 H를 상대적으로 추천했지만, 수직으로 빗질한 듯한 결과 중간톤 얼룩이 남았다. 레퍼런스처럼 각 로브 곡률을 감싸는 다방향 짧은 붓터치를 아직 정확히 구현하지 못했다. 정면 크림색 명부도 레퍼런스보다 좁고 차갑다.
- 동일 기하를 유지했으므로 V자 골짜기 핀치, 측후면의 비슷한 구체 반복, 단단한 구형 실루엣은 남는다. G의 단순 grazing 투명도는 내부 이중 윤곽 때문에 기각했다. 보송한 외곽이 해결됐다고 주장하지 않는다.
- C 물리 볼륨은 저조명/저대비 미완성이고, E 그리드 볼륨은 이 런타임에서 가시 렌더를 얻지 못했다. C/E는 최종 선택 대상이 아니다. 볼륨 방식 일반의 한계로 결론 내리지 않는다.
- 이번 3회 시각 평가는 고정 카메라 정지 렌더를 대상으로 했다. 후속 연속9프레임은 추가 평가 자료이며 전체151프레임의 미세 깜빡임·무늬 이동·시간 안정성을 통과 판정하지 않았다.
- Unity 이식, 광역 운해·날씨 변경, HDRP/TAA/GPU 성능·LOD/베이크는 이번에 수행하지 않았다. 현재188k 수준 표면을 게임용 최적화 완료라고 부르지 않는다.
'''
    (ROOT / 'REPORT_KO.md').write_text(report, encoding='utf-8')
    source_names = ['build_cloud_shader_study.py', 'enhance_cloud_shader_study.py', 'finalize_cloud_shader_study.py',
                    'prepare_shader_review.py', 'package_cloud_shader_study.py', 'build_cloud_paint_study.py',
                    'review.py', 'review.schema.json', 'cli-lock.json', 'requirements.txt', 'Install-ReviewCLI.ps1']
    for name in source_names:
        shutil.copy2(WORKSPACE / 'Tools/GeminiReview' / name, ROOT / '05_Source' / name)
    for name in ['README.md', 'SHARED_GOALS_KO.md', 'REVIEW_PROTOCOL_KO.md']:
        shutil.copy2(WORKSPACE / 'Docs/GeminiVisualReview' / name, ROOT / '05_Source' / name)
    (ROOT / '05_Source/REPLAY_KO.md').write_text('''# 재현 순서

원본 R5를 Blender에서 열고 Blender MCP execute_blender_code로 스크립트를 읽어 실행한다. 경로 상수는 이번 원본/출력 루트를 기준으로 한다. 기존 연구 씬을 덮어쓰는 build는 의도적으로 차단돼 있다.

1. build_cloud_shader_study.py: build(), A/B/C/D의 render()와 save(). E는 미완성 별도 실험.
2. enhance_cloud_shader_study.py: build_refinements(), render_refinements(). 평가1 후 GPT가 작성한 F/G다.
3. 같은 파일: stroke_refinement(), H의 Front/Close/Side/Back render(). 평가2 후 GPT가 작성했다.
4. finalize_cloud_shader_study.py: clean_failed_volume(), live_asset('CF_H_StrokePaint'), final_render(), save_final(). 재개봉 후 validate_live().
5. 시스템 Python의 prepare_shader_review.py 기본/--refined/--stroke와 review.py prepare/review로 3개 평가 패킷을 만들었다. 구독 Argon High 사전/런타임 모델 검사 필수. 마지막 package_cloud_shader_study.py는 보고/보드/manifest를 만든다.

이 스냅샷은 설명과 재현용이며 신규 코드/원본 노드 자체의 진실성은 최종 .blend와 수치 검증으로 대조한다. Gemini 반환 코드나 명령은 실행하지 않는다. C/E 실패 기록과 Blender 복구 제약은 implementation_decisions.md를 읽는다.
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
    print(json.dumps({'files': len(files), 'renders_and_boards': proof['static_and_deformation_png_count'],
                      'reviews': reviews, 'controls': len(controls), 'mismatches': mismatches}, ensure_ascii=False))


if __name__ == '__main__':
    package()
