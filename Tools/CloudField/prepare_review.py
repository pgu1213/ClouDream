"""Freeze the actual field Play images and request a subscription Argon High visual review."""

from pathlib import Path
import json
import sys

HERE = Path(__file__).resolve().parent
ROOT = Path('D:/AI/Codex/CloudFieldExplore_2026-11-11')
TRANSFER = Path('D:/AI/Codex/CloudUnityTransfer_2026-11-11')
sys.path.insert(0, str(HERE.parent / 'GeminiReview'))
import review


def prepare():
    """Use exact native frame evidence and distinct stationary/moving roles, without claiming temporal stability."""
    evidence = json.loads((ROOT / '02_Validation/input_probe.json').read_text())
    if not evidence['Complete'] or not evidence['InputSettingsRestored']:
        raise RuntimeError('Normal input test is incomplete')
    if evidence['Phases'][0]['MoveFrames'] < 10:
        raise RuntimeError('Input focus blocked movement; these are not valid moving captures')
    images = []
    for identifier in ['S02', 'M01', 'L02']:
        images.append(dict(id='Transferred-' + identifier,
            path=str(TRANSFER / '03_Captures' / ('Unity_' + identifier + '_Front_L0.png')),
            role='primary-user-reference', view='previously approved static single-cloud transfer, not a matched field camera'))
    for label in ['Overview_F1', 'Near_F2', 'Side_F3', 'W_default35', 'W_Shift140', 'RMB_look', 'Fast_1', 'Quality_3', 'Balanced_2']:
        images.append(dict(id=label, path=str(ROOT / '01_Captures' / (label + '.png')),
                           role='actual-normal-play-field', view=label))
    request = dict(revision='60-cloud-field-exploration-play-input-verified', project='D:/Dev/testCloud',
        scene='Assets/CloudVolumeField/Scenes/CloudFieldExplore.unity', shared_reference_ids=[], images=images,
        capture_conditions=dict(resolution='1280x820 ordinary GameView, screenshot coroutine WaitForEndOfFrame',
            render='60 actual 3D volume instances, shared S02/M01/L02 data; bounding-box culled GPU raymarch then back-to-front compositing. No cards.',
            quality='Balanced default .75 internal resolution /128 moving ray steps /256 still steps /32 still progressive samples. Fast .55/80/160/24; Quality1.0/256/480/64.',
            history='On camera movement, moment history is reset every frame; still frames accumulate raw moments before palette. No temporal reprojection.',
            light='Shared baked L0 with same WarmShoulder palette; no per-shape art override or mutual-cloud shadows.',
            input_evidence=evidence,
            scope='A navigable isolated cloud field, not ClouDream ocean/weather integration. Full-camera reference background, no opaque-depth composition.'),
        question='''한국어. 사용자는 이전 이식 구름을 여러개 실제 필드처럼 배치하고 Play에서 빠르게 이동해 보길 원한다. GPT가60개의실제3D볼륨과35m/s기본/140m/sShift/7m/sCtrl·마우스회전·휠속도·바로가기를구현했다.
        3개의Transferred참고는기존단일구름Unity출력이고나머지는실제다중필드Play프레임이다. 구도/카메라가다르므로픽셀매칭평가는하지말라.12장을모두직접읽고공통스타일·앞뒤가림·근접/측면의알파/붓면퇴행을평가하라.
        특히Near_F2의대형/중형이겹치는구간,Side_F3의상층/하층,이동중W/RMB에서심한줄무늬·사각경계·동일모양겹침·별도반점이새로생겼는지관측/가설분리.입자카드나2D이미지로오인하지말라.
        Fast와Balanced/Quality의의도된해상도차이를분리하고,사용자가탐색을시작해볼수있는지최대3개finding으로평가하라. 원본에있던구형로브,개별구름의붓면성격을새이식오류라고하지말라.
        시간적으로연속된고속영상은아니므로깜빡임/고스팅/시간안정성에최종통과판정을내리지말라.성능도이미지로추정금지.구름간상호그림자/임의광원/지형깊이통합은구현범위밖이다.시각결함이없으면새로운화풍수정작업을만들지말라.''')
    folder = ROOT / '03_Evaluation'
    folder.mkdir(parents=True, exist_ok=True)
    path = folder / 'request.json'
    path.write_text(json.dumps(request, ensure_ascii=False, indent=2), encoding='utf-8')
    packet = review.prepare(folder, path)
    (folder / 'packet.txt').write_text(str(packet), encoding='utf-8')
    print(packet)


if __name__ == '__main__':
    prepare()
