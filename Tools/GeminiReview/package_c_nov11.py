"""Create comparison artifacts and a candid final report from the validated selected asset."""

from pathlib import Path
import json
import hashlib
import shutil
from PIL import Image, ImageDraw, ImageFont

ROOT = Path('D:/AI/Codex/CloudC_Refinement_2026-11-11')
BASE = Path('D:/AI/Codex/CloudC_DeferredPaint_2026-11-07')


def font(size):
    """Use a stable local font for evidence-board labels."""
    return ImageFont.truetype('C:/Windows/Fonts/arial.ttf', size)


def fit(path, width, height):
    """Fit the complete actual render, preserving its full framing and artifacts."""
    source = Image.open(path).convert('RGB')
    source.thumbnail((width, height), Image.Resampling.LANCZOS)
    image = Image.new('RGB', (width, height), '#14202d')
    image.paste(source, ((width - source.width) // 2, (height - source.height) // 2))
    return image


def before_after(name):
    """Present matching R4 and selected views without repainting any image pixels."""
    folder = 'Trials'
    if name == 'C_Lite':
        folder = 'Lite'
    board = Image.new('RGB', (1600, 2050), '#111b27')
    draw = ImageDraw.Draw(board)
    draw.text((20, 12), 'C VOLUME / R4 control and R5 selected / same cameras and exposure', font=font(25), fill='white')
    draw.text((20, 55), 'BEFORE / R4', font=font(23), fill='#dbdfe5')
    draw.text((820, 55), 'AFTER / ' + name, font=font(23), fill='#f4d4a4')
    for row, (view, sun) in enumerate([('Front', 0), ('Close', 0), ('Front', 2)]):
        old_folder = BASE / '02_Renders/R4'
        if sun:
            old_folder = BASE / '02_Renders/Lighting'
        old = old_folder / ('C_PaintedPlanes_' + view + '_L' + str(sun) + '.png')
        new = ROOT / '02_Renders' / folder / (name + '_' + view + '_L' + str(sun) + '.png')
        y = 95 + row * 645
        board.paste(fit(old, 790, 632), (5, y))
        board.paste(fit(new, 790, 632), (805, y))
        draw.text((15, y + 610), view + ' / Sun' + str(sun), font=font(19), fill='#a9c6de')
    board.save(ROOT / '08_Record/R4_R5_Before_After.jpg', quality=95)


def gallery():
    """Keep every tested route available as compact records beside full-resolution original captures."""
    entries = [('R4', BASE / '02_Renders/R4', 'C_PaintedPlanes'),
               ('High', ROOT / '02_Renders/Trials', 'C_High'),
               ('Nested', ROOT / '02_Renders/Trials', 'C_Nested'),
               ('LightRange', ROOT / '02_Renders/Trials', 'C_LightRange'),
               ('WarmShoulder', ROOT / '02_Renders/Trials', 'C_WarmShoulder'),
               ('Shallow', ROOT / '02_Renders/Trials', 'C_Shallow'),
               ('SurfaceLight', ROOT / '02_Renders/Surface', 'C_SurfaceLight'),
               ('Lite', ROOT / '02_Renders/Lite', 'C_Lite')]
    board = Image.new('RGB', (2560, 880), '#111b27')
    draw = ImageDraw.Draw(board)
    draw.text((10, 8), 'ACTUAL TRIAL RECORDS / raw full-resolution captures preserved separately', font=font(22), fill='white')
    for column, (label, folder, method) in enumerate(entries):
        x = column * 320
        draw.text((x + 8, 45), label, font=font(20), fill='#f3d5aa')
        for row, view in enumerate(['Front', 'Close', 'Edge']):
            y = 75 + row * 265
            board.paste(fit(folder / (method + '_' + view + '_L0.png'), 315, 252), (x + 2, y))
    board.save(ROOT / '08_Record/All_Trials.jpg', quality=95)


def motion_boards():
    """Package the limited offline camera samples as both contacts and small animated previews."""
    for kind in ['Orbit', 'Arc']:
        contact = Image.new('RGB', (1600, 750), '#111b27')
        draw = ImageDraw.Draw(contact)
        draw.text((10, 8), kind + ' / 8 offline camera samples / not a runtime stability test', font=font(22), fill='white')
        frames = []
        for index in range(8):
            path = ROOT / '02_Renders/Motion' / (kind + '_' + str(index).zfill(2) + '.png')
            contact.paste(fit(path, 395, 316), (index % 4 * 400, 50 + index // 4 * 350))
            frames.append(fit(path, 800, 640))
        contact.save(ROOT / '08_Record' / (kind + '_Contact.jpg'), quality=95)
        duration = 400
        if kind == 'Arc':
            duration = 150
        frames[0].save(ROOT / '06_Final' / (kind + '_Samples.gif'), save_all=True,
                       append_images=frames[1:], duration=duration, loop=0)


def package():
    """Write the actual selection, limitations, model evidence and exact source manifest."""
    final = json.loads((ROOT / '04_Validation/final_asset.json').read_text(encoding='utf-8'))
    name = final['selected']
    before_after(name)
    gallery()
    motion_boards()
    original = json.loads((ROOT / '04_Validation/original_hashes_before.json').read_text())
    after = {path: hashlib.sha256(Path(path).read_bytes()).hexdigest() for path in original}
    assert original == after
    (ROOT / '04_Validation/original_hashes_after.json').write_text(json.dumps(after, indent=2))
    runs = []
    for path in sorted((ROOT / '03_Evaluation/runs').glob('*/review.accepted.json')):
        response = json.loads(path.read_text(encoding='utf-8'))
        runs.append(dict(run=path.parent.name, verdict=response['verdict'], summary=response['summary']))
    (ROOT / 'Gemini_Reviews_KO.md').write_text('\n\n'.join('## ' + row['run'] + '\n\n' + row['summary'] for row in runs), encoding='utf-8')
    for filename in ['refine_c_nov11.py', 'start_c_nov11.py', 'prepare_c_highfields.py',
                     'prepare_c_surface_proxy.py', 'build_c_nov11.py', 'validate_c_nov11.py',
                     'finalize_c_nov11.py', 'package_c_nov11.py', 'build_c_deferred.py',
                     'prepare_c_bitmap_fields.py', 'prepare_c_latched_planes.py', 'refinement_light_presets.py']:
        shutil.copy2(Path('Tools/GeminiReview') / filename, ROOT / '05_Source' / filename)
    shutil.copy2(BASE / '05_Source/imagegen_prompts.json', ROOT / '05_Source/imagegen_prompts.json')
    report = '''# C 회화 구름 R5 — 남은 차이 조사 및 보강

선별 결과: **{name}**. 이전 R4를 보존한 별도 Blender 시제품이다. Gemini 구독 `gemini-4-argon-high`가 사전9장, 후보25장, 최종13장 원본을 실제 읽고 평가했다. 모델/구독/이미지 읽기/해시 검증 기록은 `03_Evaluation/runs`에 있다. 평가·분석은 Gemini, 구현·렌더·검증은 GPT가 수행했다. Unity는 변경하지 않았다.

## 만들어 둔 자료

- `06_Final/C_PaintedVolume_R5.blend`: 실험을 제거한 단일 선별 에셋. 같은 폴더의 두 GIF는 제한된 오프라인 회전/작은 카메라 이동 표본이다.
- `07_Data/C_FineOpacity.vdb`, `C_PaintLighting.vdb`: 반드시 함께 유지할 상대 경로 캐시. 최종 조명 캐시 {mb:.1f}MB, 원래 카메라 밀도 캐시 {fine:.1f}MB.
- `08_Record/R4_R5_Before_After.jpg`: 정면/근접/정면광 동일 조건 전후. `All_Trials.jpg`: 일곱 보정 후보와 R4 기록.
- `02_Renders`: 모든 후보의1280×1024 원본, 최종 재개방 렌더 및 오프라인 카메라 표본.
- `Gemini_Reviews_KO.md`, `implementation_decisions.md`: 평가와 GPT의 채택·보류·기각 이유.
- `04_Validation`: 밀도 전체 복셀 해시, 외곽 알파, 레이어 분리, 원본 보존 및 재개방 일치 검사. `05_Source`: 계산/제작/평가/패키징 소스 복사본.

## 실제 개선과 선별 과정

1. **High**: 기존867개 큰 붓면, 시드, PNG, 팔레트를 고정하고 조명 간격만 .0495→.02475m로 바꿨다. 효과는 작아 해상도만이 주원인이라는 가설은 지지되지 않았다.
2. **Nested**: 큰 붓면 위에1733개 작은 비등방 PNG 법선/차폐 면을 더했다. 큰2D 명암 그룹을 유지하면서 작은 방향성 변화가 늘었다.
3. **LightRange**: NdotL 범위를 바꿨으나 정면광 밝은 면 단조로움 완화가 미미해 제외했다.
4. **WarmShoulder**: 연속 크림/피치 하이라이트 계조로 밝은 면의 내부 변화를 보강했다. 후보25장 평가에서 상대최선이었다.
5. **Shallow**: 조명 프록시 게인을1.8→6으로 올렸으나 어두운 반점과 얇아진 밝은 림이 생겨 제외했다.
6. **SurfaceLight**: 가시 알파는 원래 볼륨으로 유지하고 독립 닫힌 가이드 메시에서 조명만 계산했다. 볼륨 깊이 적분을 제거해도 부드러운 붓면이 남았고 딱딱한 띠/삼각 패치가 노출되어 제외했다.
7. **Lite**: 완성된 Nested 필드만2×2×2 필터링해 .0495m로 줄이고 WarmShoulder의 나머지 설정을 유지했다. 파일173.85→58.38MB(약66% 감소)의 품질 절충을 실제 이미지로 재평가했다. 최종 선별은 위에 명시한 하나이며 다른 후보는 기록이다. 파일 크기를 GPU 성능으로 해석하지 않는다.

## 남은 차이와 정확히 단정하지 못한 부분

- 레퍼런스의 짧고 각진 갈필/밝은 턱/그림자 홈에 비해 근접 붓면이 여전히 부드럽고, 작은 터치 일부는 흐름을 잇는 연쇄 붓질보다 고립된 반점처럼 보인다. 해상도·마스크 중첩·광학 평균화·보간이 복합적으로 작용한다. 표면 대조는 팔레트/샘플 위치/삼각 보간도 달라 광학 적분만을 원인으로 확정할 수 없다.
- 측후면에서 비슷한 구형 로브가 반복된다. 이번 시험은 가시 밀도 고정 대조였으므로 형상 자체를 개선했다고 주장하지 않는다. 독립 가이드/밀도 생성 단계에서 비대칭·방향성 위계를 다시 설계해야 한다.
- 원본 Cloud Paint 내부 소스는 없다. 사용자의 이미지에 보이는 선택 테두리만으로 플레인/볼륨/특정 노드를 확정하거나 원본 알고리즘 복원으로 표현하지 않는다.
- 태양3방향 캐시만 유효하다. 임의 태양 회전·회전/스케일 배치·실시간 변형·내부 비행·게임LOD/GPU시간·TAA 안정성·Unity 이식은 미검증이다.

## 열어서 확인

`.blend`와 `../07_Data` 상대 위치를 유지한다. 열릴 때는 내장 실제 렌더 미리보기가 보인다. **F12**로 두 View Layer와 컴포지터를 다시 렌더한다. 원시 RGB는 명암/붓/에너지 모멘트이므로 일반 재질 미리보기 색과 최종 결과는 다르다. 내장 `Set_Sun_Preset.py`의 `apply_sun_preset(0/1/2)`로 두 볼륨을 함께 바꾼다. VDB 하나를 Unity에 넣는 것만으로 같은 모습이 나오는 구조가 아니다.

검증은 렌더의 외곽 알파와 원본 밀도, 재개방 결과의 재현성을 확인하는 범위다. 목표 완성, 사용자 정식 채택 또는 게임 준비 판정은 하지 않는다.

최종 확인: 저장된 단일 선별 `.blend`를 다시 열어 렌더한 정면 RGBA는 Gemini 제출본과 평균/최대 픽셀 차이0이다. 세 조명 프리셋의 두 볼륨 채널 동기화와 상대 캐시 파일 존재를 확인했다. 선별본의 Edge 외곽 알파도 R4와 평균/최대차0이다. 이전 R4 원본 `.blend`/두 `.vdb` 해시는 작업 전후 동일하다. 오프라인 회전 표본에서는 측후면 구형 로브 반복이 남는 것을 확인했다.
'''.format(name=name, mb=final['proxy_bytes'] / 1e6, fine=final['fine_bytes'] / 1e6)
    (ROOT / 'REPORT_KO.md').write_text(report, encoding='utf-8')
    decisions = '''# GPT 구현 판단

- Gemini 사전 F1: 고해상도 단독 대조를 채택. 효과는 작았고 단독 해상도 원인설은 보류했다.
- 사전/비교 F2: 작은 비원형 붓 계층을 채택. 고립 반점/연쇄 방향성 부족은 미해결로 남긴다. 균일 노이즈나 플레인 코팅을 추가하지 않았다.
- 비교 F3: WarmShoulder의 연속 양부 색 계조를 채택. LightRange는 효과가 약해 기각.
- 비교 F4: 게인6은 암부 반점/밝은 림 부작용으로 기각.1.8 유지.
- 추가 SurfaceLight: GPT 실제 제작 및 시각 검사에서 딱딱한 띠/삼각 보간/구형 표면 읽힘이 재발했고 Gemini 최종 교차 평가를 받았다. 가시 알파 동일만으로 좋은 외곽이라고 판단하지 않았다.
- '광학 적분이 주원인'이라는 초기 Gemini 설명은 가설로 제한했다. SurfaceLight도 부드러워 단일 원인으로 입증되지 않았다.
- Full/Lite: 최종 평가에 따라 `{name}` 하나만 전달 파일에 보존한다. 작은 파일이 실시간 성능 향상을 증명하지 않는다.
- 측면 로브 반복은 밀도 문제. 이번 동일 밀도 대조에서 조명만으로 해결된 것으로 포장하지 않았다.

소스의 NumPy 정수가 .npy 헤더와 JSON에 표현돼 마지막 메타 기록이 실패했다. 배열 본문을 유지하고 헤더 정수를 표준화했으며 유한값과 shape를 확인했다. 수정 코드는 신규 베이크에서 표준 Python int를 사용한다. 긴 일괄 렌더는 MCP 통신 제한을 넘었지만 모든 PNG/JSON/체크포인트가 실제 완성된 것을 별도 확인했다. 실패한 통신만으로 렌더 성공을 추정하지 않았다.
'''.format(name=name)
    (ROOT / 'implementation_decisions.md').write_text(decisions, encoding='utf-8')
    replay = '''# 재현 및 평가 자료 계약

## 결과만 확인

`06_Final/C_PaintedVolume_R5.blend`와 `07_Data/C_FineOpacity.vdb`, `C_PaintLighting.vdb`의 상대 위치를 유지하고 Blender5.2에서 연다. F12가 최종 두 패스+컴포지터 렌더다. 선별 씬 하나에 볼륨 두 개, 가시 메시0개다.

## 제작 재현

`05_Source`는 이번에 실제 사용한 소스 복사본이다. 수작업 복원한 Cloud Paint 원본 소스가 아니다. 스크립트는 이 컴퓨터의 명시된 절대 경로를 사용하며 임의 컴퓨터에서 무설정 독립 재빌드를 보장하지 않는다.

1. 수치 계산은 `.utmp/cloud-trial/Scripts/python.exe`의 NumPy/SciPy/Pillow 환경이다. `prepare_c_highfields.py`가 원래 가이드/광역 필드와 PNG로 고해상도 및 작은 붓면 필드를 계산한다.
2. 원래 가이드/기본 필드는 `D:/AI/Codex/CloudMethodTournament_2026-11-07/08_Data`의 `guide.npz`, `mesh_attributes.npz`, `brush_field_R2.npz`, `sun_visibility_R2.npz`, `field_contract.json`, `density2_R2.npz/json`이다. 원래 R4와 `latched_fields.npz`는 `D:/AI/Codex/CloudC_DeferredPaint_2026-11-07`에 보존돼 있다.
3. Blender 실행은 모두 Blender MCP `execute_blender_code`에서 수행했다. `build_c_nov11.py`를 `exec(compile(...))`로 읽고 `baseline`, `pack_fields`, `build`, 각 후보 렌더를 순서대로 수행한다. 한 MCP 요청에 긴 전체 렌더를 몰지 말고 후보/시점을 나눠 호출한다.
4. `prepare_c_surface_proxy.py`와 `surface_trial`은 기각된 추가 대조다. `pack_lite`, `lite_trial('C_WarmShoulder')`는 경량화 대조다.
5. `validate_c_nov11.py`의 `density_audit`, `audit`는 실제 복셀 값 및 알파 검증이다. `finalize_c_nov11.py`의 `motion`, `save_asset`, `reopen_check`가 선별본과 검증 렌더를 생성한다.
6. `refine_c_nov11.py`의 사전/후보/최종 요청 JSON을 `review.py`로 동결하고 고정 Argon High 구독 CLI에서 평가했다. 인증/모델이 달라지면 중단하며 API 키로 대체하지 않는다. `review.accepted.json`만 계약을 통과한 시각 평가다.

## 자료 읽기

원본 PNG와 동결된 Gemini 패킷은 분석 근거다. GIF/연락 시트는 축소 보조 자료이며 정지 이미지 품질을 GPU시간·실시간TAA·날씨전환 안정성으로 해석하지 않는다. 이번에는 Unity/운해/날씨 코드를 변경하지 않아 해당 광역/GPU/날씨 검사를 실행한 것으로 주장하지 않는다.
'''
    (ROOT / 'REPLAY_KO.md').write_text(replay, encoding='utf-8')
    manifest = {}
    for path in [ROOT / '06_Final/C_PaintedVolume_R5.blend', ROOT / '07_Data/C_FineOpacity.vdb', ROOT / '07_Data/C_PaintLighting.vdb']:
        manifest[str(path.relative_to(ROOT))] = dict(bytes=path.stat().st_size, sha256=hashlib.sha256(path.read_bytes()).hexdigest())
    (ROOT / '04_Validation/delivery_manifest.json').write_text(json.dumps(manifest, indent=2))
    print('NOV11_REPORT_AND_COMPARISON_READY', name)


if __name__ == '__main__':
    package()
