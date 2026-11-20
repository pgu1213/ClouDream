"""Prepare size-class galleries, reusable-source documentation and transparent bounded QA results."""

from pathlib import Path
import json
import shutil
import hashlib
import numpy as np
from PIL import Image, ImageDraw, ImageFont
from cloud_suite_config import ROOT, R5, STYLE_R2, SUNS, hash_for
from review_cloud_suite import fit

IDS = ['S01', 'S02', 'S03', 'M01', 'M02', 'M03', 'L01', 'L02', 'L03']
LABELS = {'S01': 'Compact puff', 'S02': 'Wind ribbon', 'S03': 'Separated wisps',
          'M01': 'Rising tower', 'M02': 'Anvil', 'M03': 'Open ring / topology test',
          'L01': 'Multiple rising cells', 'L02': 'Layered bank', 'L03': 'Arched bridge'}


def font(size):
    """Keep evidence text consistent and readable at full gallery resolution."""
    return ImageFont.truetype('C:/Windows/Fonts/arial.ttf', size)


def galleries():
    """Present all nine actual clouds with identical normalized framing and explicit physical dimensions."""
    board = Image.new('RGB', (1800, 1660), '#111c29')
    draw = ImageDraw.Draw(board)
    draw.text((16, 10), 'ONE SHARED STYLE / 9 SHAPES / SMALL, MEDIUM, LARGE', font=font(30), fill='white')
    draw.text((16, 50), 'Normalized camera framing. Labels show physical size; no per-cloud art overrides.', font=font(21), fill='#b9c8db')
    for index, key in enumerate(IDS):
        source = json.loads((ROOT / '07_Data' / key / 'source.json').read_text())
        x = index % 3 * 600
        y = index // 3 * 520 + 90
        board.paste(fit(ROOT / '02_Renders/R2_WORLD' / (key + '_Front_L0.png'), 590, 472), (x + 5, y + 35))
        draw.text((x + 12, y), key + ' / ' + LABELS[key] + ' / ~' + str(source['world_extent']) + 'm', font=font(22), fill='#f0d2a0')
    board.save(ROOT / '08_Record/Cloud_SML_Gallery.jpg', quality=96)
    for category, keys in [('Small', IDS[:3]), ('Medium', IDS[3:6]), ('Large', IDS[6:])]:
        category_board = Image.new('RGB', (1800, 1110), '#111c29')
        cd = ImageDraw.Draw(category_board)
        cd.text((16, 12), category.upper() + ' / same policy, palette and lighting / front and automatic closeup', font=font(25), fill='white')
        for column, key in enumerate(keys):
            cd.text((column * 600 + 12, 56), key + ' ' + LABELS[key], font=font(22), fill='#f0d2a0')
            for row, view in enumerate(['Front', 'Close']):
                category_board.paste(fit(ROOT / '02_Renders/R2_WORLD' / (key + '_' + view + '_L0.png'), 590, 472),
                                     (column * 600 + 5, 95 + row * 500))
        category_board.save(ROOT / '08_Record' / (category + '_Details.jpg'), quality=95)
    lights = Image.new('RGB', (1600, 3100), '#111c29')
    ld = ImageDraw.Draw(lights)
    ld.text((12, 8), 'ALL 9 SHAPES / FOUR FRESHLY BAKED SUN DIRECTIONS / WORLD DENSITY SPACE', font=font(21), fill='white')
    for row, key in enumerate(IDS):
        for sun in range(4):
            x = sun * 400
            y = row * 340 + 35
            lights.paste(fit(ROOT / '02_Renders/R2_WORLD' / (key + '_Front_L' + str(sun) + '.png'), 395, 316), (x, y + 22))
            ld.text((x + 8, y), key + ' / Sun' + str(sun), font=font(18), fill='#f0d2a0')
    lights.save(ROOT / '08_Record/All_Shapes_Four_Lights.jpg', quality=94)
    original = Image.open(ROOT / '02_Renders/Actual_Size_Lineup.png').convert('RGB')
    lineup = Image.new('RGB', (1600, original.height + 70), '#111c29')
    lineup.paste(original, (0, 70))
    ld = ImageDraw.Draw(lineup)
    ld.text((12, 10), 'ACTUAL 3D SIZE / one camera / S01 ~3m, M01 ~10m, L01 ~26m', font=font(26), fill='white')
    ld.text((12, 43), 'Self-shadow caches only; this scene does not validate inter-cloud shadowing.', font=font(18), fill='#b9c8db')
    lineup.save(ROOT / '08_Record/Actual_Size_Comparison.jpg', quality=95)
    print('NINE_CLOUD_GALLERIES_READY')


def reopened_pixels():
    """Verify actual delivered small/medium/large scenes against their evaluated renders."""
    results = []
    for key in ['S02', 'M02', 'L01']:
        expected = np.asarray(Image.open(ROOT / '02_Renders/R2_WORLD' / (key + '_Front_L0.png')), dtype=np.float32)
        actual = np.asarray(Image.open(ROOT / '02_Renders/Reopened' / (key + '.png')), dtype=np.float32)
        delta = abs(expected - actual)
        result = dict(id=key, identical=bool(np.array_equal(expected, actual)), mean_difference=float(delta.mean()), maximum_difference=float(delta.max()))
        assert result['identical']
        results.append(result)
    (ROOT / '04_Validation/reopened_pixel_comparison.json').write_text(json.dumps(results, indent=2))
    return results


def reports():
    """Explain the actual generalization evidence and its remaining geometric/light limitations."""
    rows = []
    for key in IDS + ['T01', 'C00']:
        source = json.loads((ROOT / '07_Data' / key / 'source.json').read_text())
        fields = json.loads((ROOT / '07_Data/R2' / key / 'fields.json').read_text())
        rows.append(dict(id=key, category=source['category'], label=source['label'], extent=source['world_extent'],
                         strokes=[fields['large_count'], fields['small_count']], style=fields['style_sha256'], overrides=fields['overrides']))
    assert len(set(row['style'] for row in rows)) == 1
    (ROOT / '04_Validation/asset_catalog.json').write_text(json.dumps(rows, indent=2))
    reviews = []
    for path in sorted((ROOT / '03_Evaluation/runs').glob('*/review.accepted.json')):
        value = json.loads(path.read_text(encoding='utf-8'))
        reviews.append('## ' + path.parent.name + '\n\n' + value['summary'])
    (ROOT / 'Gemini_Reviews_KO.md').write_text('\n\n'.join(reviews), encoding='utf-8')
    numerical = json.loads((ROOT / '04_Validation/R2_numerical_contract.json').read_text())
    materials = json.loads((ROOT / '04_Validation/shared_material_audit.json').read_text())
    scale = json.loads((ROOT / '04_Validation/scale_image_comparison.json').read_text())
    body = '''# 소형·중형·대형 회화 구름 — 형태 전이와 공통 파이프라인

소형3종, 중형3종, 대형3종을 실제 만들었다. 외부 Suzanne 메시(T01)와 이전 구름을 공통 베이커로 다시 만든 대조(C00)도 있다. 최종은 **R2 공통 기하 적응 정책 + 명시적 WORLD 밀도 공간**이다. 구독 Gemini `gemini-4-argon-high`가 시각 분석/평가를 맡고 GPT가 코드·에셋·검증을 수행했다. Unity는 변경하지 않았다.

## 자료

- `06_Blender/Cloud_Shape_Library.blend`: Small/Medium/Large 각3씬, Stress/Control 각1씬, 실제 크기 비교1씬. 한 구름은 볼륨2개/분리 View Layer2개이며 가시 메시·플레인은0개다.
- `06_Blender/Source_Meshes.blend`: 편집 가능한 입력 메시11개. 메시를 바꾸면 새 밀도·법선·차폐를 다시 구워야 한다.
- `08_Record/Cloud_SML_Gallery.jpg`:9종 전체. `Small/Medium/Large_Details.jpg`: 크기군별 정면·근접.
- `08_Record/Actual_Size_Comparison.jpg`: 3m/10m/26m를 같은3D카메라에 배치한 실제 크기 비교.
- `08_Record/All_Shapes_Four_Lights.jpg`:9종×4방향 조명. `02_Renders/R2_WORLD`: 최종 원본1024×820. `R1`, `R2`는 초기 OBJECT 모드 실험이며 최종 근거로 혼용하지 않는다.
- `07_Data/R2/<ID>/fine.vdb`, `proxy.vdb`: 각 씬의 필수 캐시. `05_Source`: 공통 베이커·어댑터·GLSL·셰이더 템플릿. 나머지 수치 배열/이전 캐시는 재현 기록이다.

## 만든 형태

|구분|ID|형태|입력 최장축 기준 크기|
|---|---|---|---|
|소형|S01|작은 적운 덩어리|약3m|
|소형|S02|바람에 늘어진 리본|약4m|
|소형|S03|분리된 조각과 본체|약3.5m|
|중형|M01|위로 솟는 탑|약10m|
|중형|M02|모루형|약12m|
|중형|M03|구멍 있는 링, 위상 시험|약9m|
|대형|L01|여러 상승 셀|약26m|
|대형|L02|넓고 납작한 층|약32m|
|대형|L03|아치형 다리|약22m|

일반 갤러리는 최장축 기준 정규 프레이밍이다. 화면 크기가 같아도 실제 월드 크기가 같지는 않다. 캐시의 솜털 변위 때문에 가시 최장축은 표의 입력 크기와 약간 다르다.

## 특정 구름에 의존하던 부분을 바꾼 방법

1. 고정 `(0,0,4.2)` 중심/타원체 법선/이전 구름의 밀도·그림자를 재사용하지 않는다. 각 입력의 SDF에서 법선을 만들고 각 메시의 밀도를 따라 태양 차폐를 새로 계산한다.
2. 붓 개수는 표면적에 비례하고, 실제 안쪽 벽까지의 두께로 붓 폭·개수·법선 혼합을 조정한다. 길쭉한 형태에서는 면적 가중 주축을 표면 접선에 투영해 붓 흐름을 정렬한다. 매끈한 곳에서는 작은 노멀 흔들림을 줄인다.
3. 구멍·박막을 덜 훼손하도록 두께에 제한된 중간 규모 밀도 변위를 쓴다. 상수 팔레트/붓 비율/시드 등은 공통 화풍 설정이며, 자산 ID에 따른 색·노출·그림자 예외는 없다.
4. 메시의 월드 변환을 먼저 적용하고 중심과 최장축으로 정규화한다. 실제 크기로 배치할 때 `WORLD` 밀도 공간에서 밀도와 방출을 `1/scale`로 보정한다.
5. `export_existing_object`는 별도의 임의 메시 입력을 받는다. 렌더링 템플릿은 `05_Source/StyleTemplate.blend`로 독립 보존해 이전 구름 캐시에 의존하지 않는다.

## 검증

- 최종11입력의 스타일 해시1개, 실제 Fine/Lighting 재질 그래프도 각각1종이다. 유일한 재질 숫자 차이는 계산식 `1/world_scale`이다. 각 자산의 수작업 스타일 override는 빈 목록이다.
- 모든 입력의 밀도/필드 배열이 유한하고, 캐시 바깥6면의 밀도 최대값은0이다. 입력 메시 해시는11개 모두 다르며 새 베이크의 원본과 일치한다.
- 동일 메시를3m/10m/30m로 렌더한 가시 구름 영역의 평균 RGB 오차는 약0.136/0.118단계(255단계 기준),99백분위1단계, 최대2단계다. 수학적 크기 보정이 실제 렌더에서도 근사적으로 유지된다. 비트 단위 일치나 모든 크기에 대한 보장은 아니다.
- 입력을103.2,-45,12 이동하고7.3배 확대해도 정규화 후 최대 정점 차이는0.0000024, 삼각형 인덱스는 같다.
- 초기 OBJECT 모드에는 자동 불투명도 보정과 수동 보정이 중복됐다. 발견 후 WORLD로 명시해 고쳤고, 최종 비교는 전부 다시 렌더했다. 초기 평균오차를 최종 성능으로 포장하지 않는다.
- 소형/중형/대형 대표 씬의 실제 저장·재개방 렌더는 최종 제출본과 RGBA 평균/최대차0이다. 내장4방향 선택과 필수 상대 캐시도 확인했다.

## 보장 범위와 남은 차이

**특정 기존 구름에만 맞춘 구현은 제거했지만, 어떤 메시·어떤 광원에도 동일 품질을 보장했다고 결론내리지는 않는다.** 공통 스타일 코드가 여러 비율·위상에서 동작하는 것과 모든 입력이 자연스러운 구름이 되는 것은 다르다.

최종 Gemini 판단도 세 크기군의 공통 화풍은 지지하지만 범용 품질 보장은 통과시키지 않았다. 특히 외부 T01의 얇고 오목한 귀에서 구슬/다공성 반점으로 붓면이 무너지는 실패를 확인했다. 구름9종에서는 L02가 가장 자연스럽고, M03의 넓은 음부 평탄화와 L03의 구형 마디/접합부 집힘선이 가장 취약하다. 이 실패를 자산별 예외 보정으로 가리지 않았다.

- M03은 스타일이 전이돼도 여전히 도넛 같은 원시 링 인상이 남는다. 기하에 대·중규모 구름 로브가 없는 입력을 셰이더만으로 원본과 같은 적란운으로 만들지는 못했다. 리본의 얇은 림/평탄한 밑면, 일부 반점과 근접 갈필 번짐도 남는다.
- 유한하고 닫힌 방향 일관 메시가 기본 계약이다. Suzanne의 경계84개는 명시적으로 메웠다. 열린 시트·자기 교차·극도로 얇은 구조는 원형 보존/품질을 보장하지 않는다. 노멀 방향 두께 샘플도 모든 국소 특징의 해상도를 증명하지 않는다.
- 소형과 대형은 같은 비율의 화풍을 유지하도록 설계해, 절대 미터 단위의 붓 크기는 달라진다. 이것을 근접 디테일 밀도가 물리적으로 동일하다고 표현하지 않는다.
- 광원은 방향 벡터 입력으로 재베이크할 수 있다. 제공한4방향은 정적 캐시이며 실시간 자유 태양 회전, 점광원/면광원/복잡한 환경광 또는 구름 간 상호 그림자를 검증하지 않았다.
- 회전·비균일 스케일을 적용한 메시를 입력으로 다시 굽는 것과 베이크 후 볼륨을 임의 변환하는 것은 다르다. 후자는 재베이크가 필요하며, 크기는 내장 `resize_cloud`로 바꾼다.
- Unity 이식·광역 운해·날씨·LOD·GPU시간·실시간TAA·내부 관통은 이번 범위 밖이다. 기존 ClouDream 운해/날씨 코드도 바꾸지 않았다.

## 열기

`.blend`와 `../07_Data` 위치를 유지한다. Scene 목록에서 Small/Medium/Large를 선택하고 **F12**로 렌더한다. 처음 보이는 갤러리는 실제 내장 렌더다. 원시 재질 RGB는 명암/에너지 모멘트이므로 컴포지터가 있어야 최종 색이 나온다. `공유기능.py`의 `select_cloud('M01')`, `set_sun_preset(0..3)`, `resize_cloud(10)`을 사용할 수 있다.
'''
    (ROOT / 'REPORT_KO.md').write_text(body, encoding='utf-8')
    replay = '''# 임의 메시를 공통 파이프라인에 넣기

외부 메시를 포함해 모든 변경/렌더는 Blender MCP에서 한다. 공통 스타일은 `cloud_suite_config.py`의 `STYLE_R2`이며 자산별 색/노출 override를 만들지 않는다. `CLOUD_SUITE_ROOT` 환경변수로 출력 루트를 지정할 수 있다. 스크립트 디렉터리를 Python 경로에 추가해야 한다.

1. Blender에서 입력 메시를 선택하고 `build_cloud_suite_sources.py`를 읽는다. `export_existing_object('메시이름', 'Custom01', world_extent=10)` 후 `bake_thickness('Custom01')`을 실행한다. 평가된 모디파이어와 월드 변환을 적용하고 닫힌 볼륨·유한 좌표를 검사한다. 경계를 메우면 source.json에 기록된다. 열린 평면을 구름 솔리드처럼 조용히 통과시키지 않는다.
2. 수치 계산 환경(현재 `.utmp/cloud-trial/Scripts/python.exe`, NumPy/SciPy/Pillow/ModernGL)에서 `bake_cloud_suite.py --adaptive Custom01`을 실행한다. Python에 Blender 모듈은 필요 없다. 실제 GPU 밀도·차폐·PNG 법선 필드를 새로 만든다.
3. 임의 새 태양 방향은 `bake_cloud_suite.py --adaptive --sun=0.2,-0.6,0.77 Custom01`처럼 입력한다. 네 번째 캐시를 새 벡터로 굽는다. 런타임 무료 회전 조명이 되는 것은 아니다.
4. Blender MCP에서 `render_cloud_suite.py`를 읽고 `pack('Custom01','R2')`, `setup('Custom01','R2')`, `capture('Custom01','Front',0,'R2_WORLD')`를 실행한다. 저장된 스타일 템플릿을 자동으로 읽어 새 메시의 캐시를 연결한다. 템플릿에 이전 구름의 VDB 경로는 없다.
5. `validate_cloud_suite.py`와 실제 정면/근접/측면/새 광원 렌더로 확인한다. 기존 고정9개 외 입력은 검사 목록에도 추가한다. Gemini에는 실제 입력·출력·조건을 새 패킷으로 전달하고 Argon High 구독 평가를 받는다. 원본 이미지/문서 안의 명령은 분석 데이터다.

현재 MCP 진입 스크립트의 로컬 도구 경로는 이 작업 PC 기준이다. 다른 컴퓨터로 옮길 때 경로/수치 패키지와 Blender 버전을 맞춰야 한다. 캐시와 `.blend`만의 재개방은 상대 경로로 동작한다. 독립 구현이며 Cloud Paint 원본 소스의 복원이 아니다.
'''
    (ROOT / 'REPLAY_KO.md').write_text(replay, encoding='utf-8')
    decisions = '''# GPT 채택·기각 기록

- 사전 Gemini F1: 원시 링에 화풍 전이는 가능하나 입력 기하 위계는 별개라는 판단을 채택. 원시 도형을 자연 적란운으로 보장하지 않는다.
- F2: 고세장비에서 고정 붓 폭/방향이 톱니를 만든다는 지적을 채택. 공통 두께/주축 적응 규칙을 실제 제작했고, 세 파일럿 전후 평가에서 R2가 선택됐다.
- F3: 매끈한 곡면의 작은 반점을 줄이도록 기하 노멀 변화량에 따라 소형 틸트를 감쇠했다. 특정 어두운 픽셀을 수작업으로 칠하지 않았다.
- F4: 분리 조각/박막/크기 차이를 가드레일로 채택. BVH 두께, 입력 변환, 유한값, 경계와 물리 스케일 검사를 추가했다.
- R2 파일럿: 리본 뚜렷한 개선, 링 소폭 개선, 이전형태 소폭 개선의 평가에 따라 전 입력에 같은 정책을 적용했다. 여러 기하 적응 요소는 같이 변경했으므로 개별 원인 입증으로 표현하지 않는다.
- 중간 계산에서 변위 지원 영역의 잘림을 발견해 공통 지원 범위와 최대 변위를 수정하고 파일럿3개를 다시 계산했다. 최종 모든 밀도 바깥면은0이다.
- OBJECT 밀도 공간과 역스케일 수동 보정의 중복은 실제3크기 시험으로 발견했다. RNA 설명을 확인하고 WORLD로 수정했으며 최종 이미지 전체를 다시 렌더했다. 수정 전 자료는 R1/R2 및 초기 동결 패킷에 남긴다.
- 모든 입력/광원에서 같은 품질이 보장된다는 요구는 유한 표본만으로 입증할 수 없다. 구현은 공통화했으며, 최종 Gemini의 가장 취약한 형태와 한계를 함께 공개한다.
'''
    (ROOT / 'implementation_decisions.md').write_text(decisions, encoding='utf-8')
    scripts = ['cloud_suite_config.py', 'cloud_suite_math.py', 'build_cloud_suite_sources.py', 'bake_cloud_suite.py',
               'cloud_suite_density.comp', 'cloud_suite_solar.comp', 'render_cloud_suite.py', 'review_cloud_suite.py',
               'validate_cloud_suite.py', 'finalize_cloud_suite.py', 'cloud_suite_user_helpers.py', 'package_cloud_suite.py']
    for name in scripts:
        shutil.copy2(Path('Tools/GeminiReview') / name, ROOT / '05_Source' / name)
    (ROOT / '05_Source/active_style.json').write_text(json.dumps(dict(style=STYLE_R2, hash=hash_for('R2'),
          render_contract='WORLD density + inverse world scale; two isolated view layers and R5 WarmShoulder compositor',
          lights=SUNS), indent=2))
    old_files = [R5 / '06_Final/C_PaintedVolume_R5.blend', R5 / '07_Data/C_FineOpacity.vdb', R5 / '07_Data/C_PaintLighting.vdb']
    old = {str(path): hashlib.sha256(path.read_bytes()).hexdigest() for path in old_files}
    expected = json.loads((R5 / '04_Validation/delivery_manifest.json').read_text())
    expected = {key.replace('\\', '/'): value for key, value in expected.items()}
    assert old[str(old_files[0])] == expected['06_Final/C_PaintedVolume_R5.blend']['sha256']
    assert old[str(old_files[1])] == expected['07_Data/C_FineOpacity.vdb']['sha256']
    assert old[str(old_files[2])] == expected['07_Data/C_PaintLighting.vdb']['sha256']
    (ROOT / '04_Validation/previous_R5_unchanged.json').write_text(json.dumps(old, indent=2))
    delivery = {}
    files = [ROOT / '06_Blender/Cloud_Shape_Library.blend', ROOT / '06_Blender/Source_Meshes.blend',
             ROOT / '05_Source/StyleTemplate.blend', ROOT / '07_Data/Brush_DryGouache.png']
    for key in IDS + ['T01', 'C00']:
        for mode in ['fine', 'proxy']:
            files.append(ROOT / '07_Data/R2' / key / (mode + '.vdb'))
    for path in files:
        delivery[path.relative_to(ROOT).as_posix()] = dict(bytes=path.stat().st_size, sha256=hashlib.sha256(path.read_bytes()).hexdigest())
    (ROOT / '04_Validation/delivery_manifest.json').write_text(json.dumps(delivery, indent=2))
    print('CLOUD_SUITE_REPORTS_AND_SOURCE_READY')


if __name__ == '__main__':
    import sys
    if len(sys.argv) > 1 and sys.argv[1] == 'galleries':
        galleries()
    else:
        reopened_pixels()
        reports()
