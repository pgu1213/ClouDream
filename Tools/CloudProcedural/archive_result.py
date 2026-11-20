"""Create review boards and a source-traceable Korean handoff without modifying captured pixels."""

from pathlib import Path
from collections import Counter
import hashlib
import json
import shutil
import tarfile
from PIL import Image, ImageDraw, ImageFont

ROOT = Path('D:/AI/Codex/CloudProceduralWorld_2026-11-11')
WORK = Path('D:/Dev/ClouDream')
UNITY = Path('D:/Dev/testCloud')


def read(path):
    """Read a UTF-8 audit record."""
    return json.loads(Path(path).read_text(encoding='utf-8-sig'))


def board():
    """Lay out unretouched captures; resizing here is for contact-sheet presentation only."""
    captures = ROOT / '01_Captures'
    font = ImageFont.truetype('C:/Windows/Fonts/segoeui.ttf', 22)
    small = ImageFont.truetype('C:/Windows/Fonts/segoeui.ttf', 17)
    pairs = [
        [('Previous 60 / different field and camera', Path('D:/AI/Codex/CloudSceneResearch_2026-11-11/01_References/CurrentField/Overview_Final.png')),
         ('Procedural / seed1184 / 188 contributors', captures / 'Final_Seed1184_Overview.png')],
        [('Same count + centers / size 0.45x', captures / 'Control_Size045.png'),
         ('Same count + centers / size 1.00x', captures / 'Final_Seed1184_Overview.png')],
        [('Same home camera / seed1185', captures / 'Final_Seed1185_Overview.png'),
         ('Same home camera / seed1186', captures / 'Final_Seed1186_Overview.png')],
        [('Generated side / seams remain visible', captures / 'Final_Seed1184_Side.png'),
         ('Generated close view / style limits remain', captures / 'Final_Near.png')],
    ]
    width, height = 720, 462
    row_height = height + 49
    canvas = Image.new('RGB', (width * 2 + 54, row_height * len(pairs) + 65), '#102033')
    draw = ImageDraw.Draw(canvas)
    draw.text((18, 12), 'PROCEDURAL CLOUD DISTRIBUTION / ACTUAL UNITY PLAY', font=font, fill='white')
    draw.text((18, 40), 'No retouch. Original full-resolution PNGs and frame evidence are in 01_Captures.', font=small, fill='#b9cce0')
    for row, pair in enumerate(pairs):
        for col, (label, path) in enumerate(pair):
            x, y = 18 + col * (width + 18), 70 + row * row_height
            draw.text((x, y), label, font=small, fill='white')
            image = Image.open(path).convert('RGB')
            image.thumbnail((width, height), Image.Resampling.LANCZOS)
            canvas.paste(image, (x, y + 29))
    (ROOT / '00_Boards').mkdir(exist_ok=True)
    canvas.save(ROOT / '00_Boards/Comparison.jpg', quality=94)


def package_audit():
    """Verify the completed Unity package archive rather than trusting a timed-out editor tool response."""
    path = ROOT / 'CloudProceduralWorld.unitypackage'
    if not path.exists():
        return None
    paths = []
    with tarfile.open(path, 'r:gz') as archive:
        for item in archive:
            if item.name.endswith('/pathname'):
                paths.append(archive.extractfile(item).read().decode('utf-8'))
    required = ['Assets/CloudProceduralWorld/Scenes/CloudDistributionExplore.unity',
                'Assets/CloudVolumeField/CloudViewRenderer.cs',
                'Assets/CloudVolumeField/CloudFieldFlightCamera.cs',
                'Assets/CloudVolumeTransfer/Data/M01/Cloud.asset']
    if not all(item in paths for item in required):
        raise ValueError('Missing required package entries')
    result = dict(path=str(path), bytes=path.stat().st_size, sha256=hashlib.file_digest(path.open('rb'), 'sha256').hexdigest(),
                  asset_count=len(paths), required_paths_present=True, paths=paths)
    (ROOT / '02_Validation/package_audit.json').write_text(json.dumps(result, ensure_ascii=False, indent=2), encoding='utf-8')
    return result


def archive():
    """Preserve final sources, actual profiles and evidence-based implementation decisions."""
    source = ROOT / '04_Source'
    source.mkdir(exist_ok=True)
    shutil.copytree(WORK / 'Tools/CloudProcedural', source / 'CloudProcedural', dirs_exist_ok=True,
                    ignore=shutil.ignore_patterns('__pycache__'))
    shutil.copytree(WORK / 'Tools/CloudField/Unity', source / 'SharedField', dirs_exist_ok=True)
    shutil.copytree(UNITY / 'Assets/CloudProceduralWorld/Profiles', source / 'Profiles', dirs_exist_ok=True)
    shutil.copy2(UNITY / 'Assets/CloudProceduralWorld/Scenes/CloudDistributionExplore.unity', source)
    cases = []
    for name in ['Final_Seed1184_Overview', 'Final_Seed1185_Overview', 'Final_Seed1186_Overview', 'Control_Size045', 'Empty_Distribution', 'Inside_Volume']:
        cases.append(read(ROOT / '02_Validation' / (name + '.json')))
    default, seed2, seed3, small, empty, inside = cases
    checks = read(ROOT / '02_Validation/generation_checks.json')
    movement = read(ROOT / '02_Validation/input_probe.json')
    scene = read(ROOT / '02_Validation/final_scene.json')
    assert checks['sameSeedByteIdentical'] and checks['sameMapByteIdentical'] and checks['sizeOnlyPreservesCentersKindsCount']
    assert movement['Complete'] and movement['InputSettingsRestored'] and movement['ReleasedThroughGameFrames']
    assert all(not case['GPUError'] and case['NonFinite'] == 0 for case in cases)
    assert empty['Count'] == 0 and empty['OpacityCoverage005'] == 0
    assert scene['missingComponents'] == 0 and scene['computeMessages'] == 0 and scene['displayMessages'] == 0
    assert not scene['temporaryDepthObjectRemains']
    nodes = read(ROOT / '02_Validation/Final_Seed1184_Overview_nodes.json')['Nodes']
    counts = Counter((int(node['KindSeedDensityLayer']['x']), int(node['KindSeedDensityLayer']['w'])) for node in nodes)
    (ROOT / '02_Validation/summary.json').write_text(json.dumps(dict(cases=cases, generation=checks, scene=scene,
        counts={str(key): value for key, value in counts.items()}, input=movement), ensure_ascii=False, indent=2), encoding='utf-8')
    green = {}
    for name in ['Depth_Foreground_Settled', 'Depth_Background_Settled', 'Depth_Restored']:
        image = Image.open(ROOT / '01_Captures' / (name + '.png')).convert('RGB')
        green[name] = sum(1 for r, g, b in image.get_flattened_data() if g > r * 1.8 and g > b * 1.8 and g > 80)
    assert green['Depth_Foreground_Settled'] > 20000 and green['Depth_Background_Settled'] == 0 and green['Depth_Restored'] == 0
    (ROOT / '02_Validation/opaque_depth_checks.json').write_text(json.dumps(dict(green_pixels=green,
        method='Fixed cloud camera. Move the same temporary opaque cube from40m to1600m at the same angular size, then remove it. Actual settled Play screenshots; no manual Camera.Render.',
        note='First-frame Depth_Foreground.png predates renderer registration and is not the settled result. Use *_Settled captures.'), indent=2), encoding='utf-8')
    reviews = {}
    for label in ['Initial', 'Final']:
        run = next((ROOT / '03_Gemini' / label / 'runs').glob('*/review.accepted.json')).parent
        accepted = read(run / 'review.accepted.json')
        preflight = read(run / 'preflight.json')
        assert preflight['model']['id'] == 'gemini-4-argon-high' and preflight['subscription_argon_quota_confirmed']
        reviews[label] = dict(run=run.name, verdict=accepted['verdict'])
    (ROOT / '02_Validation/review_runs.json').write_text(json.dumps(reviews, indent=2), encoding='utf-8')
    board()
    package = package_audit()
    report = f'''# 절차적 대형 구름 필드 — 2026-11-11

**testCloud에 별도 탐색 씬으로 구현했다.** 분포도와 시드가 위치·발달·크기를 결정하며 수동으로 구름 좌표를 지정하지 않는다. 기존 60개 씬과 ClouDream의 운해·날씨는 보존했다. 이번 결과는 배경 공간 생성 시제품이며 최종 화풍/상용 성능 완성 판정은 아니다.

- 프로젝트: `D:/Dev/testCloud`
- 씬: `Assets/CloudProceduralWorld/Scenes/CloudDistributionExplore.unity`
- 프로필: `Assets/CloudProceduralWorld/Profiles/Distribution.asset`
- [실제 Play 비교 보드](00_Boards/Comparison.jpg)
- [기본 전경](01_Captures/Final_Seed1184_Overview.png) / [측면](01_Captures/Final_Seed1184_Side.png) / [상단](01_Captures/Final_Seed1184_Top.png) / [근접](01_Captures/Final_Near.png)

## 절차 생성 규칙

256² 선형 RGB 분포도에서 R은 지역 피복, G는 상층 발달, B는 국소 크기다. 기본은 시드 기반 다중 주파수 연속 노이즈로 만들며 `UseExternalDistribution`을 켜면 읽기 가능한 선형 텍스처를 입력할 수 있다. `Coverage`는 맵에 대한 생성 편향이며 실제 화면/체적 피복률과 같은 값이 아니다. 시드·피복·크기·발달·영역 크기·셀 간격을 각각 조절한다.

셀마다 시드 해시로 중심을 흔들고 R로 생성 여부, B로 폭, G로 상층 발달을 결정한다. 상층 발달 지역에는 확률적으로 어깨 로브가 함께 자란다. 유한 영역 외곽은 불규칙한 반경 감쇠로 점차 작아진다. 카메라는 생성 함수의 입력이 아니다. 근접/측면/상단 카메라만 생성된 경계에서 자동 계산한다.

Sky/LostSkies에서 참고한 것은 큰 질량의 연결, 스케일 위계, 깊이와 빈 공간의 대비다. 특정 장면의 창문·아치·영웅봉우리·의도된 비행 통로를 재현하지 않았다. 입력 분포의 결과로 틈이 생길 수 있지만 별도의 통로 좌표나 수작업 보정은 없다.

기본 시드1184는 **{default['Count']}개 구성 로브**다. 하층129개(S02 20/L02 109), 상층59개(M01 35/어깨 L02 24)이며 서로 겹쳐 하나의 매질을 만든다. 188개의 독립 구름 모델을 따로 배치한 것은 아니다. 영역은2.4km, 보수적 구성 로브 경계 폭은 약{default['MinWidth']:.0f}~{default['MaxWidth']:.0f}m다. 경계 박스에는 좌표 변형 여유가 들어가므로 실제 보이는 윤곽 폭과 동일하지 않다.

## 크기가 빈 느낌에 미치는 영향

같은 중심·유형·시드·개수·피복·카메라를 유지하고 `SizeMultiplier`만 바꿨다. 입력/생성 데이터는 `02_Validation/*_nodes.json`, 분포도는 `*_map.png`로 보존했다.

| 조건 | 구성 로브 수 | 원시 구름 알파>0.05인 화면 영역 |
|---|---:|---:|
| 같은 분포 / 크기0.45배 | {small['Count']} | {small['OpacityCoverage005'] * 100:.1f}% |
| 같은 분포 / 크기1.00배 | {default['Count']} | {default['OpacityCoverage005'] * 100:.1f}% |
| 시드1185 / 크기1.00배 | {seed2['Count']} | {seed2['OpacityCoverage005'] * 100:.1f}% |
| 시드1186 / 크기1.00배 | {seed3['Count']} | {seed3['OpacityCoverage005'] * 100:.1f}% |

이는960×615 GPU 모멘트 출력의 **현재 카메라별 측정값**이다. 보편적인 목표 피복률이 아니며, 시점/프레임이 다른 기존60개 씬의 RGB 기반7.7%와 직접 같은 측정법으로 비교하지 않는다. 개수를 늘리는 것뿐 아니라 덩어리 자체가 커지고 서로 겹치는 것이 빈 공간 개선에 기여했다.

## 렌더링 변경

기존3종의 실제3D 밀도·노멀·방향 차폐 텍스처를 공유한다. 표면에 플레인을 붙이거나 카메라용 구름 이미지를 런타임 대체물로 쓰지 않는다. 시드별 연속 좌표 변형과 비등방 크기를 적용하고, 변형의 Jacobian 전치 및 역스케일로 노멀을 보정했다.

겹치는 덩어리를 독립 이미지로 정렬하던 방식에서, 월드 공간 빈 목록을 조회해 한 레이 안에서 모든 밀도를 합산하는 방식으로 바꿨다. 원시 미세 불투명도/큰 붓면 광학 모멘트를 적분·누적한 뒤 공통 WarmShoulder 팔레트를 적용한다. 위치/형태 변경 후 광역 밀도와 그룹 방향 차폐 캐시를 다시 만든다. 빈 목록은 기본 최대29개이며 임의 상한으로 덩어리를 누락하지 않는다.

기존 스타일에13m 월드 크기의 DryGouache 마이크로 노멀을 더했다. **기존 소스의 중·대규모 붓결까지 완전히 독립 크기로 다시 생성한 것은 아니다.** 원본 내부4방향 차폐는 형태 변형에 대한 베이크 근사다. 그룹 차폐를 다시 계산해도 모든 접합 홈이 없어지지는 않는다.

하늘은 월드 방향에 고정한 그라데이션, 구름은 거리 기반 대기색을 사용한다. 실제 불투명 깊이까지 레이를 제한하고 장면 색 위에 합성한다. 카메라가 멈춘 상태에서 물체 깊이가 바뀌면 해당 픽셀의 누적을 폐기하고 재계산한다. 현재 검사한 HDRP/D3D12 단일 뷰 배열 슬라이스0 경로이며 XR/다른 그래픽API 검증은 하지 않았다.

## Play 조작과 검증

기본100m/s, Shift400m/s, Ctrl20m/s. WASD 이동/RMB 시선/QE 상하/휠 속도/R 복귀/F1 전경/F2 근접/F3 측면/F4 상단/1~3 품질/N 다음 시드/M 분포도/H 도움말/Esc 마우스 해제다. 상단 표시는 일반 Play 프레임 시간이며 정지 누적 완료 후에는 레이 계산을 대부분 재사용한다.

- 동일 시드의 노드 바이트와 맵 바이트 재현성 통과. 크기0.45배에서도 중심·유형·개수 동일. 피복0.38에서는68개로 감소했다.
- 세 시드, 전경·측면·상단·근접, 빈 입력, 볼륨 내부의 원시 모멘트 모든 채널 NaN/무한대0. 빈 입력은 구성0개/구름 알파0이었다.
- 일반 InputSystem 이벤트를 실제 Update/Play가 소비한14단계 검사. 실제 transform 변위와 적용 입력시간 기준100/400/20m/s, 키보드/마우스/시점/품질 변경 확인. 입력 해제를 Game 버퍼가 소비한 뒤 원래 포커스 정책을 복구했다.
- 고정 카메라에서 동일 화면 각크기의 임시 녹색 큐브를40m→1600m로 옮긴 뒤 제거했다. 전경은 구름을 가리고 배경은 구름에 가려졌다. 정착 후 캡처의 녹색 픽셀은{green['Depth_Foreground_Settled']}/0/0이다. 임시 물체는 저장 씬에 남기지 않았다.
- 기존60개 씬을 다시 열어 Play 렌더/카메라 연결/기본35m/s 보존 확인. 최종 씬 누락 컴포넌트0, 컴퓨트/표시 셰이더 메시지0. 반복 씬 재로딩 중 HDRP 반사 시스템 교체 경고1회가 있었으며 최종 재컴파일/확인에서는 오류·경고0이었다.

이동/정지의 FrameTiming 원본은 입력 로그에 보존했다. 에디터의 짧은 측정이며 독립 빌드 장시간 성능 기준으로 사용하지 않는다. 이동은 단일 지터 샘플이고 정지는32회 모멘트 누적이다. 이동 재투영/TAA와 장시간 깜빡임 검증은 남아 있다. 기존 ClouDream 운해/날씨를 변경하지 않아 그 프로젝트의 날씨 중단·재전환 검사는 이번에 재실행하지 않았다.

## Gemini 협업과 남은 차이

구독 계정의 **gemini-4-argon-high**, effort high를 두 실행 모두 사전 확인했고 API 키/추가AI크레딧/다른 모델로 대체하지 않았다. Gemini는 복사된 이미지와 문서를 읽고 시각 평가만 했으며 코드와 에셋은 GPT가 구현했다. 사전 검사/이미지 읽기 감사/원문/수용 JSON은 `03_Gemini`에 있다.

- 1차 `{reviews['Initial']['run']}`: 질량감 개선과 함께 평행 고랑·눈사람 반복·교차 골을 지적했다. GPT가 셀 흔들림 확대, 하층 깊이 중첩, 경계 감쇠, 좌표 변형과 확률적 어깨 성장으로 보강했다. 베이크 방향 검증 없는 무작위Yaw 제안은 채택하지 않았다. Gemini가 기둥 원본을 S02라고 추정한 부분도 실제 코드상 M01임을 교정했다.
- 2차 `{reviews['Final']['run']}`: `{reviews['Final']['verdict']}`. 크기 대조와 세 시드에서 연속 질량 개선을 확인했다. **화풍 완성 판정은 아니다.** 상층의 땅콩/기둥 계열, 고각도 자갈밭처럼 나뉜 로브와 접합 암부, 근접 거대 구형 윤곽, 균일한 마이크로 얼룩이 남는다고 평가했다. Gemini가 언급한 이동128스텝은 실제 기본192와 다르므로 구현 수치는 아래 계약을 따른다.

범위 내 공간 생성은 도입했지만, 이 남은 차이를 숨기기 위한 장면별 수동 보정은 하지 않았다. 근접용 중간 크기 밀도 부풀음, 합쳐진 매질의 노멀/차폐 재구성, 다양한 원본 로브 생성은 다음 그래픽 실험 과제다. 현재 원본3종을 재사용하므로 임의 메시의 동일 품질을 보장하지 않는다.

영역은 유한2.4km이며 무한 스트리밍이 아니다. 수평으로 멀리 벗어나면 전체 섬의 가장자리가 보인다. 원본 dense half-float 데이터 약1.264GB와 고정4방향 조명 한계도 유지된다. 메모리/거리LOD/실시간 자유광원/프로덕션 성능 최적화는 완료하지 않았다.

## 자료

- `00_Boards`: 원본 Play 이미지 연락판.
- `01_Captures`: 실제 Play PNG와 프레임 JSON. `R1_Default_Overview`는 초기 HDRP 배열 바인딩 실패 진단용이며 유효 결과가 아니다. 첫 프레임 깊이 검사는 `*_Settled` 결과를 사용한다.
- `02_Validation`: 분포/시드/노드·GPU·입력·깊이·회귀/최종 씬 증거.
- `03_Gemini`: 공통 목표를 포함한 두 평가 패킷과 구독/모델·이미지 읽기 감사.
- `04_Source`: 최종 새 구현, 공유 탐색 코드, 저장 씬과 프로필. 원본 Cloud Paint/RealCloud 소스라고 표현하지 않는다.
- `05_Iterations/R3_WarpOnly`: 하층/어깨 규칙 보강 전 비교·검사 기록.
- `CloudProceduralWorld.unitypackage`: 새 씬과 기존 공유 이식/필드 자료를 함께 묶은 패키지. 입력 시스템과HDRP17.6 등 프로젝트 패키지는 별도 요구된다. 완전히 빈 프로젝트의 임포트/독립 빌드는 미검증이다.

공통 GPU 계약: 구성 로브32bytes(월드원점+균일스케일 / 유형+시드+밀도+층), 범위별 빈 헤더8bytes, 인덱스4bytes. 밀도는 균일 스케일에 역비례 보정한다. Balanced는0.75 내부해상도, 이동192/정지384 점유 스텝 예산, 정지32샘플이다. 소스 좌표Blender Z-up→Unity Y-up을 위치/노멀 모두 동일하게 변환한다.
'''
    (ROOT / 'REPORT_KO.md').write_text(report, encoding='utf-8')
    (ROOT / 'IMPLEMENTATION_DECISIONS_KO.md').write_text('''# GPT 구현 결정

초기 Gemini의 고랑/반복/큰 질량 진단은 실제 측면 원본과 대조해 채택했다. 재현 가능한 일반 규칙으로 셀 지터 확대, 하층 깊이 중첩, 경계 감쇠, 연속 좌표 변형/노멀 보정, 상층 어깨 성장에 반영했다. 특별한 창문/아치/통로 수동 배치는 최신 사용자 범위에서 제외했다.

최종 평가의 상층 반복·고각도 접합 홈·근접 부풀음 부족은 미해결로 인정한다. 공간 생성 개선과 기존 근접 화풍 완성을 구분한다. 카메라별 파라미터나 예쁜 시드 선별로 숨기지 않았다. 원본3종에 대한 독립 중간 규모 밀도/노멀 재구성은 다음 실험으로 보류했다.

베이크된 자기차폐 검증 없이 무작위Yaw만 적용하는 제안은 기각했다. 원본 이름 S02 추정과 이동128스텝 추정은 코드상 M01과192로 교정했다. 시각 평가의 GPU/시간 안정성 추정은 채택하지 않고 실제 Play 입력·GPU 유한성·깊이/회귀 증거와 분리했다.

Gemini 응답의 코드/명령은 실행하지 않았다. 모든 수정은 GPT가 작성하고 Unity MCP로 배포·연결·컴파일·Play 검증했다. 기존 ClouDream의 운해/날씨 및 사용자의 다른 변경 사항은 수정하지 않았다.
''', encoding='utf-8')
    print(json.dumps(dict(root=str(ROOT), generation=checks, package_bytes=package['bytes'] if package else None), ensure_ascii=False))


if __name__ == '__main__':
    archive()
