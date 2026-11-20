"""Resolve ambiguous node connections and synthesize the complete video/P10 comparison."""

import json
from pathlib import Path
from PIL import Image
import review

ROOT = Path('D:/AI/Codex/CloudVideo_76auVTgiiaw_2026-11-05')
P10 = Path('D:/AI/Codex/CloudCottonBoundary_2026-11-05')


def prepare():
    """Provide exact transition frames plus code-checked corrections to earlier visual hypotheses."""
    source_index = json.loads((ROOT / '02_AllFrames/index.json').read_text(encoding='utf-8'))
    plans = json.loads((ROOT / '04_Evaluation/analysis_plan.json').read_text(encoding='utf-8'))
    previous = []
    all_read_boards = set()
    runs = list((ROOT / '04_Evaluation/runs').glob('*-visual-review'))
    for plan in plans:
        expected_names = {Path(path).stem for path in plan['board_paths']}
        matched = None
        for run in runs:
            submitted = json.loads((run / 'submitted.json').read_text(encoding='utf-8'))
            prompt = (run / 'prompt.txt').read_text(encoding='utf-8')
            if str(Path(plan['packet']).name) in prompt:
                matched = run
                break
        if matched is None:
            # The submitted packet path is also retained in invocation/audit metadata; use selected image IDs as a definitive fallback.
            expected_first = int(Path(plan['board_paths'][0]).stem.split('_')[-1])
            wanted = f'allframes-{expected_first:03d}'
            for run in runs:
                data = json.loads((run / 'review.accepted.json').read_text(encoding='utf-8'))
                if wanted in {item['image_id'] for item in data['seen_images']}:
                    matched = run
                    break
        assert matched
        data = json.loads((matched / 'review.accepted.json').read_text(encoding='utf-8'))
        audit = json.loads((matched / 'event_audit.json').read_text(encoding='utf-8'))
        assert audit['runtime_model'] == 'gemini-4-argon-high'
        assert audit['all_selected_images_read'] and audit['only_read_or_completion_tools_observed']
        assert not data['missing_image_ids']
        previous.append({'part': plan['part'], 'run': str(matched), 'frame_range': [plan['first_frame'], plan['last_frame']],
                         'summary': data['summary'], 'findings': data['findings'], 'segments': data.get('temporal_segments', [])})
        all_read_boards.update(plan['board_paths'])
    assert len(all_read_boards) == 62
    (ROOT / '04_Evaluation/section_analyses.json').write_text(json.dumps(previous, ensure_ascii=False, indent=2), encoding='utf-8')
    times = [27.1, 27.3, 27.5, 31.1667, 31.2, 31.6, 33.4, 34.6, 35.2667, 35.5, 37.0, 40.3, 43.2, 45.5]
    images = []
    records = []
    folder = ROOT / '03_Boards/detail_followup'
    folder.mkdir(exist_ok=True)
    for time in times:
        frame = min(source_index['frames'], key=lambda item: abs(item['pts_seconds'] - time))
        with Image.open(frame['path']) as image:
            crop = image.crop((0, 500, image.width, image.height))
            crop = crop.resize((crop.width * 2, crop.height * 2), Image.Resampling.NEAREST)
            path = folder / f"node_F{frame['frame_number']:04d}.png"
            crop.save(path)
        images.append({'id': f"detail-F{frame['frame_number']:04d}", 'path': str(path), 'role': 'specific-node-connection-evidence',
                       'view': f"F{frame['frame_number']} / {frame['pts_seconds']:.4f}s. Original x0..608,y500..1080, nearest2x, no extra information."})
        records.append({'frame': frame['frame_number'], 'seconds': frame['pts_seconds'], 'source': frame['path'], 'crop': str(path)})
    for number in [936, 937]:
        frame = source_index['frames'][number - 1]
        with Image.open(frame['path']) as image:
            crop = image.crop((0, 0, image.width, 500))
            path = folder / f'viewport_F{number:04d}.png'
            crop.save(path)
        images.append({'id': f'viewport-F{number}', 'path': str(path), 'role': 'normal-edit-transition',
                       'view': f"Native upper viewport F{number}, {frame['pts_seconds']:.4f}s; consecutive frames, not a synthetic before/after."})
    for name in ['Final_Cotton_Front', 'Final_Cotton_Edge', 'Final_Cotton_Close']:
        images.append({'id': 'P10-' + name, 'path': str(P10 / '02_Renders' / (name + '.png')),
                       'role': 'existing-P10', 'view': name})
    facts = json.loads((ROOT / '04_Evaluation/P10_fact_check.json').read_text(encoding='utf-8'))
    facts['palette'] = 'P10 ALREADY has a three-stop palette at scalar .08/.54/.89 with smoothstep interpolation, not just a plain linear RGB gradient. Linear RGB describes storage color space, not absence of tone mapping.'
    facts['join_geometry'] = 'Join Geometry is not a boolean/voxel union and does not prove connected/watertight mesh; call it concatenation/combination unless actual remesh/boolean is visible.'
    facts['surface_elements'] = 'Do not claim the crescent elements are watertight solids. Curved/3D mesh patches versus closed solids needs visible topology; original .blend is unavailable.'
    facts['uncertainties'] = 'Video renderer/version, full off-screen output nodes, exact attribute strings and all final stop values may be unreadable. Day/night intro transitions are cuts, not a continuous light sweep.'
    request = {
        'revision': '76auVTgiiaw-final-technique-and-P10-comparison', 'project': 'Analysis only; do not edit assets',
        'shared_reference_ids': [],
        'capture_conditions': {'coverage': '4 verified sections collectively read all62 boards with all1474 native frames at thumbnail scale. Important node stages read as native crops. Current19images resolve specific ambiguities.',
            'limit': '608x1080 source video; upscaling does not restore missing pixels. P10 different camera/exposure/background, qualitative comparison only.'},
        'prior_visual_analyses': previous, 'GPT_verified_code_facts_and_corrections': facts,
        'question': '''한국어 종합 시각 분석. 전체1474프레임은 앞선4구간에서 전 프레임 보드62장으로 검토했고, 지금은 중요 노드 연결을 원본픽셀로 추가 확인하는 단계다. GPT의 code-facts 교정은 실제 P10 코드 근거이므로 기존 시각 가설보다 우선한다.
1) 가장 중요한 전환: 31.1667s/F936 ->31.2000s/F937 전후에 실제 어떤 노드/법선 입력이 바뀌고 표면/실루엣이 어떻게 달라지는지 확인. Set Mesh Normal 앞의 원래 Normal/Blur Attribute/Mix 체인 중 읽히는 것만 기록하라. 보이지 않는 반복횟수/도메인은 추정하지 말라.
2) F1003/F1039/F1059/F1066에서 sun ObjectInfo Rotation -> RotateVector, StoreNamedAttribute, shader Attribute DotProduct 연결과 LightPath의 정확한 출력소켓/TransparentBSDF/MixShader 입력순서를 읽히는 범위에서 재검증. IsCameraRay와 IsShadowRay를 혼용하지 말라. Transparent 노드가 있다는 이유로 카메라에서 알파솜털/볼륨이라고 하지 말라. 최종 화면밖 출력이나 렌더러별 지원은 한계로 남긴다.
3) 최종 ColorRamp는 Linear 보간의 좁은3~4스톱인지 Constant 양자화인지 실제 UI로 구분. 37초 무렵 중간값과46초 최종값을 혼동하지 말라. P10에도 이미3스톱 smoothstep 팔레트가 있다. 따라서 차이를 '영상은ramp/우리는ramp없음'이나 '물리조명/발광'으로 단순화하지 말라.
4) P10 local normal은 미세커널변위 전 가이드SDF에서 계산되며 microcluster 자체의 법선이 아니다. 원형 점묘 원인을 노멀 하나로 단정하지 말고, 명암경계 clusters*.09 색변조 및 실제밀도형상/광학합성 영향과 구분하라.
확실히 보인 전체 제작 순서를 temporal_segments(약8~12단계)로 통합하고, 조명/표면/테두리/동적 편집에서 영상 대P10의 핵심차이를 findings4~6개로 정리. 영상의 초승달이 평면카드인지 곡면패치인지 닫힌3D솔리드인지는 확인범위를 명시한다.
사용자는 분석과 비교만 요청했으므로 새 에셋 합격/개조를 진행하지 않는다. 최종요약에는 확인사실·합리적추정·판독불가를 분리하고, P10에 실제로 가져올 원리 우선순위2~3개만 제시한다. 모든추가이미지를 실제열고 각설명은짧게.''' ,
        'images': images}
    request_path = ROOT / '04_Evaluation/request_synthesis.json'
    request_path.write_text(json.dumps(request, ensure_ascii=False, indent=2), encoding='utf-8')
    (ROOT / '04_Evaluation/followup_frame_index.json').write_text(json.dumps(records, ensure_ascii=False, indent=2), encoding='utf-8')
    packet = review.prepare(ROOT / '04_Evaluation', request_path)
    print(packet)


if __name__ == '__main__':
    prepare()
