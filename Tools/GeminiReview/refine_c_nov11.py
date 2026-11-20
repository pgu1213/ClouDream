"""Prepare isolated November 11 experiments and registered Gemini review packets."""

from pathlib import Path
import json
import shutil
import sys

ROOT = Path('D:/AI/Codex/CloudC_Refinement_2026-11-11')
BASE = Path('D:/AI/Codex/CloudC_DeferredPaint_2026-11-07')


def prepare():
    """Preserve the selected R4 and ask for an evidence-based diagnosis before implementation."""
    for folder in ['01_Reference', '02_Renders', '03_Evaluation', '04_Validation',
                   '05_Source', '06_Final', '07_Data', '08_Record']:
        (ROOT / folder).mkdir(parents=True, exist_ok=True)
    for name in ['Reference_original.png', 'upper-emphasis.png', 'lower-emphasis.png']:
        source = BASE / '01_Reference' / name
        if source.exists():
            shutil.copy2(source, ROOT / '01_Reference' / name)
    for name in ['Brush_DryGouache.png', 'Brush_SoftScumble.png']:
        shutil.copy2(BASE / '07_Data' / name, ROOT / '07_Data' / name)
    request = json.loads((BASE / '03_Evaluation/request_final.json').read_text(encoding='utf-8'))
    request['revision'] = 'C-R4-remaining-issues-Nov11-preanalysis'
    request['project'] = str(ROOT)
    request['images'] = [item for item in request['images']
                         if item['id'].startswith('C-R4-') or item['role'] == 'primary-user-reference']
    request['question'] = '''한국어 사전 진단. 기존 R4의 남은 차이를 레퍼런스와 엄격하게 비교하라.
    GPT가 이번에 검토할 가설은 (1) .0495m 아트 법선/차폐 필드의 공간 해상도와 광학적분이 붓끝을 지운다,
    (2) 큰 붓면만 있고 작은 비원형 붓면 계층이 부족하다, (3) Sun2의 밝은 상단 톤 범위가 포화된다,
    (4) 측면 반복 로브는 조명만으로 해결되지 않는다.
    원래 .0165m 카메라 density/솜털 알파는 보존하고 조명 필드만 세분하는 대조군,
    같은 고해상도에 작은 실제 건필 PNG footprint 계층을 더하는 대조군을 우선 실험한다.
    관찰과 원인 가설을 구별하고 이 가설에 대한 반증/부작용도 제안하라. 코드 작성 금지.
    근접의 선명함, 큰 2D 명암 면, 외곽 공기감의 우선순위를 제안하라. 구도 복제나 완성 선언 금지.
    findings는 핵심 4개 이하. 세 태양은 이산 캐시이고 실시간/Unity 성능은 미검증이다.'''
    path = ROOT / '03_Evaluation/request_pre.json'
    path.write_text(json.dumps(request, ensure_ascii=False, indent=2), encoding='utf-8')
    import review
    packet = review.prepare(ROOT / '03_Evaluation', path)
    (ROOT / '03_Evaluation/pre_packet.txt').write_text(str(packet), encoding='utf-8')
    print(packet)


def comparison():
    """Submit raw matching captures rather than judging from a resized comparison board."""
    request = json.loads((ROOT / '03_Evaluation/request_pre.json').read_text(encoding='utf-8'))
    images = [item for item in request['images'] if item['role'] == 'primary-user-reference']
    for view in ['Front', 'Close', 'Edge', 'Side']:
        images.append(dict(id='R4-' + view, role='preserved-control', view=view,
                           path=str(BASE / '02_Renders/R4' / ('C_PaintedPlanes_' + view + '_L0.png'))))
    images.append(dict(id='R4-Sun2', role='preserved-control', view='FrontSun2',
                       path=str(BASE / '02_Renders/Lighting/C_PaintedPlanes_Front_L2.png')))
    for mode, views in [('C_High', ['Close', 'Edge']),
                        ('C_Nested', ['Front', 'Close', 'Edge', 'Side']),
                        ('C_LightRange', ['Front', 'Close']),
                        ('C_WarmShoulder', ['Front', 'Close']),
                        ('C_Shallow', ['Close', 'Edge'])]:
        for view in views:
            images.append(dict(id=mode + '-' + view, role='actual-controlled-trial', view=view,
                               path=str(ROOT / '02_Renders/Trials' / (mode + '_' + view + '_L0.png'))))
        images.append(dict(id=mode + '-Sun2', role='actual-frontal-light-trial', view='FrontSun2',
                           path=str(ROOT / '02_Renders/Trials' / (mode + '_Front_L2.png'))))
    request['images'] = images
    request['revision'] = 'C-Nov11-controlled-highresolution-nested-and-lighting-comparison'
    request['capture_conditions'] = dict(
        renderer='Blender5.2 EEVEE, Standard exposure0, 1280x1024, TAA128, volume256, tile2, depth16..38m',
        views='Exact same registered Front/Close/Edge/Side orthographic cameras and Sun0/Sun2 directions as R4',
        fine_density='Original .0165m file and fine moment shader unchanged in every trial; zero meshes/cards',
        proxy_density='Exact original broad density; 1.8 extinction/emission gain retained',
        high='C_High: same867 anchors seed7217, samePNG sameoverpaint, sample .02475m rather than .0495m',
        nested='C_Nested: High plus1733 smaller anisotropic PNG normal/visibility strokes, width .105..22m, strength.72, tilt.38',
        lighting='C_LightRange: Nested plus directional mapping .63*NdotL+.37 rather than .5*NdotL+.5',
        warm='C_WarmShoulder: Nested plus continuous warm highlight palette shoulder, unchanged directional mapping',
        shallow='C_Shallow: Nested plus proxy extinction/emission gain6 rather than1.8, tests reduced depth averaging only',
        invariant='Fresh R4 control Front/Close is pixel-identical to previous delivery',
        scope='Independent Blender prototype. No Unity changes. 3 discrete baked visibility directions only.',
        prior_advice='Accepted Nov11 preanalysis prioritized airy boundary >= large2D light groups > close sharpness. Side lobe repetition is independent density issue.')
    request['question'] = '''한국어. 모든 제출 원본 이미지를 실제 열어 비교하라. 사전 분석 후 GPT가 해상도/소형붓계층/조명/팔레트를 분리한 실제 대조군을 제작했다.
    1) C_High vs R4: 해상도만 올린 차이가 실제 보이는가? .0495m가 주원인이라는 가설이 지지되는가, 아니면 여전히 광학 평균화가 우세한가?
    2) C_Nested vs C_High/R4: 소형 비원형 면이 생겼나, 구슬점묘/스티커/파편화/회색얼룩으로 퇴행했나?
    3) C_LightRange와 C_WarmShoulder 중 정면광 밝은면 단조로움을 줄이는 데 효과가 있고 Sun0의 큰명암면/솜털외곽을 덜 훼손한 쪽은?
    4) C_Shallow는 Nested의 조명 프록시 소멸/방출만1.8에서6으로 높인 깊이 평균화 대조군이다. 붓경계 개선/불연속/각진점토/후광을 구분하라.
    R4/High/Nested/LightRange/WarmShoulder/Shallow 중 현재 단일 상대최선 하나를 summary에서 정확한 이름으로 선별. 차이가 작으면 작다고 하라.
    형상/가시밀도는 고정했으므로 Side 로브 반복 해결로 주장 금지. 코드 작성 금지. 확인 못한 실시간 안정성/성능/게임 준비 합격 금지.
    findings 핵심4개 이하, 후속 개선은 최선에 남은 가장 큰 차이 하나만 구체적으로 제안. 레퍼런스 구도 복제가 목적이 아니다.'''
    path = ROOT / '03_Evaluation/request_comparison.json'
    path.write_text(json.dumps(request, ensure_ascii=False, indent=2), encoding='utf-8')
    import review
    packet = review.prepare(ROOT / '03_Evaluation', path)
    (ROOT / '03_Evaluation/comparison_packet.txt').write_text(str(packet), encoding='utf-8')
    print(packet)


def final_comparison():
    """Check the lower-cost cache and the independent no-depth-averaging lighting surface."""
    request = json.loads((ROOT / '03_Evaluation/request_pre.json').read_text(encoding='utf-8'))
    images = [item for item in request['images'] if item['id'] == 'Reference-original']
    for mode, folder in [('C_WarmShoulder', 'Trials'), ('C_Lite', 'Lite'), ('C_SurfaceLight', 'Surface')]:
        for view in ['Front', 'Close', 'Edge']:
            images.append(dict(id=mode + '-' + view, role='actual-final-cost-and-method-control', view=view,
                               path=str(ROOT / '02_Renders' / folder / (mode + '_' + view + '_L0.png'))))
        images.append(dict(id=mode + '-Sun2', role='actual-frontal-light-control', view='FrontSun2',
                           path=str(ROOT / '02_Renders' / folder / (mode + '_Front_L2.png'))))
    request['images'] = images
    request['revision'] = 'C-Nov11-final-full-versus-lite-and-surface-lighting'
    request['capture_conditions'] = dict(
        matched='Same1280x1024 EEVEETAA128 volume256 tile2, registered cameras/Sun0/2/Standard exposure0',
        full='C_WarmShoulder: nested 867large+1733small PNG art fields .02475m, warm highlight shoulder, proxy gain1.8',
        lite='Exact same shader and density; only nested N/V fields 2x2x2 filtered back to .0495m. Cache173846319 ->58378619 bytes.',
        surface='C_SurfaceLight: old Nested palette (not new WarmShoulder), same nested field sampled on94250-vertex/188496-triangle closed original guide. Emission-only opaque mesh computes lighting moments instead of proxy volume. FineOpacity remains original density. No planes/cards.',
        confounds='Surface differs from WarmShoulder in palette, sample locus, geometric interpolation and depth averaging. Not an isolated proof of optical integration as primary cause.',
        preservation='Measured exact original proxy density all-voxel hash; Nested FineOpacity Edge alpha pixel-identical to R4 (mean/max0). Others share identical fine shader/cache, pending final audit.',
        limits='Smaller cache file is not measured GPU runtime improvement. Only discrete lighting caches; no real-time/Unity claim.')
    request['question'] = '''한국어 최종 선별. 앞선25장 비교에서 Gemini가 C_WarmShoulder를 상대최선으로 선정했다.
    1) Full vs Lite를 실제 근접/외곽/Sun2로 비교하라. 조명 캐시가약66%작은Lite의 품질손실이 육안상 명확한가? 명확하면Full을유지하고, 거의동등하면Lite를최종후보로추천하라. 용량을GPU성능으로일반화금지.
    2) SurfaceLight는 별도 메시가 최종alpha를담당하지않고명암만제공하는추가실험이다. 실제 딱딱한밝은띠/삼각패치/이중경계/구형표면이재발했는지관찰하라. 광학평균화를제거해도부드러운붓면이남으므로 앞선평가의'광학적분이주원인'단정은검증되지않았다. 현재증거로말할수있는원인한계를분명히하라.
    최종후보한개를Full=C_WarmShoulder/Lite=C_Lite/SurfaceLight 중선별하고, 채택불가후보는기각사유를요약. 사용자승인/목표완성/원본복원/게임준비결론은금지.
    남은차이2개만집중. findings3개이하.'''
    path = ROOT / '03_Evaluation/request_final.json'
    path.write_text(json.dumps(request, ensure_ascii=False, indent=2), encoding='utf-8')
    import review
    packet = review.prepare(ROOT / '03_Evaluation', path)
    (ROOT / '03_Evaluation/final_packet.txt').write_text(str(packet), encoding='utf-8')
    print(packet)


if __name__ == '__main__':
    if len(sys.argv) > 1 and sys.argv[1] == 'comparison':
        comparison()
    elif len(sys.argv) > 1 and sys.argv[1] == 'final':
        final_comparison()
    else:
        prepare()
