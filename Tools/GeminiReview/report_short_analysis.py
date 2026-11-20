"""Publish an evidence-based video technique report without changing the existing cloud asset."""

import csv
import hashlib
import json
import shutil
from pathlib import Path
from PIL import Image, ImageDraw, ImageOps

ROOT = Path('D:/AI/Codex/CloudVideo_76auVTgiiaw_2026-11-05')
WORKSPACE = Path('D:/Dev/ClouDream')
P10 = Path('D:/AI/Codex/CloudCottonBoundary_2026-11-05')
SYNTHESIS = ROOT / '04_Evaluation/runs/20261105-153239-608202-visual-review'


def digest(path):
    """Hash exact source/evidence bytes in bounded memory."""
    with path.open('rb') as stream:
        return hashlib.file_digest(stream, 'sha256').hexdigest()


def write_json(relative, value):
    """Write readable provenance and quantitative coverage."""
    path = ROOT / relative
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(json.dumps(value, ensure_ascii=False, indent=2), encoding='utf-8')


def panel(entries, filename, columns=2, width=608, height=500):
    """Place original/cropped source pixels with labels outside content; add no invented detail."""
    rows = (len(entries) + columns - 1) // columns
    output = Image.new('RGB', (columns * width, rows * (height + 40)), '#172031')
    draw = ImageDraw.Draw(output)
    for index, (label, path, rectangle) in enumerate(entries):
        with Image.open(path) as image:
            image = image.convert('RGB')
            if rectangle:
                image = image.crop(rectangle)
            image = ImageOps.contain(image, (width, height))
            x = index % columns * width
            y = index // columns * (height + 40)
            output.paste(image, (x + (width - image.width) // 2, y + 40 + (height - image.height) // 2))
        draw.text((x + 12, y + 13), label, fill='white')
    path = ROOT / '05_ReportImages' / filename
    path.parent.mkdir(exist_ok=True)
    output.save(path)


def asset_preservation():
    """Prove the analysis did not alter the current Blender file or VDB cache."""
    manifest = json.loads((P10 / 'manifest_sha256.json').read_text(encoding='utf-8'))
    records = []
    for relative in ['01_Blender/CottonCloud_Final.blend', '07_Volume/Cotton_P10.vdb']:
        old = next(item for item in manifest['files'] if item['path'] == relative)
        actual = digest(P10 / relative)
        assert actual == old['sha256']
        records.append({'path': str(P10 / relative), 'sha256': actual, 'matches_previous_manifest': True})
    return records


def publish():
    """Verify all-frame coverage, retain corrected Gemini analyses, and deliver the practical comparison."""
    index = json.loads((ROOT / '02_AllFrames/index.json').read_text(encoding='utf-8'))
    boards = json.loads((ROOT / '03_Boards/all/index.json').read_text(encoding='utf-8'))['boards']
    sections = json.loads((ROOT / '04_Evaluation/section_analyses.json').read_text(encoding='utf-8'))
    plan = json.loads((ROOT / '04_Evaluation/analysis_plan.json').read_text(encoding='utf-8'))
    final = json.loads((SYNTHESIS / 'review.accepted.json').read_text(encoding='utf-8'))
    runs = [Path(section['run']) for section in sections] + [SYNTHESIS]
    runtime_records = []
    seen_board_ids = set()
    for run in runs:
        data = json.loads((run / 'review.accepted.json').read_text(encoding='utf-8'))
        audit = json.loads((run / 'event_audit.json').read_text(encoding='utf-8'))
        assert audit['runtime_model'] == 'gemini-4-argon-high'
        assert audit['all_selected_images_read'] and audit['only_read_or_completion_tools_observed']
        assert not data['missing_image_ids']
        ids = {item['image_id'] for item in data['seen_images']}
        seen_board_ids.update(item for item in ids if item.startswith('allframes-'))
        runtime_records.append({'run': run.name, 'runtime_model': audit['runtime_model'], 'seen_images': len(ids),
                                'all_selected_images_read': True, 'verdict_is_analysis_only': data['verdict']})
    assert seen_board_ids == {f'allframes-{number:03d}' for number in range(len(boards))}
    represented = [number for board in boards for number in board['frame_numbers']]
    assert represented == list(range(1, index['frame_count'] + 1))
    detailed = {item['frame'] for part in plan for item in part['node_crops']}
    followup = json.loads((ROOT / '04_Evaluation/followup_frame_index.json').read_text(encoding='utf-8'))
    detailed.update(item['frame'] for item in followup)
    preserved = asset_preservation()
    coverage = {'decoded_native_frames': index['frame_count'], 'native_fps': index['native_fps_metadata'],
                'first_PTS': index['first_pts'], 'last_PTS': index['last_pts'],
                'complete_native_frame_board_coverage': True, 'all_frame_boards': len(boards),
                'all_frame_boards_read_by_Argon': len(seen_board_ids),
                'native_pixel_node_detail_frames': sorted(detailed), 'detail_frame_count': len(detailed),
                'viewing_limit': 'Every native frame represented at thumbnail scale; 36 distinct critical frames received native-pixel node crops. Not every original frame was read individually at maximum resolution.',
                'runtime_reviews': runtime_records, 'original_asset_files_preserved': preserved,
                'assets_modified': False, 'audio_analyzed': False, 'project_source_available': False}
    write_json('06_Validation/coverage_and_preservation.json', coverage)
    raw = ROOT / '02_AllFrames'
    panel([('Before / F936 / 31.1667s', raw / 'frame_000936.png', (0, 0, 608, 500)),
           ('After / F937 / 31.2000s', raw / 'frame_000937.png', (0, 0, 608, 500))], 'Normals_Transition.png')
    panel([('15.400s / base normal displacement', raw / 'frame_000463.png', (0, 0, 608, 500)),
           ('21.500s / sphere instances', raw / 'frame_000646.png', (0, 0, 608, 500)),
           ('28.800s / crescent details', raw / 'frame_000865.png', (0, 0, 608, 500)),
           ('31.200s / aligned custom normals', raw / 'frame_000937.png', (0, 0, 608, 500))],
          'Geometry_Stages.png')
    detail = ROOT / '03_Boards/detail_followup'
    panel([('33.400s / sun vector attribute', detail / 'node_F1003.png', None),
           ('34.600s / Normal dot sun vector', detail / 'node_F1039.png', None),
           ('35.500s / Is Shadow Ray switch', detail / 'node_F1066.png', None),
           ('45.500s / Linear multi-stop palette', detail / 'node_F1366.png', None)],
          'Lighting_Nodes.png', width=608, height=580)
    panel([('Video look / 45.500s / different camera', raw / 'frame_001366.png', (0, 0, 608, 500)),
           ('Current P10 / baked optical volume', P10 / '02_Renders/Final_Cotton_Front.png', None)],
          'Video_P10_Comparison.png')
    analyses = ['# Gemini 영상 분석 기록', '',
        '구독 Argon High로4개 전 프레임 구간을 검토한 뒤 중요 노드 확대를 종합 재검증했다. 아래에서는 최종 종합을 우선한다.',
        '**초기 구간 분석의 법선 블러·두 Attribute·Is Camera Ray·P10 미세 법선 원인 가설은 최종 원본 확대 및 코드 확인에서 정정되었다.**', '',
        '## 최종 종합', '', final['summary'], '', '### 최종 근거', '']
    for item in final['findings']:
        analyses += [f"- **{item['id']}** / {item['image_id']} / {item['region_xywh']}",
                     '  - 관측: ' + item['observation'], '  - 해석/가설: ' + item['hypothesis'],
                     '  - 제안: ' + item['suggestion'], '']
    for section in sections:
        analyses += [f"## 초기 구간 {section['part']} — 이후 정정사항에 유의", '', section['summary'], '']
        for finding in section['findings']:
            analyses += [f"- {finding['id']}: {finding['observation']}", '  - 초기 가설: ' + finding['hypothesis'], '']
    (ROOT / 'Gemini_Analysis_KO.md').write_text('\n'.join(analyses), encoding='utf-8')
    write_json('04_Evaluation/final_analysis.json', final)
    with (ROOT / 'timeline.csv').open('w', encoding='utf-8-sig', newline='') as stream:
        writer = csv.writer(stream)
        writer.writerow(['analysis', 'start_seconds', 'end_seconds', 'evidence_image', 'visible_action', 'observed_change', 'hypothesis', 'confidence', 'unreadable_or_needed_detail'])
        for label, segments in [(f"part{section['part']}", section['segments']) for section in sections] + [('synthesis', final.get('temporal_segments', []))]:
            for segment in segments:
                writer.writerow([label, segment['start_seconds'], segment['end_seconds'], segment['evidence_image_id'],
                                 segment['visible_action'], segment['observed_change'], segment['mechanism_hypothesis'],
                                 segment['confidence'], segment['needed_detail']])
    report = f'''# Canem 구름 제작 영상 — 전 프레임 분석과 P10 비교

분석일 2026-11-05. 대상: Canem, **Anime/Stylized Clouds with Geometry Nodes in Blender**, [원본 영상](https://www.youtube.com/watch?v=76auVTgiiaw). 영상 메타데이터 업로드일2025-08-15, 설명/자막 없음. 이 제작자를 기존 Cloud Paint/RealCloud와 동일시하지 않는다.

## 핵심 결론

영상의 핵심은 **메시 형상과 음영 법선을 별도로 다루는 절차적 메시 + N·L 아트 라이팅**이다. 작은 구체와 초승달/갈고리형 곡면 요소를 표면에 배치하되, 조각 자체의 법선 대신 부모 표면과 일치하도록 커스텀 법선을 정렬해 한 덩어리로 읽히게 만든다. 이어 `sun` 오브젝트 회전에서 얻은 방향과 `Geometry.Normal`의 내적을 Map Range 및 좁은3~4스톱 Linear Color Ramp로 매핑한다.

우리 P10은 **실제 밀도와 RGB 색을 구운 단일 OpenVDB**다. 외곽에는 실제 광학 감쇠가 있지만, 조명 분포는 고정 색 그리드에 베이크돼 있다. 둘 다 아트 라이팅을 쓰므로 '영상은 물리 조명, 우리는 발광'이라는 이분법은 부정확하다.

## 검토 범위

- 원본608×1080, 명목30fps, **{index['frame_count']:,}프레임**, PTS0.000~49.100초(마지막 프레임 길이 포함 약49.13초)를 모두 추출했다.
- 프레임을 건너뛰지 않은 보드 **62장**을4구간으로 나눠 Gemini가 모두 읽었다. 중요 **{len(detailed)}개 프레임**의 노드 영역을 원본 픽셀로 추가 확인했다. 확대는 최근접2배이며 새 정보를 생성하지 않는다.
- 따라서 '전 프레임의 시간적 변화는 검토했다'는 뜻이며, **1474개 원본 전부를 개별 최대 해상도로 정독했다는 뜻은 아니다**. 전체 PNG/시간/해시/보드 대응은 `02_AllFrames/index.json`, `06_Validation/coverage_and_preservation.json`에 있다.
- Argon High 구독 계정으로4회 구간 분석+1회 종합 확인을 수행했다. 모든 선택 이미지의 완료된 읽기와 실제 런타임 모델을 감사했다. 영상 오디오와 원본 .blend는 제공되지 않았다.

## 시간별 제작 순서

| 시간 / 대표 프레임 | 화면에서 확인한 작업 | 해석과 확정 범위 |
|---|---|---|
| 0.00–8.53초 / F1–256 | 낮·밤·석양 결과와 카메라 워크 | 시간대 전환은 컷이다. 연속적인 광원 회전 데모로 보지 않는다. |
| 8.53–15.93초 / F463 | Cube 입력, Smooth 표시, Float Curve/Map Range/Multiply 및 Normal×Scale→Set Position.Offset | 둥글게 세분화된 입력을 법선 방향 필드 변위로 울퉁불퉁하게 만든다. Shade Smooth 자체가 정점을 둥글게 만든다는 뜻은 아니며, 정확한 세분화 앞단/레벨은 미확정이다. |
| 15.97–20.77초 / F480–623 | Edit Mode에서 케이지 루프컷·상단 축소·높이/비례 조절, 변위 가중치 조절 | 본체 비례와 하단 평탄화/상단 부풀음을 입력 가이드로 제어한다. 상류 필드 일부는 화면 밖이다. |
| 20.77–25.60초 / F646·751 | Distribute Points on Faces→Ico Sphere→Instance on Points, Random Value 크기, Join Geometry, 표면 법선 샘플/정렬 | 큰 본체에 중·소형 구를 배치한다. Join Geometry는 연결된 수밀 합집합이나 boolean/voxel union의 증거가 아니다. |
| 25.60–28.93초 / F814·865 | Curve/Repeat Zone 계열로 만든 초승달 요소, Split to Instances, 표면 배치 | 단순 사각 카드가 아닌 곡면/입체 돌출 요소가 보인다. 열린 패치인지 닫힌 솔리드인지는 원본 토폴로지 없이는 미확정이다. |
| **28.93–32.17초 / F936→937** | Set Mesh Normal로 로컬 법선+Z 통일 후 본체 샘플 법선의 Align Rotation to Vector를 Instance.Rotation에 연결 | **31.1667→31.2000초**에 기하 돌출은 유지되고 따로 놀던 조각 음영이 통합된다. 법선 블러가 아니라 **법선 방향과 인스턴스 회전 정렬**이 결정적이다. |
| 32.17–35.97초 / F1003·1039·1066 | `sun` 회전→Rotate Vector(0,0,-1)→`sun vector` 속성, Geometry.Normal·속성 벡터→Dot Product→Map Range, Is Shadow Ray/Mix/Transparent | 기본 BSDF 확산광 대신 사용자 정의 명암 값을 만든다. 그림자 광선 분기는 카메라 외곽을 반투명하게 만드는 기능이 아니다. |
| 36.00–49.10초 / F1111·1297·1366 | Color Ramp 암부 색과 위치,2→3→4스톱, World 배경색, 최종 구도/페이드 | **RGB/Linear** 보간을 유지하며 스톱 간격을 좁혀 면적인 톤 단차를 만든다. Constant 보간으로 잘라낸 것이 아니다. World 배경 변경이 보이지만 구름 색이 물리 환경광에 그대로 연동된다는 증거로 삼지 않는다. |

세부 전환별 모든 관측·가설·판독 불가 항목은 `timeline.csv`와 `Gemini_Analysis_KO.md`에 있다.

## 가장 중요한 프레임:31.1667초 →31.2000초

![법선 정렬 전후](05_ReportImages/Normals_Transition.png)

`Set Mesh Normal(Free, Point)`에 로컬 `(0,0,1)`을 준 조각은 모양이 초승달이어도 그 음영 법선은 위쪽 하나로 통일된다. 이를 본체의 최근접 표면 법선에 맞춰 회전시키면 각 조각이 부모 구름의 조명 방향을 공유한다. 이후 로컬 축 회전으로 모양의 방향성은 다양하게 하면서 음영 축을 유지한다. **기하가 뾰족한 붓끝을 만들고, 음영은 넓은 부모 표면처럼 읽히게 분리한 것**이 핵심이다.

초기 구간 분석에 있었던 `Join/Realize 이후 Blur Attribute로 법선을 섞는다`는 가설은 추가 원본 확대에서 기각했다. 같은 구간에서 Blur Attribute/Mix 체인은 확인되지 않았다. 법선 편집이 음영을 제어하는 일반 기능은 [Blender Set Mesh Normal 문서](https://docs.blender.org/manual/en/4.5/modeling/geometry_nodes/mesh/write/set_mesh_normal.html)를 참고할 수 있으며, 영상에서 사용 여부는 위 프레임과 연결을 근거로 한다.

## 조명 그래프와 그림자 처리

확인한 주요 흐름은 다음과 같다. 이는 화면에서 읽은 연결을 요약한 도식이며 원본 노드 파일을 복원한 것이 아니다.

```mermaid
flowchart LR
  A[가공된 메시 커스텀 법선] --> D[Dot Product]
  B[sun 오브젝트 Rotation] --> C[Rotate Vector 0,0,-1]
  C --> S[Named Attribute: sun vector]
  S --> D
  D --> M[Map Range]
  M --> R[3~4스톱 Linear Color Ramp]
  R --> X[Mix Shader의 색 셰이더 쪽]
  T[Transparent BSDF] --> X
  L[Light Path: Is Shadow Ray] --> X
```

`Is Shadow Ray`는 Mix의 Fac, 색상 쪽은 첫 Shader, Transparent는 두 번째 Shader다. 그림자 광선에는 투명 쪽을, 카메라 광선에는 톤 셰이딩 쪽을 쓰는 구조다. 이것은 셀/곡면 조각들의 거친 폴리곤 그림자를 피하려는 NPR 제어이며, 카메라에서 알파 카드/볼륨 솜털이 된다는 뜻이 아니다. [Light Path 공식 설명](https://docs.blender.org/manual/en/5.1/render/shader_nodes/input/light_path.html)은 이 노드가 광선 종류를 구분한다고 설명한다. RGB/float가 Shader 소켓으로 들어갈 때 Emission처럼 변환될 수 있는 점은 [Blender 노드 소켓 변환 설명](https://docs.blender.org/manual/en/2.93/interface/controls/nodes/parts.html)과도 일치한다. 다만 Mix 우측의 최종 출력 노드 일부는 영상 화면 밖이다.

`sun`의 회전을 벡터 입력으로 읽는 구조는 보이지만, 태양의 에너지·색·다중 산란을 물리 계산한다는 뜻은 아니다. 소개의 낮/밤 컷과도 구분해야 한다. 정확한 엔진/엔진별 광선 노드 지원 및 전체 shadow 설정은 프로젝트 없이 확정하지 않는다.

## 현재 P10과의 차이

| 항목 | 영상 | 현재 P10 |
|---|---|---|
| 가시 형상 | 변위 본체+구/초승달 곡면 메시 인스턴스 | 하나의 실제 OpenVDB 밀도장. 가시 메시·카드·헤어 없음 |
| 작은 디테일의 음영 | 조각의 로컬 법선을+Z로 맞추고 부모 표면 법선에 회전 정렬 | **미세 군집 변위 전 가이드 SDF**의 필터링 법선 .60+거시 법선 .40 |
| 명암 계산 | Geometry.Normal·sun vector를 셰이더에서 Map Range/Color Ramp로 매핑 | 고정 LIGHT 벡터로 Half-Lambert+Sky Wrap+캐비티를 계산해 RGB 그리드로 베이크 |
| 색면/전환 | 좁게 모은3~4스톱 **Linear** 램프. 넓은 색면과 급한 전이 | 이미3스톱(.08/.54/.89) **smoothstep** 팔레트가 있으나 전환이 넓고, 광학 적분도 섞임 |
| 점묘/붓터치 | 방향성 곡면 돌출과 큰 부모 음영의 조합 | 균일한 방사형 군집 밀도와 `clusters*.09*terminator_mask` 색 강조로 작은 구슬 점묘가 남음 |
| 그림자/외곽 | Shadow Ray 투명 분기. 카메라의 외곽은 메시 형상으로 맺힘 | 실제 밀도 소멸+색상 발광 적분으로 배경에 광학적으로 풀리는 경계 |
| 조정 방식 | 가이드·밀도/크기·회전·램프 변경이 뷰포트에서 갱신됨 | 프레임1 정적 캐시. 형태/조명 분포 변경은 재베이크 필요 |

**둘 다 N·L 기반의 아트 라이팅**이다. 차이를 '영상은 물리 조명이고 우리는 발광이라서 다르다' 또는 '영상에만 컬러 램프가 있다'로 설명하면 잘못이다. P10의 `linear RGB`는 저장 색공간을 뜻하며 팔레트 보간이 단순 선형이라는 뜻도 아니다.

P10 실제 식의 핵심은 `L=(.72*HalfLambert+.28*UpWrap)*(.82*Cavity+.18)+.09*Cluster*Transition+BroadPaint`이며, 이를3스톱 smoothstep 팔레트로 바꾼 RGB를 VDB에 저장한다. 렌더 때는 `Density`와 `Emission=.98*Density*RGB`를 사용하고 물리 산란 색은 검정이다. 따라서 씬 Sun을 회전시켜도 구름의 하이라이트 위치가 새 방향으로 재계산되지 않는다.

또한 P10의 법선은 이미 미세 커널을 넣기 전의 가이드에서 계산한다. 개별 솜뭉치 기하 법선이 거칠어서 구슬이 된다는 초기 Gemini 가설은 코드 사실과 맞지 않아 기각했다. 색상에 직접 찍는 군집 항과 실제 밀도 형상/광학 합성이 더 직접적인 원인 후보이며, 기여도는 대조 실험으로 분리해야 한다.

## 이전 플레인 방식과의 관계

영상 역시 작은 요소를 표면에 배치한다는 큰 원리는 공유한다. 다만 화면에서 확인되는 요소는 단순 사각 알파 플레인과 다르고, 자체 조각 법선으로 각자 빛나게 하지 않는다. 그래서 **'붙였기 때문에 모두 수풀이 된다'가 아니라 형상·정렬·법선·그림자 분기를 함께 봐야 한다.** 반대로 법선만 바꾼다고 과거 평면 카드의 실제 교차선과 면 노출이 없어지는 것도 아니다. 이 영상을 근거로 P10을 플레인 코팅으로 되돌리지는 않았다.

## 가져올 원리의 우선순위 — 제안일 뿐 이번에는 미구현

1. **밀도를 고정한 색상 대조**: P10의 `clusters*.09*terminator_mask` 색 강조를 줄인 버전과 현행을 비교한다. 가이드 법선을 무조건 더 블러하기 전에, 원형 점묘를 직접 찍는 항의 영향을 먼저 분리한다.
2. **톤 전이 제어와 런타임 입력 분리**: 현재3스톱을 유지/압축/4스톱화한 색면 비교를 한다. 조명을 동적으로 바꾸려면 베이크 RGB만 저장하는 대신 법선·조명 스칼라·캐비티 등의 입력을 별도로 저장해 런타임 N·L과 램프를 계산할 수 있는지 검증해야 한다.
3. **방향성·중간 위계만 차용**: VDB 광학 경계는 유지하면서, 구형 군집 사이에 중간 크기/접선 방향으로 휘어진 밀도 프로파일을 넣는 비교를 한다. 영상의 초승달 메시를 그대로 복사해 붙이는 구현을 제안한 것이 아니다.

## 한계와 정정

- 원본은608×1080으로 노드 일부가 좌우 밖에 잘려 있다. Repeat Zone의 정확한 내부 구조/수치와 Mix 이후 최종 출력 전체는 미확정이다. 초승달이 열린 패치인지 닫힌 솔리드인지도 모른다.
- `Join Geometry`를 boolean 합집합으로, `Align Rotation to Vector`를 법선 블러로, `Is Shadow Ray`를 `Is Camera Ray`로 설명하지 않는다. 초기 구간별 모델 가설은 원문 보존하되 종합 정정이 우선이다.
- Color Ramp는 **Linear**, 최종3~4스톱이다. 중간36~37초의2스톱 수치와 후반 최종 수치를 혼용하지 않는다.
- 원본의 절대 크기·GPU 성능·실제 렌더 FPS·저작자 전체 프로젝트·영상 오디오는 검증하지 않았다. 서로 다른 카메라/배경/노출 이미지라 색상 수치나 우열 점수를 직접 비교하지 않는다.
- **이번 작업은 분석만 수행했다. P10 .blend/VDB와 Unity 파일은 변경하지 않았고 기존 전달 manifest 해시와도 일치한다.**

자료 위치: `02_AllFrames` 전 프레임/시간/픽셀 해시, `03_Boards` 전체 보드 및 노드 확대, `04_Evaluation`5회 모델 입력/응답/모델·구독·읽기 감사, `05_ReportImages` 요약 그림, `06_Validation` 완전성·보존 검증, `07_Source` 재현 스크립트/공통 계약.
'''
    (ROOT / 'REPORT_KO.md').write_text(report, encoding='utf-8')
    context = ROOT / '07_Source'
    context.mkdir(exist_ok=True)
    for name in ['inspect_cloud_short.py', 'prepare_short_analysis.py', 'prepare_short_synthesis.py',
                 'report_short_analysis.py', 'review.py', 'review.schema.json', 'cli-lock.json', 'requirements.txt']:
        shutil.copy2(WORKSPACE / 'Tools/GeminiReview' / name, context / name)
    for name in ['SHARED_GOALS_KO.md', 'REVIEW_PROTOCOL_KO.md', 'README.md']:
        shutil.copy2(WORKSPACE / 'Docs/GeminiVisualReview' / name, context / name)
    for name in ['bake_micro_cotton.py', 'bake_cotton_volume.py']:
        shutil.copy2(P10 / '05_Source' / name, context / ('P10_actual_' + name))
    (context / 'REPLAY_KO.md').write_text('''# 분석 재현

공개 영상은 yt_dlp, 실제 모든 프레임과 PTS는 ffmpeg(showinfo, fps_mode passthrough)로 추출했다. 라이브러리는 기존 .utmp/cloud-media를 이용했다.
inspect_cloud_short.py fetch → decode → boards --stride1 --label all 순서로 새 ROOT에서만 실행한다. 기존 프레임을 덮어쓰지 않는다.
prepare_short_analysis.py는62보드를4개 구간으로 나누고 native node crops/P10 사실을 포함한4패킷을 만든다. 기존 공통 review.py의 prepare/review 및 Argon High 구독 검사를 사용한다.
prepare_short_synthesis.py는 구간별 관측의 모호한 점과 P10 코드 사실을 대조할 원본 전환 프레임을 추가한다. report_short_analysis.py가 모든 이미지 읽기와 전 프레임 대응을 검증하고 보고서를 만든다.
원본 .blend 복원 스크립트가 아니며 실제 에셋을 수정하는 코드는 포함하지 않는다. P10_actual_*는 비교 사실을 확인하기 위한 이전 전달 소스의 스냅샷이다.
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
    print(json.dumps({'frames': index['frame_count'], 'all_frame_boards_audited': len(seen_board_ids),
                      'detail_frames': len(detailed), 'gemini_runs': len(runs),
                      'asset_preserved': True, 'files': len(files), 'mismatches': mismatches}, ensure_ascii=False))


if __name__ == '__main__':
    publish()
