"""Provide actual sky-environment evidence to the locked subscription Argon High reviewer."""

from pathlib import Path
import json
import sys

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE.parent / 'GeminiReview'))
import review

ROOT = Path('D:/AI/Codex/CloudSkyEnvironment_2026-11-12')


def prepare(stage):
    """Declare what images can prove, while leaving renderer changes and performance judgments to GPT and measurements."""
    images = [dict(id='PreviousField', path='D:/AI/Codex/CloudProceduralWorld_2026-11-11/01_Captures/Final_Seed1184_Overview.png',
        role='previous-finite-island', view='Earlier 2.4km finite cloud field, not current environment')]
    names = ['Initial_Forward', 'Initial_Above']
    if stage == 'Final':
        names = ['Sky_Forward', 'Sky_Reverse', 'Sky_Left', 'Sky_Right', 'Sky_Above', 'Sky_Inside', 'Sky_FarRegion',
                 'Compare_Full', 'Compare_Half', 'Compare_Quarter']
    if stage == 'Interior':
        names = ['Sky_Inside', 'Sky_Forward', 'Compare_Half']
        images.append(dict(id='Before_Inside',
            path=str(ROOT / '03_Gemini/Final/packets/20261112-115548-618764-prepared/captures/Sky_Inside.png'),
            role='before-interior-flat', view='Immutable previous packet: originally uniform interior, same saved camera'))
    for name in names:
        images.append(dict(id=name, path=str(ROOT / '01_Captures' / (name + '.png')),
            role='actual-sky-play', view='Actual HDRP Play end-of-frame screenshot; adjacent JSON proves frame/pose'))
    for game, number in [('Sky', 5), ('LostSkies', 2)]:
        images.append(dict(id=game, path=f'D:/AI/Codex/CloudSceneResearch_2026-11-11/01_References/{game}/Screenshot_{number:02d}.jpg',
            role='spatial-reference', view='Official developer-supplied Steam screenshot; renderer internals unknown'))
    question = '''한국어. 최신 사용자 요청: 이전 결과가 단순 장면 재현처럼 느껴지므로 이번에는 하늘 환경 자체를 구현하고 정말 거대한 구름 사이/내부를 지나가는 체험을 원한다. 환경을 먼저 구축하고 최적화 측정 및 추가 가능성을 GPT가 보고해야 한다. 수동 구름 좌표/레퍼런스 아치·특수 통로 복제는 여전히 금지한다.
    현재 GPT 구현은 월드 셀 해시+세계 좌표 연속 분포도에서 수km 폭/수km 높이 덩어리를 생성한다. 카메라는72km 상주 작업영역만 선택하며 구름 좌표와 형태는 세계 위치/시드에 고정된다.4.5km 정렬 영역 이동과28km 레이 한계의 가드밴드가 있다. 구름 바닥/상층 발달/희박한 고층 구름이 전방뿐 아니라 사방에 존재한다. 실제3D 밀도·노멀/차폐 3종 공유, 카드/완성 구름이미지 빌보드는 아니다. 기존 고정4방향 자기차폐 근사와 큰 붓결/둥근 실루엣의 한계는 남는다.72km 전체를 무한 정밀도로 동시에 렌더링하거나 행성 대기를 물리적으로 완성한 것은 아니다.
    사용자가 원하는 '거대한 구름을 통과하는 하늘 공간'으로 읽히는지 엄격히 관측하라. 한 전경의 풍성함만으로 통과시키지 말고, 상하/앞뒤·원경·개방영역·내부·멀리 이동한 구역의 일관성을 판단하라. 절차성/스트리밍 안정성/실제 길이/GPU 시간/메모리는 사진으로 검증할 수 없다. 스틸만으로 이동 안정성을 합격시키지 않는다. 제안은 시각 목표만, 코드·실행 명령은 주지 않는다. findings 최대4개. 공통레퍼런스는 화풍 방향이지 해당 구도 복제가 목적은 아니다.'''
    if stage == 'Final':
        question += '''\nCompare_Full/Half/Quarter는 같은 고정 근접카메라/시드/광원/0.75렌더해상도/48정지샘플에서 소스3D텍스처 각 축 원본/절반/1/4을 비교한다. Half는 추가로 노멀을 선형RGBA8로인코드후복호화하고4방향차폐도RGBA8로패킹했다. 밀도는RHalf다. Half/Quarter에서 얇은 솜털/윤곽·명암이 어떻게 손실되는지 원본과 비교해 채택 가능한지 판단하라. RAM/GPU비용은 GPT가 별도측정하므로 절감수치를추정하지말라. 상층납작한막대는제거하고희박한고층덩어리로바꿨다. 월드18m/4m밀도부풀음과해석적노멀보정을추가했지만원본3종의거대둥근실루엣한계는남는다. 사용자에게완전한원본CloudPaint화풍이나모든하드웨어성능을보장하는판정은금지한다.'''
    if stage == 'Interior':
        question += '''\n이번은이전최종평가의P1내부단색문제보완확인이다. Before_Inside는직전평가고정복사본이며Sky_Inside는같은위치/방향의수정후다. 새알고리즘은화면그라데이션덮기가아니라카메라의실제월드밀도로코어블렌드를결정하고같은3D밀도장에서최대96스텝안개광학적분을수행한다. 광학밀도를상한.003/m로매핑하고월드공간밀도변동,태양방향HG형전방산란,다중산란근사광을사용한다. 완전물리다중산란은아니다. 표면용미세/광역붓면렌더러는밖에서유지한다. 단색에서방향/밀도농담이생겼는지,외부붓면을해쳤는지관측하라. 깊은구름내부에서모든외곽이사라지는현상자체를무조건오류로취급하지말고, 완전균일단색/무늬변화/깊이감의차이를구분하라. 이전의상층모듈반복P1은해결선언하지말라. findings최대2개,성능/연속이동합격은사진으로선언하지말라.'''
    folder = ROOT / '03_Gemini' / stage
    folder.mkdir(parents=True, exist_ok=True)
    request = dict(revision='Sky-environment-' + stage, project='D:/Dev/testCloud',
        scene='Assets/CloudSkyEnvironment/Scenes/CloudSkyFlight.unity', shared_reference_ids=['reference-gif-0'],
        capture_conditions=dict(camera='Perspective70; views/poses in capture evidence',
            lighting='Source L0 fixed baked sun + rebuilt broad world occlusion; common WarmShoulder palette',
            exposure='postprocessing/exposure disabled; world sky/horizon approximation',
            resolution='1280x820 ordinary GameView', capture_mode='Normal Play EndOfFrame, no manual Camera.Render',
            anti_aliasing='Raw moment still accumulation, motion reprojection only in enabled cases',
            render_scale='Initial .75; final quality from adjacent records; source comparisons same .75',
            source='Half derived actual3D fields with CPU copy released; compare names explicitly override Full/Half/Quarter'),
        question=question, images=images)
    path = folder / 'request.json'
    path.write_text(json.dumps(request, ensure_ascii=False, indent=2), encoding='utf-8')
    packet = review.prepare(folder, path)
    (folder / 'packet.txt').write_text(str(packet), encoding='utf-8')
    print(packet)


if __name__ == '__main__':
    prepare(sys.argv[1])
