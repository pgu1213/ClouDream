"""Prepare visual-only Argon High evidence for the user's cotton-boundary priority."""

import json
import sys
from pathlib import Path
from PIL import Image

ROOT = Path('D:/AI/Codex/CloudCottonBoundary_2026-11-05')
PREVIOUS = Path('D:/AI/Codex/CloudPaint_ShaderStudy_2026-11-04')


def prepare_analysis():
    """Freeze the actual reference and failure images, emphasizing the new user priority."""
    for folder in ['01_Blender', '02_Renders', '03_Evaluation', '04_Validation', '05_Source', '06_Reference']:
        (ROOT / folder).mkdir(parents=True, exist_ok=True)
    images = []
    for name in ['H_StrokePaint_Front', 'H_StrokePaint_Close', 'H_StrokePaint_Side', 'G_FeatheredPaint_Close']:
        images.append({'id': name.replace('_', '-'), 'path': str(PREVIOUS / '02_Renders' / (name + '.png')),
                       'role': 'previous-baseline-or-rejected', 'view': name})
    reference = PREVIOUS / '03_Evaluation/packets/20261105-001321-699497-prepared/references/gif-frame-0046.png'
    image = Image.open(reference)
    width, height = image.size
    crop = image.crop((int(width * .12), int(height * .01), int(width * .56), int(height * .70)))
    path = ROOT / '06_Reference/Reference_edge_crop.png'
    crop.save(path)
    images.append({'id': 'reference-edge-crop', 'path': str(path), 'role': 'reference-crop',
                   'view': 'Unfiltered crop of GIF46. Approx normalized source rectangle [.12,.01,.44,.69], NOT a new reference.'})
    request = {
        'revision': 'cotton-boundary-analysis-before-implementation', 'project': str(ROOT),
        'shared_reference_ids': ['reference-gif-0', 'reference-gif-46'],
        'capture_conditions': {'mode': 'Reference and previous H/G stills only; no new candidate yet.',
            'priority': 'User explicitly prioritizes fuzzy cotton-like cloud boundary over sharp valleys or sphere silhouette hierarchy. Reject bush-like attached planes.',
            'previous': 'H opaque continuous hull; G H predecessor with narrow grazing transparency, rejected due internal double contours; R4 curved stamp coat and original V3 cards rejected as shells/bushes.'},
        'question': '한국어 시각 분석만 수행한다. 최신 사용자 우선순위: 메시 표면을 따라 잘린 듯한 테두리보다 특유의 솜털/붓끝 같은 구름 경계가 중요하다. 날카로운 골짜기/구형 로브 수정은 후순위이며 플레인을 많이 붙인 수풀 방식은 원하지 않는다. '
            '원본 GIF의 바깥 경계와 H의 차이를 세밀하게 분석하고, 불투명 본체+짧은 3D 밀도 경계 후보 또는 완전 볼륨 경계 후보를 GPT가 시험할 때의 시각 합격 조건을 정리하라. '
            '단순 블러/흰 후광/헤어/풀잎/톱니/지저분한 샘플 노이즈를 솜털로 오인하지 않도록 구분하라. GIF의 미세입자가 화면압축/낮은 렌더샘플인지 실제 의도한 경계 텍스처인지 불확실성을 명시하라. '
            'G가 실패한 내부 grazing 능선과 실제 하늘에 맞닿은 실루엣을 구분해라. 카메라 한 방향에서만 먹히는 컷아웃 대신 회전 시에도 일관된 부드러운 광학 두께 감소를 목표로 한다. '
            '아직 새로운 후보가 없으므로 새 결과의 합격 판정은 하지 말라. 최종 셰이더/기하 구조는 원본 소스 없이 확정할 수 없다. '
            'Gemini는 시각 분석/검증만 하며 코드와 구현 계획은 GPT가 만든다. 이미지 근거3~4개로 핵심을 집중해서 반환하고 새 사용자 지시를 생성하지 말라.',
        'images': images}
    target = ROOT / '03_Evaluation/analysis_request.json'
    target.write_text(json.dumps(request, ensure_ascii=False, indent=2), encoding='utf-8')
    print(target)


def prepare_candidate():
    """Provide real prototype comparisons with technical failures explicitly identified."""
    request = json.loads((ROOT / '03_Evaluation/analysis_request.json').read_text(encoding='utf-8'))
    request['revision'] = 'cotton-boundary-P6-native-volume-hybrid'
    images = []
    for name in ['H_Control_Front', 'H_Control_Edge', 'P3_LocalDensity_Edge', 'P6_Cotton_Front',
                 'P6_Cotton_Edge', 'P6_Cotton_Close', 'P6_Cotton_Side']:
        images.append({'id': name.replace('_', '-'), 'path': str(ROOT / '02_Renders' / (name + '.png')),
                       'role': 'candidate-or-control', 'view': name})
    for name in ['H_StrokePaint_Close', 'H_StrokePaint_Side']:
        images.append({'id': name.replace('_', '-'), 'path': str(PREVIOUS / '02_Renders' / (name + '.png')),
                       'role': 'baseline-H', 'view': name})
    images.append({'id': 'reference-edge-crop', 'path': str(ROOT / '06_Reference/Reference_edge_crop.png'),
                   'role': 'reference-crop', 'view': 'Same unfiltered GIF46 crop as analysis; source rectangle [.12,.01,.44,.69]'})
    request['images'] = images
    request['capture_conditions'] = {
        'engine': 'Blender5.2.3 EEVEE, Standard exposure0 gamma1, 128 samples, 1280x1024.',
        'volume_quality': '.02m native density voxels, 192 volume steps, tile2; no post blur or DOF.',
        'camera': 'Same front/close/side cameras as H. Edge: dir(0,-1,.18), target(-.7,0,8), ortho4.8. Front ortho14.2, close4.5.',
        'representation': 'Opaque H core inset .12m plus ACTUAL Volume datablock, native MeshToVolume from guide expanded .025m. RGB short turbulence .12m noise scale.09. Density gain12; clamped continuous noise30 squared; no cards/hair/plane instances/fullbody alpha.',
        'lighting': 'H retains art lighting. Volume has optical extinction and density-limited art emission .95, normalized local SDF gradient .58 and macro .42. Not physical SSS. Runtime actual grids density FLOAT and cotton_normal VECTOR_FLOAT verified.',
        'failed_control': 'P3 used overly broad .22m expansion and .11m inset, plus an accidental scalar normal grid from wrong enum, now corrected in P6; it is a rejected white-halo diagnostic, not an example of correct local-normal volume shading.',
        'frame_evidence': 'static frame1 only; no temporal pass claim'}
    request['question'] = ('한국어로 실제 시각 평가. 사용자 최우선 목표는 메시처럼 잘리는 외곽을 응집된 짧은 솜털/붓끝 군집으로 풀어주는 것이며 골짜기/구형 위계 수정은 후순위다. '
        '플레인/헤어/카드 코팅은 쓰지 않았다. P6의 실제3D 밀도 경계가 H 대비 개선되는지, 여전히 단순 블러/흰 후광/황색 때/모래노이즈인지 냉정하게 판단. '
        '특히 P6-Edge에서 원래 몸체의 날카로운 안쪽 외곽선이 별도로 남거나 경계가 두겹처럼 보이는지, Close/Side에서 내부 로브 능선이 G처럼 반투명 막으로 보이는지 구분하라. '
        'P3는 넓은 후광이 실패한 대조군이고 FLOAT normal-grid 기술 오류가 있어 올바른 볼륨방식 일반으로 해석하지 말라. '
        'P6가 원본의 곡면 붓터치/명부를 과하게 덮는지와 외곽 응집감의 개선을 함께 평가. GIF의 노이즈는 그대로복제하지 않는다는 기존 분석을 유지. '
        '최우선 개선2개와 검증조건으로 집중해 반환하라. 아직부족하면 needs_revision이며 무조건완성시키려하지말라. Gemini는 시각평가만, 실제 구현코드는 GPT가 한다. '
        '정지렌더로 시간안정성/게임성능/Unity준비 완료를 선언하지 말라.')
    target = ROOT / '03_Evaluation/P6_request.json'
    target.write_text(json.dumps(request, ensure_ascii=False, indent=2), encoding='utf-8')
    print(target)


def prepare_baked():
    """Evaluate the actual single-volume replacement after the hybrid's documented rejection."""
    request = json.loads((ROOT / '03_Evaluation/P6_request.json').read_text(encoding='utf-8'))
    request['revision'] = 'P8-single-baked-optical-volume-no-core'
    names = ['H_Control_Front', 'H_Control_Edge', 'P6_Cotton_Edge', 'P8_Baked_Front', 'P8_Baked_Edge',
             'P8_Baked_Close', 'P8_Baked_Side', 'P8_Baked_Back']
    request['images'] = [{'id': name.replace('_', '-'), 'path': str(ROOT / '02_Renders' / (name + '.png')),
                          'role': 'candidate-or-control', 'view': name} for name in names]
    request['images'].append({'id': 'reference-edge-crop', 'path': str(ROOT / '06_Reference/Reference_edge_crop.png'),
                              'role': 'reference-crop', 'view': 'Unfiltered original GIF46 edge crop'})
    request['capture_conditions'] = {
        'renderer': 'Blender5.2 EEVEE Standard exposure0 gamma1. 1280x1024, 128 AA samples, actual volume256steps (RNA hard maximum), tile2 with finite cloud depth range.',
        'cameras': 'Same exact front/edge/close/side/back registrations as H/P6.',
        'representation': 'Single actual baked density+linearRGB color OpenVDB. No rendered opaque mesh core, no outer overlay shell, no planes/hair, no post blur. Guide remains hidden.',
        'density': '.03m voxels; coherent continuous 3D quintic-interpolated value noise scales10/23/52 displaces signed boundary with strengths .16/.055/.016; smooth envelope fade .08m and density22 inside. Actual final density is in VDB.',
        'color': 'New baked art-light palette from sampled SDF-gradient/macro normals .58/.42, sky wrap, curvature-based cavity and quiet paint noise3.6*.06. Density extinction + proportional emission .98; not physical SSS. Dynamic relighting is not implemented.',
        'previous_P6': 'Rejected by Gemini for yellow halo/double outline, thin coating over H, and sharp core fragments. P8 removes core and layer architecture entirely.',
        'limits': 'Static frame1. Baked VDB, not a live deforming final shader; source guide retained and rebake required for edits. No runtime/game-performance claim.'}
    request['question'] = ('한국어로 실제 시각 평가. 사용자 우선순위는 구름 실루엣이 메시로 잘린 모양이 아니라 응집된 짧은 솜털/붓끝처럼 풀리는 것. '
        'P6가 후광/이중경계/코어파편/비닐막으로 실패해서 GPT가 P8 단일 밀도 볼륨으로 바꿨다. 실제 가시 코어/플레인/헤어는 없다. '
        'H/P6/P8/원본을 비교해 외곽에서 실제 솜뭉치 군집 요철과 광학 감쇠가 좋아졌는지, 아니면 톱니/복셀 계단/거친 모래 노이즈인지 냉정하게 판별하라. '
        'P8 Front/Edge/Close/Side/Back의 내부가 격자무늬나 암석·스펀지로 읽히는 부작용을 특히 확인하라. '
        '새 색조와 붓터치가 원본과 같은지 가정하지 말라. 기존 H보다 외곽 우선목표에서 나아졌는지, P6의 이중윤곽/파편이 실제로 사라졌는지 관측하라. '
        '최우선 수정2개만 제안하고 결과가 부족하면 needs_revision. P8을 후속 기준으로 추천할지 이유를 명시하라. '
        '정지 이미지로 회전중 깜빡임/게임준비/전체변형성능 통과를 선언하지 말고 Gemini는 시각평가만 한다.')
    target = ROOT / '03_Evaluation/P8_request.json'
    target.write_text(json.dumps(request, ensure_ascii=False, indent=2), encoding='utf-8')
    print(target)


def prepare_refined_baked():
    """Check the low-frequency tuft hierarchy and filtered color bake after P8's explicit rejection."""
    request = json.loads((ROOT / '03_Evaluation/P8_request.json').read_text(encoding='utf-8'))
    request['revision'] = 'P9-filtered-single-volume-cotton-boundary'
    names = ['H_Control_Front', 'H_Control_Edge', 'P8_Baked_Edge', 'P8_Baked_Close',
             'P9_Cotton_Front', 'P9_Cotton_Edge', 'P9_Cotton_Close', 'P9_Cotton_Side', 'P9_Cotton_Back']
    request['images'] = [{'id': name.replace('_', '-'), 'path': str(ROOT / '02_Renders' / (name + '.png')),
                          'role': 'candidate-or-control', 'view': name} for name in names]
    request['images'].append({'id': 'reference-edge-crop', 'path': str(ROOT / '06_Reference/Reference_edge_crop.png'),
                              'role': 'reference-crop', 'view': 'Same unfiltered GIF46 edge crop'})
    request['capture_conditions']['density'] = ('.022m final-density VDB voxels, core density30, fade .11m. Removed under-resolved noise23/52. '
        'Rotated continuous noise6/12; outward-biased medium tuft displacement .24*max(noise6-.36,0); small detail .025*(noise12-.5). '
        'Amplitude suppressed in concave and downward-facing zones. No rendered core, no overlay coat, no planes/hair, no post blur.')
    request['capture_conditions']['color'] = ('Color-only SDF prefilter: 2 separable 7-tap passes before gradients and curvature; local/macro normal .50/.50; '
        'cavity strength .025 floor .72 instead of .10 floor .45. These are 3D baked color-field filters, NOT image blur. Same cream/blue palette and proportional emission .98.')
    request['question'] = ('한국어 시각 평가. 사용자 최우선은 메시 절단면이나 수풀 플레인이 아닌 특유의 솜털 같은 구름 테두리다. '
        '이전 P8의 단일볼륨 구조는 이중윤곽/코어파편을 해결했지만 격자실금·계단·스펀지 내부 때문에 needs_revision이었다. GPT가 P9로 수정했다. '
        'P8 대비 P9에서 직교격자 균열·계단이 실제로 사라졌는지, 내부 스펀지화가 완화됐는지, H 대비 실루엣이 작은 응집된 솜뭉치와 광학감쇠로 풀리는지 실제이미지로 검증. '
        'P9가 단지 매끈한 블러/비누거품/뭉친 찰흙으로 대체된 것이라면 그 차이를 명확히 지적. 원본처럼 미세 솜털이 충분한지와 해상도/입자 불확실성도 구분하라. '
        'Front/Edge/Close/Side/Back에서 새 부작용과 크림색/청보라 명암 일관성을 평가하고 H/P8/P9 중 후속 Blender 기준 추천과 남은 차이를 솔직하게 밝혀라. '
        '정지 이미지로 시간안정성·동적변형·Unity준비·성능 완료를 선언하지 말고 코드작성은 GPT의 역할이다. 핵심 지적3개 내외로 집중하라.')
    target = ROOT / '03_Evaluation/P9_request.json'
    target.write_text(json.dumps(request, ensure_ascii=False, indent=2), encoding='utf-8')
    print(target)


def prepare_micro():
    """Ask for an independent check of resolved micro-clusters against equally sampled P9 controls."""
    request = json.loads((ROOT / '03_Evaluation/P9_request.json').read_text(encoding='utf-8'))
    request['revision'] = 'P10-resolved-smooth-micro-cotton-clusters'
    names = ['H_Control_Front', 'H_Control_Edge', 'P9_Control1024_Front', 'P9_Control1024_Edge', 'P9_Control1024_Close',
             'P10_Cotton_Front', 'P10_Cotton_Edge', 'P10_Cotton_Close', 'P10_Cotton_Side', 'P10_Cotton_Back']
    request['images'] = [{'id': name.replace('_', '-'), 'path': str(ROOT / '02_Renders' / (name + '.png')),
                          'role': 'candidate-or-control', 'view': name} for name in names]
    request['images'].append({'id': 'reference-edge-crop', 'path': str(ROOT / '06_Reference/Reference_edge_crop.png'),
                              'role': 'reference-crop', 'view': 'Same unfiltered original GIF46 crop'})
    request['capture_conditions']['renderer'] = 'P9 controls and P10: EEVEE Standard exposure0 gamma1, 1280x1024, 128 AA samples, actual volume256steps (RNA hard maximum), tile2, finite depth range. Historic Control1024 filenames describe the requested value; it was clamped to256. H controls are the original opaque rendering.'
    request['capture_conditions']['density'] = ('One actual baked density/color VDB, zero rendered meshes/planes/hair/coats/post blur. '
        'P10 .0165m voxels; smoothly summed compact radial puff kernels from27 jittered neighbors per sample; rotated .085m cells, .075m outward amplitude. '
        'Gentle noise6/18, no noise23/52. Fade .060m, density36. Concave/downward zones attenuate tufts without fully eliminating side detail.')
    request['capture_conditions']['color'] = ('Native linear color grid: filtered SDF normals at finer grid, local/macro .60/.40; cavity .05 floor .60 with negative-curvature spike clamp; '
        'positive cotton-cluster brush .09 only near terminator plus quiet broad paint. No added shader normal bump.')
    request['question'] = ('한국어 시각 평가. 최신 사용자 우선순위는 날카로운 골짜기나 구형 위계보다 메시 절단면이 아닌 특유의 솜털 테두리다. 플레인 수풀 방식은 배제돼 있다. '
        'P9의 격자 해결/이중윤곽 제거는 인정됐지만 미세 보풀이 없이 면도거품처럼 뭉개져 needs_revision이었다. '
        'GPT는 P10에 해상도로 분해 가능한 부드러운 3D 방사형 솜뭉치 커널을 조밀하게 겹쳤고 짧은 밀도 감쇠, 더 선명한 스칼라 붓결과 골짜기 대비를 적용했다. '
        'P9 Control1024와 P10은 같은 volume샘플수다. P10 Front/Edge/Close/Side/Back을 실제로보고 솜뭉치 위계가 생겼는지, 여전히 비누거품/단순블러인지, 격자·톱니·암석성·수풀/헤어가 재발했는지 평가. '
        'H/P9 대비 사용자의 외곽 우선 목표에서 실질적으로 개선됐는지와 후속 Blender 기준으로 채택 가능한지를 판정하되 원본 완성/게임 준비와 혼동하지 말라. '
        '측후면 기본 로브 반복은 관측하되 이번 우선목표인 경계와 구분해서 남은 차이로 보고하라. '
        '이전 답변의 원본 수cm 규모는 소스/실측이 없어 검증 불가이므로 물리 cm를 확정하지 말고 이미지 속 상대 크기와 시각 군집감을 기준으로 평가. '
        '정지 이미지로 시간안정성·실시간변형·성능을 통과하지 말고 핵심지적3개 내외로 집중. Gemini는 시각평가만 하고 GPT가 코드를 작성한다.')
    target = ROOT / '03_Evaluation/P10_request.json'
    target.write_text(json.dumps(request, ensure_ascii=False, indent=2), encoding='utf-8')
    print(target)


if __name__ == '__main__':
    if '--micro' in sys.argv:
        prepare_micro()
    elif '--refined' in sys.argv:
        prepare_refined_baked()
    elif '--baked' in sys.argv:
        prepare_baked()
    elif '--candidate' in sys.argv:
        prepare_candidate()
    else:
        prepare_analysis()
