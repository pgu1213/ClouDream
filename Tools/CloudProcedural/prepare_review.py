"""Freeze actual procedural Play captures for subscription Argon High visual review."""

from pathlib import Path
import json
import sys

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / 'GeminiReview'))
import review

ROOT = Path('D:/AI/Codex/CloudProceduralWorld_2026-11-11')
RESEARCH = Path('D:/AI/Codex/CloudSceneResearch_2026-11-11')


def prepare(round_name):
    """Keep implementation facts separate from images and avoid treating a visual review as a performance pass."""
    images = []
    for game, number in [('Sky', 5), ('LostSkies', 2)]:
        images.append(dict(id=game, path=str(RESEARCH / f'01_References/{game}/Screenshot_{number:02d}.jpg'),
            role='spatial-reference-only', view='Official developer-supplied Steam screenshot; no exact shader inference'))
    images.append(dict(id='Previous60', path=str(RESEARCH / '01_References/CurrentField/Overview_Final.png'),
        role='previous-field', view='Previous 60 independent 4-34m cloud field; camera extent differs'))
    names = ['R2_Default_Overview', 'R2_Default_Side']
    if round_name == 'Final':
        names = ['Final_Seed1184_Overview', 'Final_Seed1184_Side', 'Final_Seed1184_Top',
                 'Final_Seed1185_Overview', 'Final_Seed1186_Overview', 'Control_Size045', 'Final_Near']
    for name in names:
        images.append(dict(id=name, path=str(ROOT / '01_Captures' / (name + '.png')),
            role='actual-unity-play', view='Normal HDRP Play end-of-frame screenshot; matching JSON frame evidence beside PNG'))
    question = '''한국어. 사용자의 최신 요청은 이전 Sky/LostSkies 조사에서 일반화할 수 있는 분포·질량·스케일 원리를 실제 절차 생성에 도입하는 것이다. 수동 구름 위치나 특정 레퍼런스의 특별한 아치/창문/연출된 통로/영웅봉우리를 따라 만들지 않는다. 특히 기존 구름이 작아서 빈 공간이 많은 문제를 별도 검토한다. 기존 붓터치/솜털 화풍을 유지한다.
    현재 프로토타입은 2.4km 유한 영역의 seed+256² 선형RGB분포도 기반이다. R피복,G상층발달,B국소크기. 기본207개 구성 덩어리,46상층. 기존 3개의 실제3D데이터를 공유하며 수백m로 키우고 겹친 밀도를 단일 월드레이로 적분한다. 카메라 좌표/수동 특수형태 없이 jittered cells에서 생성한다. 그룹 방향차폐 캐시와 거리대기원근을 추가했다. 원본 S02/M01/L02만 반복하므로 실루엣 반복이 남을 수 있다. 기존 baked sun 때문에 무작위yaw는 사용하지 않았다. 소스밀도/스타일은 고정이며 이동시간 재투영은 아직 없다.
    모든 이미지를 직접 열고 1)단순한 수 증가보다 질량/연결/각크기 문제가 개선됐는지 2)바닥판/반복 눈사람/덩어리 교차의 시각적 실패 3)정지 화풍과 근접질감의 남은 차이를 관측/가설/제안으로 분리하라. 화면점유율의 보편 목표를 만들지 말고 특별 연출 재현을 권하지 말라. Gemini는 시각평가만, 계획/코드/에셋은 GPT가 담당한다. 이번 이미지는 코드 결정과 무관한 시각 근거다. 성능/절차성/안정성 통과를 정지사진으로 판정하지 말라. findings최대4개.''' 
    if round_name == 'Final':
        question = question.replace('기본207개 구성 덩어리,46상층', '기본188개 구성 덩어리,59상층 구성 로브')
        question += '''\n최종 후보는 seed 기반의 연속 좌표변형과 비등방 크기를 더해 원본 반복을 줄였다. 변형 노멀은 Jacobian으로 보정하고 그룹 차폐를 다시 생성한다. 원본 내부 4방향 visibility는 여전히 베이크 근사다. 이전 R2보다 완전 새 구름 원리를 만들었다고 하지 말라. Size045와 Seed1184Overview는 같은 중심/시드/개수/카메라/피복에서 크기만 .45와1로 다르다. Seed1185,1186도 동일 기본카메라이며 예쁜 장면 선택을 하지 않았다. 상층비율/빈공간이 자연스럽게 달라져도 같은 품질과 운해의 연속성을 유지하는지, 규모 확대만으로 모든 시각 문제가 해결됐다는 과장이 있는지 엄격하게 판단하라. 필요한 보완 우선순위와 실제 플레이로만 판단할 항목을 구분하라.'''
    folder = ROOT / '03_Gemini' / round_name
    folder.mkdir(parents=True, exist_ok=True)
    request = dict(revision='Procedural-world-' + round_name, project='D:/Dev/testCloud',
        scene='Assets/CloudProceduralWorld/Scenes/CloudDistributionExplore.unity', shared_reference_ids=['reference-gif-0'],
        capture_conditions=dict(camera='Perspective65; final seed/size comparisons same home pose; side/top derived bounds',
            lighting='shared L0 fixed baked sun and common WarmShoulder palette; exposure/post off',
            anti_aliasing='None; raw optical moment accumulation 32 still samples', resolution='1280x820 GameView',
            render_scale='.75 Balanced', brush='DryGouache world micro overlay13m plus scaled original style fields',
            depth_offset_meters='No cards/PDO; actual3D ray density', capture_mode='Normal Play EndOfFrame',
            frame_evidence='Adjacent capture JSON; not GPU timing proof'), question=question, images=images)
    path = folder / 'request.json'
    path.write_text(json.dumps(request, ensure_ascii=False, indent=2), encoding='utf-8')
    packet = review.prepare(folder, path)
    (folder / 'packet.txt').write_text(str(packet), encoding='utf-8')
    print(packet)


if __name__ == '__main__':
    prepare(sys.argv[1])
