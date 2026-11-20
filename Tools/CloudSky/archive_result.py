"""Assemble source-traceable sky environment, motion evidence, measured budgets and explicitly bounded forecasts."""

from pathlib import Path
import array
import bisect
import hashlib
import json
import math
import shutil
import statistics
import subprocess
import tarfile
from PIL import Image, ImageDraw, ImageFont

WORK = Path('D:/Dev/ClouDream')
UNITY = Path('D:/Dev/testCloud')
ROOT = Path('D:/AI/Codex/CloudSkyEnvironment_2026-11-12')


def read(path):
    """Load a frozen UTF-8 audit record."""
    return json.loads(Path(path).read_text(encoding='utf-8-sig'))


def write(path, value):
    """Write readable audit data without silently changing any source captures."""
    Path(path).parent.mkdir(parents=True, exist_ok=True)
    Path(path).write_text(json.dumps(value, ensure_ascii=False, indent=2), encoding='utf-8')


def contact_sheet():
    """Arrange actual unretouched screenshots with pose labels, retaining originals beside them."""
    selected = [('Sky_Forward', 'FORWARD / 6.78km altitude'), ('Sky_Reverse', 'REVERSE / same position'),
                ('Sky_Left', 'LEFT / same position'), ('Sky_Right', 'RIGHT / same position'),
                ('Sky_Above', 'ABOVE / 10.28km altitude'), ('Sky_FarRegion', 'DISTANT REGION / +120km,+80km'),
                ('Compare_Half', 'NEAR / runtime Compact source'), ('Sky_Inside', 'INSIDE / actual3D fog integration')]
    font = ImageFont.truetype('C:/Windows/Fonts/segoeui.ttf', 20)
    canvas = Image.new('RGB', (1324, 1840), '#112035')
    draw = ImageDraw.Draw(canvas)
    draw.text((16, 12), 'SKY ENVIRONMENT / ACTUAL UNITY PLAY / WORLD-SPACE STREAMING', font=font, fill='white')
    for index, (name, title) in enumerate(selected):
        x, y = 16 + index % 2 * 654, 54 + index // 2 * 445
        draw.text((x, y), title, font=font, fill='#d4e2f1')
        image = Image.open(ROOT / '01_Captures' / (name + '.png')).convert('RGB')
        image.thumbnail((640, 410), Image.Resampling.LANCZOS)
        canvas.paste(image, (x, y + 28))
    (ROOT / '00_Boards').mkdir(exist_ok=True)
    canvas.save(ROOT / '00_Boards/Environment.jpg', quality=94)
    compare = Image.new('RGB', (1960, 484), '#112035')
    draw = ImageDraw.Draw(compare)
    for index, (name, title) in enumerate([('Compare_Full', 'FULL / original resolution'), ('Compare_Half', 'COMPACT / half axes + RGBA8 style'), ('Compare_Quarter', 'QUARTER / rejected for near views')]):
        x = 14 + index * 648
        draw.text((x, 12), title, font=font, fill='white')
        image = Image.open(ROOT / '01_Captures' / (name + '.png')).convert('RGB')
        image.thumbnail((632, 430), Image.Resampling.LANCZOS)
        compare.paste(image, (x, 48))
    compare.save(ROOT / '00_Boards/Source_Quality.jpg', quality=96)


def movie():
    """Encode separately recorded Play frames using measured capture times; the clip is visual evidence, not a frame-pacing benchmark."""
    folder = ROOT / '06_FinalTraversal'
    result = read(folder / '02_Validation/traversal_captures.json')
    assert result['Complete'] and result['RestoredInput'] and result['ConsumedKeyUp']
    frames = result['Frames']
    indices = [item['Number'] for item in frames]
    elapsed = []
    total = 0
    for item in frames:
        total += item['Milliseconds'] / 1000
        elapsed.append(total)
    images = sorted((folder / '04_Flight').glob('frame_*.png'))
    assert len(images) == result['CaptureCount']
    timestamps = []
    for image in images:
        record = read(image.with_suffix('.json'))
        index = min(len(indices) - 1, bisect.bisect_left(indices, record['frame']))
        timestamps.append(elapsed[index])
    lines = ['ffconcat version 1.0']
    for index, image in enumerate(images):
        duration = .2
        if index + 1 < len(images):
            duration = max(.03, timestamps[index + 1] - timestamps[index])
        lines.extend(["file '" + image.as_posix() + "'", 'duration ' + str(duration)])
    lines.append("file '" + images[-1].as_posix() + "'")
    concat = folder / '04_Flight/captures.ffconcat'
    concat.write_text('\n'.join(lines) + '\n', encoding='utf-8')
    executable = WORK / '.utmp/cloud-media/imageio_ffmpeg/binaries/ffmpeg-win-x86_64-v9.0.2.exe'
    target = folder / 'CloudSky_18km_Flight.mp4'
    subprocess.run([str(executable), '-hide_banner', '-loglevel', 'error', '-y', '-f', 'concat', '-safe', '0',
        '-i', str(concat), '-vf', 'scale=1280:-2', '-r', '30', '-c:v', 'libx264', '-crf', '20', '-pix_fmt', 'yuv420p',
        '-movflags', '+faststart', str(target)], check=True)
    write(folder / 'video_evidence.json', dict(source='Actual Play end-of-frame captures, approximately5fps, held to measured timestamps; encoded30fps does not mean30unique captured frames/s.',
        files=len(images), distance_m=result['Distance'], wall_seconds=result['WallSeconds'], bytes=target.stat().st_size))


def audit_package():
    """Read every package entry to prove completion and prevent accidental inclusion of the original dense comparison data."""
    path = ROOT / 'CloudSkyEnvironment.unitypackage'
    if not path.exists():
        return None
    paths = []
    with tarfile.open(path, 'r:gz') as archive:
        for item in archive:
            if item.name.endswith('/pathname'):
                paths.append(archive.extractfile(item).read().decode('utf-8'))
    required = ['Assets/CloudSkyEnvironment/Scenes/CloudSkyFlight.unity',
                'Assets/CloudSkyEnvironment/Prefabs/CloudSkyEnvironment.prefab',
                'Assets/CloudSkyEnvironment/CloudSkyEnvironmentController.cs',
                'Assets/CloudSkyEnvironment/Data/Compact/M01/Cloud.asset']
    assert all(item in paths for item in required)
    assert not any(item.startswith('Assets/CloudVolumeTransfer/Data/') for item in paths)
    with path.open('rb') as stream:
        digest = hashlib.file_digest(stream, 'sha256').hexdigest()
    data = dict(bytes=path.stat().st_size, sha256=digest, assets=len(paths), paths=paths, required_present=True,
                original_dense_data_included=False)
    write(ROOT / '02_Validation/package_audit.json', data)
    return data


def archive():
    """Preserve the final implementation and separate measured values, visual judgments and unverified optimization forecasts."""
    source = ROOT / '05_Source'
    source.mkdir(exist_ok=True)
    for name in ['CloudSky', 'CloudProcedural']:
        shutil.copytree(WORK / 'Tools' / name, source / name, dirs_exist_ok=True, ignore=shutil.ignore_patterns('__pycache__'))
    shutil.copytree(WORK / 'Tools/CloudField/Unity', source / 'SharedField', dirs_exist_ok=True)
    shutil.copytree(WORK / 'Tools/UnityTransfer/Unity', source / 'SharedTransfer', dirs_exist_ok=True)
    shutil.copytree(UNITY / 'Assets/CloudSkyEnvironment/Profiles', source / 'Profiles', dirs_exist_ok=True)
    budgets = read(ROOT / '02_Validation/source_memory.json')['Sets']
    memory = {item['Label']: item for item in budgets}
    benchmark = read(ROOT / '02_Validation/benchmark.json')
    current = read(ROOT / '02_Validation/final_environment_budget.json')
    assert benchmark['Complete'] and len(benchmark['Cases']) == 21
    assert all(case['GpuSamples'] == 120 and case['MovingFrames'] == 120 for case in benchmark['Cases'])
    assert current['Complete']
    assert read(ROOT / '02_Validation/legacy60.json')['nodes'] == 60
    assert read(ROOT / '02_Validation/legacy188.json')['nodes'] == 188
    assert read(ROOT / '02_Validation/final_scene.json')['missingComponents'] == 0
    cpu = read(ROOT / '02_Validation/generation_continuity.json')
    assert cpu['IdenticalRepeat'] and cpu['ChangedOverlapNodes'] == 0
    assert all(case['OutsideVerticalBounds'] == 0 for case in cpu['Seeds'])
    assertions = []
    for name in ['Sky_Forward', 'Sky_Reverse', 'Sky_Left', 'Sky_Right', 'Sky_Above', 'Sky_Inside', 'Sky_FarRegion', 'Sky_Empty',
                 'Compare_Full', 'Compare_Half', 'Compare_Quarter', 'Seam_A', 'Seam_B']:
        record = read(ROOT / '02_Validation' / (name + '.json'))
        assert not record['GPUError'] and record['NonFinite'] == 0
        assertions.append(dict(label=name, pixels=record['Pixels'], nodes=record['Nodes'], nonfinite=record['NonFinite']))
    a, b = array.array('f'), array.array('f')
    a.frombytes((ROOT / '02_Validation/Seam_A.rgba32f').read_bytes())
    b.frombytes((ROOT / '02_Validation/Seam_B.rgba32f').read_bytes())
    differences = []
    for channel in range(4):
        values = [abs(x - y) for x, y in zip(a[channel::4], b[channel::4])]
        differences.append(dict(mean=statistics.mean(values), maximum=max(values)))
    assert differences[1]['maximum'] < .001 and differences[3]['maximum'] < .001
    write(ROOT / '02_Validation/gpu_and_seam_summary.json', dict(poses=assertions, raw_optical_moment_differences=differences))
    trip = read(ROOT / '06_FinalTraversal/02_Validation/traversal_profile.json')
    assert trip['Complete'] and trip['RestoredInput'] and trip['ConsumedKeyUp']
    frames = trip['Frames'][32:]
    times = sorted(item['Milliseconds'] for item in frames)
    travel = dict(distance=trip['Distance'], regions=trip['Generations'], frames=len(frames), mean_ms=statistics.mean(times),
        p95_ms=times[math.ceil(len(times) * .95) - 1], max_ms=max(times), nodes_min=min(item['Nodes'] for item in frames),
        nodes_max=max(item['Nodes'] for item in frames), method='Timing-only actual cruise; first32Game frames excluded as startup/tool warmup. Raw frames remain preserved.')
    write(ROOT / '02_Validation/final_traversal_summary.json', travel)
    reviews = {}
    for label in ['Initial', 'Final', 'Interior']:
        path = next((ROOT / '03_Gemini' / label / 'runs').glob('*/review.accepted.json'))
        preflight = read(path.parent / 'preflight.json')
        assert preflight['model']['id'] == 'gemini-4-argon-high' and preflight['subscription_argon_quota_confirmed']
        reviews[label] = dict(run=path.parent.name, verdict=read(path)['verdict'])
    write(ROOT / '02_Validation/review_runs.json', reviews)
    contact_sheet()
    movie()
    package = audit_package()
    rows = []
    for pose in ['Approach', 'Inside', 'Above']:
        cases = {}
        for label in ['Full_reference', 'Compact_same_budget', 'Compact_Balanced']:
            cases[label] = next(item for item in benchmark['Cases'] if item['Label'] == label and item['Pose'] == pose)
        rows.append('| ' + pose + ' | ' + ' | '.join(f"{cases[label]['TraceGpuMeanMs']:.2f}" for label in cases) + ' |')
    final_rows = '\n'.join(f"| {item['Pose']} | {item['TraceGpuMeanMs']:.2f} | {item['TraceGpuP95Ms']:.2f} |" for item in current['Cases'])
    storage = '\n'.join(f"| {item['Label']} | {item['TexelBytes']/1e6:.1f} | {item['ReportedRuntimeBytes']/1e6:.1f} | {item['ReadableTextures']} |" for item in budgets)
    gpu_table = '\n'.join(rows)
    reduction = 100 * (1 - memory['Compact']['TexelBytes'] / memory['Full']['TexelBytes'])
    report = f'''# 하늘 환경 구축과 최적화 검증 — 2026-11-12

testCloud에 **월드 좌표 기반의 스트리밍 하늘 환경**을 만들었다. 탐색 씬은 환경을 비행해 확인하는 진입점이며, 같은 환경을 기존 플레이어 카메라에 연결하는 컨트롤러와 프리팹도 제공한다. 구름 좌표·아치·통로·영웅 구도를 수동으로 배치하지 않았다. 기존 ClouDream 운해/날씨는 변경하지 않았다.

- 씬: `D:/Dev/testCloud/Assets/CloudSkyEnvironment/Scenes/CloudSkyFlight.unity`
- 프리팹: `Assets/CloudSkyEnvironment/Prefabs/CloudSkyEnvironment.prefab`
- 프로필: `Assets/CloudSkyEnvironment/Profiles/Sky.asset`
- [사방·근접·내부 비교](00_Boards/Environment.jpg)
- [18km 실제 비행 영상](06_FinalTraversal/CloudSky_18km_Flight.mp4)
- [해상도/패킹 품질 대조](00_Boards/Source_Quality.jpg)
- [최적화 상세 보고서](OPTIMIZATION_KO.md)
- [환경 Unity 패키지](CloudSkyEnvironment.unitypackage): 기본Compact자료와공유코드만포함하며원본dense비교자료는제외했다. HDRP17.6/InputSystem등프로젝트패키지는별도필요하며완전히빈프로젝트의임포트/독립빌드는미검증이다.

## 구축한 환경

구름은 전후좌우와 상하 공간의3D밀도다. 아래에는 운해, 위에는 지역 발달에 따른 큰 부피와 희박한 고층 덩어리가 있다. 시드와 절대 월드 셀 좌표의 해시, 연속 지역 분포에서 피복·발달·크기를 정한다. 카메라는 필요한 셀의 상주 범위만 선택하고 구름 자체의 세계 위치/형태는 바꾸지 않는다.

기본 상주 작업 영역은72km, 이동 단위4.5km, 실제 레이 범위28km다. 관측 범위 바깥에 기여 덩어리를 더 유지하는 가드밴드가 있고 캐시 이동은 정확한 텍셀 격자에 맞춘다. 수평 위치를+120km,+80km 옮긴 구역에서도 새 분포를 확인했다. **상주 영역은 무한 크기가 아니며, 무한 정밀도/행성 대기를 구현했다는 뜻은 아니다.**

구성 로브의 보수적 경계 폭은 기본 시드에서 약1.58~11.50km, 다른 두 시드까지는 약12.08km다. 부풀음 여유가 포함된 경계 폭이므로 실제 보이는 윤곽 폭과 같지는 않다. 가까이서 스쳐 지나는 부피와 멀리 겹치는 질량을 모두 갖춘다.18km 실제 입력 비행 동안 상주 로브 수는{travel['nodes_min']}~{travel['nodes_max']}개로 유지됐고{trip['Generations']}회 갱신했다.

표면은 기존 미세/광역 광학 모멘트와 공통 회화 팔레트를 유지한다. 카메라가 실제 밀도 안으로 들어가면 별도의 내부3D밀도 적분을96스텝 이내에서 수행한다. 무한히 진한 원본 코어를 유한 평균자유행로의 안개로 매핑하고, 태양 방향의 HG형 전방산란과 다중산란 근사/월드 공간 농담을 사용한다. 깊은 내부의 실루엣 소실은 안개 특성으로 유지하되 균일한 단색은 방향성 농담으로 보강했다. 완전한 물리 다중산란은 아니다.

월드 하늘/거리 대기색, HDRP GradientSky 환경광·반사 프로필, 방향광을 제공한다. 기존 불투명 장면 깊이까지 레이를 제한한다. 기본 태양은 원본 L0이며 자유 태양 이동·낮밤·날씨 전환 시스템은 이번에 구현하지 않았다. 지형/행성 지표/캐릭터/바람 애니메이션도 별도 영역이다.

## 재사용과 조작

프리팹의 `CloudSkyEnvironmentController.TargetCamera`에 플레이어 카메라를 지정하거나 런타임에 `AttachTo(playerCamera)`를 호출한다. 연결 시 기존 카메라의 위치·방향·FOV·이동 스크립트를 유지하고, 멀리 있는 구름을 볼 수 있도록 far plane을 최소30km로 늘린다. 실제 별도 카메라 테스트에서 FOV57/near0.35 보존, 새로운 이동 컴포넌트0개, 정상 렌더593프레임을 확인했다. 기존의 복수 구름 패스/멀티 카메라/XR 병합까지 검증한 것은 아니다.

탐색 기본250m/s, Shift1000m/s, Ctrl50m/s. WASD/RMB/QE/휠, P 자동 전진, R/F1 복귀, F2 근접, F3 주변 측면, F4 상단, M 분포도, N 다음 시드,1~3 품질이다. 촬영용 조작/입력 정책은 테스트 후 원래대로 복구한다.

## 측정과 최적화 결과

RTX4080 / D3D12 / Unity6000.6.7f1 / HDRP17.6 / GameView1280×820에서21조건을 측정했다. 조건마다 동일 카메라 위치 시퀀스,32워밍업 후120이동 프레임, PNG저장 없이 GPU CustomSampler를 사용했다. 아래는 **구름 추적 GPU 시간(ms)**이며 전체 게임 프레임 시간이 아니다.

| 시점 | 원본 데이터·0.75해상도 | Compact·같은0.75예산 | Compact·기본0.55예산 |
|---|---:|---:|---:|
{gpu_table}

최종 버퍼 재사용/환경 연결 버전의 기본 예산 재검사는 다음과 같다.

| 시점 | GPU 평균ms | GPU P95ms |
|---|---:|---:|
{final_rows}

| 데이터 | 원시 텍셀MB | Unity 보고 리소스MB | 읽기 가능 텍스처 수 |
|---|---:|---:|---:|
{storage}

MB는10^6bytes다. 기본Compact의 원시 텍셀 예산은 약{reduction:.1f}% 줄었다. 밀도는RHalf, 노멀은 선형RGBA8에 인코드 후 복호화,4방향 차폐도RGBA8로 저장하고 CPU읽기 복사를 비활성화했다. Unity 보고 값에는 드라이버/에디터/리소스 비용이 섞일 수 있으며 **프로세스 전체 RAM/실제 VRAM 계측값과 동일하지 않다.** 비교를 위해 불러온 원본도 에디터에 남을 수 있다. 기본 렌더 타깃은 별도 약32.0MB가 보고됐다.

GPU 축소만으로 완료한 것으로 보지 않았다. 최종18km 무촬영 비행(처음32프레임 제외)은 프레임 벽시계 평균{travel['mean_ms']:.2f}ms/P95{travel['p95_ms']:.2f}ms/최대{travel['max_ms']:.2f}ms였다. 버퍼 용량 재사용과 빈 셀 리스트 지연 생성을 적용했지만 드문 갱신 지연은 남았다. 적용 전후 최대 지연이 줄었다고 입증하지 못했으므로 개선 배수로 주장하지 않는다. 에디터·GC·CPU생성/업로드가 포함된 값이며 독립 빌드60fps 보장은 아니다.

FrameTimingManager 전체GPU 값은 커스텀 추적 GPU시간보다 작게 보고되는 불일치가 있어 전체 게임 GPU예산 판단에 쓰지 않았다. 직접 GPU 샘플과 무촬영 벽시계 자료를 보존했다. 영상은 약5fps 원본 캡처를 실제 타임스탬프에 맞춰30fps로 인코딩했으며 프레임 페이싱 증거가 아니다.

## 검증과 남은 차이

- 동일 시드 반복 재현, 영역 이동 시 내부555개 레시피 변경0. 세 시드 상층/고층 분포와 수직 경계 검사 통과.
- 같은 카메라에서 캐시 작업 영역만 이동한 광학 모멘트 비교와13조건 GPU 모든 채널 유한성 검사. 빈 입력은 로브0/알파0.
-18km 실제P+Shift입력 이동, 영역 갱신, 입력 해제를 Game 버퍼가 소비한 후 정책 복원. 촬영과 성능 측정은 별도로 수행.
- 기존 플레이어 카메라 연결, 기존60개/유한188개 씬 회귀, 최종 씬/패키지 검사는 `02_Validation`에 보관한다.

추가 점검에서 반복 씬/카메라 전환과 동기 GPU읽기 검사 후 GPUFence 오류1회를 관측했다. 실제 GPU멈춤은 관측하지 않았고, 읽기/촬영 없는 후속 일반 비행 감사는 `07_StabilityAudit`에 분리했다. 현재 런타임 코드에는 직접 GPU펜스 대기/비동기 커맨드 제출이 없지만 원인을 확정하지 못했으므로 **동기화 문제가 완전히 해결됐다고 선언하지 않는다.** 독립 플레이어/D3D12 전환 검증이 남는다. 반복 재로딩 중 HDRP 반사 시스템 재할당 경고도 관측했다.

구독 `gemini-4-argon-high`로3회 시각 검토했고 실제 변경은GPT가 수행했다. 초기에는 납작한 고층 막대/반복/내부 단색을 지적받아 고층 분포·크기 위계·3D내부 산란을 보강했다. 최종 대조에서Compact는 근접 화풍 보존 가능한 기본 데이터로 평가받았고 Quarter는 계단/붓결 소실로 근·중거리에서 기각했다. 내부 재평가는 P1단색 문제 보완과 외부 붓면 보존을 확인했다.

**남은 시각 한계는 둥근 기둥/납작한 모듈의 반복, 고각도 덩어리 접합 홈, 원경의 탁한 느낌, 내부의 완만한 깊이 단서와 계조 밴딩이다.** 원본3종을 재사용하므로 임의 메시·모든 구름 유형의 품질을 보장하지 않는다. 회화 스타일 완성, 장시간 TAA/초고속 진입·이탈, 다른 GPU/해상도/독립 빌드는 추가 검증이 필요하다. 상세 반영/보류는 `IMPLEMENTATION_DECISIONS_KO.md`를 따른다.

자료: `00_Boards` 비교, `01_Captures` 실제Play/프레임JSON, `02_Validation` 수치, `03_Gemini` 원본 평가와 구독/모델·이미지읽기 감사, `05_Source` 새 구현, `06_FinalTraversal` 최종비행. 기존 `04_Flight`와 루트의 초기 비행 로그는 내부 산란/버퍼 재사용 전 진단 자료다. 원본 Cloud Paint/RealCloud 소스를 복원한 것으로 표현하지 않는다.
'''
    (ROOT / 'REPORT_KO.md').write_text(report, encoding='utf-8')
    optimization = f'''# 최적화 실측과 예상

현재 기본 품질에서 구름 GPU추적은 최종3시점 평균 약{min(item['TraceGpuMeanMs'] for item in current['Cases']):.2f}~{max(item['TraceGpuMeanMs'] for item in current['Cases']):.2f}ms다. 원본 대비 축소·패킹과 내부 렌더예산 조정이 효과가 있었다. 최종 제품의 병목은 GPU만이 아니라 드문 CPU스트리밍 갱신과 근접 그래픽 품질이다.

## 실제 적용

1. 3종 원본을 공유하고 카메라 근처 작업 영역만 상주한다. 셀 좌표/시드가 레시피를 결정하여 이동해도 바뀌지 않는다.
2. 각 축 절반 해상도의 별도 텍스처, 노멀/차폐RGBA8 패킹, CPU읽기 비활성화. 원본 자료는 보존한다.
3. 기본 내부 렌더0.55배, 이동128/정지256점유스텝, 정지32샘플. 원거리 스텝 확대, 빈 공간 가이드와 조기 불투명 종료를 사용한다.
4. 원시 모멘트 재투영과 깊이·불투명도 이탈 거부. 카메라/영역/광원/입력 변경 시 이력을 무효화한다. 완성형TAA나 모든 ghosting해소라고 주장하지 않는다.
5. GPU버퍼 용량과 광역 캐시를 재사용하고 빈 셀 리스트를 늦게 만든다. 최대 프레임 지연은 여전히 약{travel['max_ms']:.1f}ms로 관측되었다.

## 추가 가능성과 채택 조건 — 아래는 미구현/미검증 예상

| 우선순위 | 후보 | 예상 이득 | 검증해야 할 손실/조건 |
|---|---|---|---|
| 1 | 셀 레시피·빈 목록을 작업 스레드/Jobs로 생성하고 전후 버퍼 교대 | 드문 CPU갱신 피크를 프레임 밖으로 분산 | 관리 객체/Texture2D업로드를 분리하고 새 영역 준비 전 기존 가드밴드 유지 |
| 1 | 분포도 미니맵 생성 지연, 새 경계 캐시의 증분 생성 | 가시 화면과 무관한 재생성/업로드 감소 | 방향 차폐는 멀리까지 영향을 주므로 경계만 단순 갱신하면 오차 발생 |
| 2 | 먼 거리 전용Quarter/희소브릭/거리 가속 자료 | 메모리·빈 공간 조회/대역폭 추가 절감 가능 | Quarter는 현재 근·중거리에서 기각. 전환 시 솜털/실루엣/조명 연속성 검사 필요 |
| 2 | 전체 화면의 깊이 인지 업샘플·체커보드 재투영 개선 | 고해상도 픽셀 예산을 더 줄일 여지 | 노이즈 끓음·가림 노출·계조/윤곽 손실을 연속 프레임으로 검사 |
| 3 | 바닥/봉우리의 새 중간 규모 부피 생성 및 합쳐진 노멀/차폐 재구성 | 자갈·기둥 반복과 접합 홈 감소 | 시각적 이득과 생성/캐시 비용의 새 균형 필요 |

현재 출력은1280×820이다. 픽셀 수만 비례한다고 가정하면1080p는약1.98배,4K는약7.90배다. 예를 들어현재최악시점의평균추적{max(item['TraceGpuMeanMs'] for item in current['Cases']):.2f}ms에이비율을곱하는것은초기예산추정에만쓸수있다. 캐시/메모리대역폭/CPU/업샘플 고정비 때문에 실제측정과다르다.4K에서는빠른예산/거리LOD등을고려할여지가크지만60fps를보장하지않는다.

다른GPU에 RTX4080결과를 그대로 환산하지 않는다. 독립 플레이어 빌드의 워스트구역·장시간 비행·전체장면 VRAM/CPU 및 다른컨텐츠 예산을 먼저 측정해야 한다. 현재커스텀패스는AfterPostProcess이므로DLSS를켜면이구름까지자동으로동일하게재구성된다고가정하지않는다.

참고한 원리: [Unity GPU 샘플 측정](https://docs.unity.com/en-us/engine/6000.6/script-reference/unityengine/rendering/commandbuffer/beginsample), [Recorder의 GPU3프레임 지연](https://docs.unity3d.com/cn/6000.0/ScriptReference/Profiling.Recorder.html), [Texture3D CPU읽기 복사 해제](https://docs.unity.cn/2023.3/Documentation/ScriptReference/Texture3D.Apply.html), [Nubis³의 복셀/거리·메모리 가속 원리](https://www.guerrilla-games.com/read/nubis-cubed). 해당게임의 정확한 내부 구현이나 성능을 우리것으로 인용하지 않는다.
'''
    (ROOT / 'OPTIMIZATION_KO.md').write_text(optimization, encoding='utf-8')
    (ROOT / 'IMPLEMENTATION_DECISIONS_KO.md').write_text('''# GPT 반영 기록

초기평가의 단일 구름 확대 반복/고층 막대/공간 증거 부족을 채택했다. 지역·셀 크기 위계를 보강하고 납작한 고층 막대를 희박한 고층 적란 덩어리로 바꾸며 사방·내부·+120km 구역을 제출했다. 특정 장면의 창문/아치/통로는 만들지 않았다.

최종평가의Compact 채택, Quarter 근·중거리 기각을 수용했다. 성능만으로20MB Quarter를 기본으로 삼지 않았다. 상층 모듈 반복/자갈밭·접합 홈/탁한 원경은 남은 시각 한계로 기록했다.

P1단색 내부는 실제 밀도 조회와 코어3D광학 적분, 태양 방향 산란/다중산란 근사로 보강했다. 후속구독평가가방향성농담과외부붓면보존을확인했다. 계조밴딩/완만한내부깊이단서와연속시간안정성은미해결검증으로남겼다.

GPU프레임 전체값과 직접 구름GPU샘플의 불일치를 숨기지 않았다. 직접샘플120이동프레임을 근거로 비교하고 FrameTimingManager의 작은 전체GPU값을 성능목표로 쓰지 않았다. 버퍼 재사용을 구현했지만 최대 CPU지연 감소는 입증하지 못해 개선으로 단정하지 않았다. 초기 측정 폴더 경로 오류는 수정 후 별도 최종 비행으로 재검증했다.

Gemini는 구독ArgonHigh로 시각평가만 했다. 실제 코드·에셋·장면·검증은 GPT가 Unity MCP로 처리했다. 원본3D데이터를 새LOD로 파생했고 CloudPaint/RealCloud 원본소스라고 부르지 않는다.
''', encoding='utf-8')
    print(json.dumps(dict(root=str(ROOT), package_bytes=package['bytes'] if package else None, travel=travel), ensure_ascii=False))


if __name__ == '__main__':
    archive()
