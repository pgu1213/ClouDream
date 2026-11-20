"""Create explicit evidence requests and comparison boards for the fixed-shape study."""

import json
import sys
from pathlib import Path
from PIL import Image, ImageDraw

ROOT = Path('D:/AI/Codex/CloudPaint_ShaderStudy_2026-11-04')


def prepare():
    """Keep original renders primary and supply a labeled navigation board."""
    cases = ['A_Gray', 'B_R5Surface', 'C_PhysicalVolume', 'D_PaintedSurface']
    board = Image.new('RGB', (1280, 1120), '#161b25')
    draw = ImageDraw.Draw(board)
    images = []
    for column, case in enumerate(cases):
        for row, view in enumerate(['Front', 'Close']):
            path = ROOT / '02_Renders' / (case + '_' + view + '.png')
            image = Image.open(path).convert('RGB')
            image.thumbnail((320, 510))
            x = column * 320
            y = row * 550
            draw.text((x + 10, y + 12), case + ' / ' + view, fill='white')
            board.paste(image, (x, y + 40))
            images.append({'id': case.replace('_', '-') + '-' + view.lower(), 'path': str(path),
                           'role': 'candidate', 'view': view})
    path = ROOT / '02_Renders/Controlled_Comparison.png'
    board.save(path)
    images.append({'id': 'comparison-board', 'path': str(path), 'role': 'comparison', 'view': 'labeled overview'})
    request = {
        'revision': 'fixed-shape-shading-initial', 'project': str(ROOT),
        'scene': '01_Blender/Cloud_ShaderStudy.blend / CF_ShaderComparison',
        'shared_reference_ids': ['reference-gif-0', 'reference-gif-46'],
        'capture_conditions': {
            'camera': 'Same cameras per view. Front (0,-1,.18), target (0,0,4.2), ortho14.2. Close (-.5,-1,.25), target(.5,-.5,5.3), ortho4.5.',
            'lighting_and_exposure': 'Fixed key sun3 warm and fill .45 blue. Standard exposure0 gamma1. B/D use same preexisting art light direction and ignore actual scene sun shading.',
            'anti_aliasing': 'EEVEE 128 samples', 'resolution': '1280x1024 originals', 'render_scale': '100%',
            'brush': 'No cards or coating. A gray diffuse; B unmodified R5 opaque emission artlight; C volume-only physical scattering in identical mesh container; D B plus normal-only clustered warped dabs, bump .38 distance .045.',
            'depth_offset_meters': 'none', 'capture_mode': 'Blender MCP render PNG', 'frame_evidence': 'static frame1 only',
            'geometry': 'All A-D have identical positions and polygon indices SHA256 6402ce430eefb39dd44288ad041fcdcfe1354e6f38e52fe1a54dda59d6be48e1, 188496tris. No geometry additions.'
        },
        'question': '한국어 시각 평가. 사용자는 RealCloud의 형태 생성 기반과 CloudPaint의 별도 화풍 층 가설에 따라 R5 보강을 승인했다. 원본 소스 복원이 아닌 새 구현이다. A-D 같은 기하에서 어떤 층이 실제 GIF에 가까운지 평가하고 B 대비 D 변화의 장단점을 구체적으로 비교하라. C는 실제로 매우 어둡게 출력되어 기술적으로 미완성인 대조군이며 볼륨 일반의 한계로 확대 해석하지 말라. 별도 E 밀도장 후보는 렌더에 표시되지 않아 제출하지 않았고 채택 근거가 아니다. GPT가 다음에 구현할 효과 큰 2~3개 조정을 권고하되 메시 증식이나 큰 카드로 돌아가지 말라. B/D의 고주파 질감이 구름인가 암석/산호인가, 붓터치 크기/방향/외곽 풀림을 특히 평가. 렌더가 목표 미달이면 솔직히 needs_iteration. Gemini는 이미지 분석만, 계획과 코드는 GPT가 한다. Unity나 성능 완료를 선언하지 말라.',
        'images': images
    }
    path = ROOT / '03_Evaluation/initial_request.json'
    path.write_text(json.dumps(request, ensure_ascii=False, indent=2), encoding='utf-8')
    print(path)


def prepare_refined(stroke=False):
    """Request a fresh independent evaluation of the actual scalar and rim revisions."""
    request = json.loads((ROOT / '03_Evaluation/initial_request.json').read_text(encoding='utf-8'))
    request['revision'] = 'fixed-shape-scalar-paint-and-grazing-rim'
    request['images'] = []
    board = Image.new('RGB', (1536, 1350), '#161b25')
    draw = ImageDraw.Draw(board)
    cases = ['B_R5Surface', 'F_ScalarPaint', 'G_FeatheredPaint']
    if stroke:
        cases = ['B_R5Surface', 'F_ScalarPaint', 'H_StrokePaint']
    for column, case in enumerate(cases):
        for row, view in enumerate(['Front', 'Close', 'Side', 'Back']):
            path = ROOT / '02_Renders' / (case + '_' + view + '.png')
            request['images'].append({'id': case.replace('_', '-') + '-' + view.lower(), 'path': str(path),
                                      'role': 'candidate', 'view': view})
            image = Image.open(path).convert('RGB')
            image.thumbnail((512, 300))
            x = column * 512
            y = row * 335
            draw.text((x + 12, y + 10), case + ' / ' + view, fill='white')
            board.paste(image, (x, y + 30))
    board_name = 'ScalarPaint_Comparison.png'
    if stroke:
        board_name = 'StrokePaint_Comparison.png'
    path = ROOT / '02_Renders' / board_name
    board.save(path)
    request['images'].append({'id': 'refined-board', 'path': str(path), 'role': 'comparison', 'view': 'overview'})
    request['capture_conditions']['brush'] = 'B unchanged baseline; F normal/bump-free scalar paint only near terminator: coarse directional warped cells4.8 + fine noise34; macro normal mix .42; cavity slope .82 intercept .18. G identical F plus narrow rim at abs(N dot Incoming)<.30, squared falloff, fine noise, maximum transparent fraction <=.612. No new cards or positions.'
    request['question'] = ('한국어 시각 평가. 이전 A-D 평가에서 D의 거친 범프 암석화, B의 등방성 흐림, 포도송이 개별 캡, 딱딱한 외곽이 지적되었다. '
        'GPT가 D를 기각하고 B에서 새 F/G를 구현했다. B/F/G positions/indices SHA256은 동일하며 188496tris다. '
        '이전 평가의 낙관적 결론에 의존하지 말고 새 이미지들을 실제로 보라. B 대비 F의 명암 경계 브러시/큰 명암 위계가 개선인지 부작용인지 평가. '
        'G는 F에 외곽 grazing 투명도만 추가했다. 특히 Side/Back/Close에서 이중 윤곽, 구멍, 겹치는 얇은 껍질, 내부까지 꿰뚫림, 외곽 자글거림이 생기는지 F와 비교하고 F/G 중 안전한 채택안을 추천. '
        '기하 고정이므로 실루엣 자체 구조는 같고 새로운 기하 보강이라 주장하지 말라. 미세 핀치 구멍은 보류이며 현재 비교를 위해 기하를 유지했다. '
        'C/E 볼륨 실험은 기술적으로 미완성이고 이번에는 채택 대상이 아니다. 이 사실을 볼륨 일반의 한계로 확대하지 말라. '
        '완성/원본 동일/게임준비를 선언하지 말고 남은 구체적 한계를 밝히라. 코드는 GPT가 작성한다. 임의의 원본 shader/code 상속을 확정하지 말라.')
    request_name = 'refined_request.json'
    if stroke:
        request_name = 'stroke_request.json'
        request['revision'] = 'fixed-shape-positive-strokes-final-candidate'
        request['capture_conditions']['brush'] = ('B R5 baseline. F scalar paint prior candidate. H opaque, no added bump. '
            'H removes F subtractive Voronoi modulation from the active output and uses positive elongated Noise strokes (scale4.6, stretch1.7/1.3/.50), '
            'transition width .34, macro-facing stroke suppression, quiet crown noise .045, highlight ramp endpoint .99 instead of .86. All use identical geometry.')
        request['question'] = ('한국어 시각 재평가. 이전 평가에서 F는 범프 암석화 제거와 큰 명암 통합이 개선됐으나 원형 청보라 셀 반점, 단색 하이라이트, 측후면 지렁이 하이라이트가 지적됐다. '
            'G grazing 투명도는 내부 이중윤곽 때문에 GPT가 기각했다. 이번 H는 불투명/무범프 상태로 F의 셀 기반 색 경로를 제거하고 밝은 방향성 noise 스트로크 중첩으로 교체했다. '
            'B/F/H 원본 이미지를 실제로 확인해서 H의 얼룩/암석성/단색클램핑/측후면고립광 개선 여부와 부작용을 판단하고 B/F/H 중 최종 Blender 후속 연구 기준으로 가장 적절한 것을 추천. '
            'H에서 얼룩이 완전히 해결됐다고 가정하지 말라. 남은 실루엣 딱딱함과 기하핀치는 고정 기하이므로 남고, 원본과 동일하다는 주장도 금지한다. '
            '코드는 GPT가 작성했고 Gemini는 시각 분석만 한다. 게임준비/성능/시간안정성은 이번정지이미지로 통과하지 말라. '
            '이 요청은 이번 보강 작업의 최종 후보 평가다. 후속 기하 보강은 범위를 구분해서 제안하고 이번 범프/셀/투명도 검증 결과를 실제 이미지에 근거해 요약하라.')
    path = ROOT / '03_Evaluation' / request_name
    path.write_text(json.dumps(request, ensure_ascii=False, indent=2), encoding='utf-8')
    print(path)


if __name__ == '__main__':
    if '--stroke' in sys.argv:
        prepare_refined(stroke=True)
    elif '--refined' in sys.argv:
        prepare_refined()
    else:
        prepare()
