"""Freeze diagnostic evidence for subscription-only Argon visual evaluation."""
from pathlib import Path
import json
import sys

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / 'GeminiReview'))
import review

ROOT = Path('D:/AI/Codex/CloudMotionDiagnosis_2026-11-12')


def prepare():
    """Ask for observations, keeping root-cause verification and implementation with GPT."""
    images = [dict(id='UserReport',
        path='C:/Users/pgu51/AppData/Local/Temp/codex-clipboard-8426d391-d815-4742-a619-960591a84668.png',
        role='reported-artifact', view='User crop: diagonal thin slits and triangular gaps')]
    for name in ['UserPose_Still', 'NoGuide_Still', 'Original_1024Steps_NoLod']:
        images.append(dict(id=name, path=str(ROOT / '01_Captures' / (name + '.png')),
            role='matched-static-control', view='Same user camera, original 3D fields and lighting, ordinary Play screenshot'))
    request = dict(revision='CloudMotion-CauseIsolation', project='D:/Dev/testCloud',
        scene='Assets/CloudSkyEnvironment/Scenes/CloudSkyFlight.unity', shared_reference_ids=[],
        capture_conditions=dict(camera='User pose (468.971741,4967.896,-8592.778), euler(55.17423,126.013756,0), perspective70',
            lighting_and_exposure='Unchanged L0 baked visibility and WarmShoulder, postprocess disabled',
            anti_aliasing='32 settled raw-moment samples; camera static', resolution='1280x820', render_scale='.55',
            brush='Same shared bitmap, 30m world projection; no surface cards', depth_offset_meters='No mesh PDO',
            capture_mode='Actual normal Play EndOfFrame', frame_evidence='Adjacent JSON, unchanged generation6'),
        question='''사용자는 이동할 때 구름이 덜덜 떨리고 첨부 이미지처럼 찢어지는 원인을 요청했다. 이번은 미관 재설계가 아니라 진단이다. GPT가 같은 카메라 정지32샘플에서도 같은 긴 사선 균열을 재현했다(UserPose_Still). NoGuide_Still은 원본을 수정하지 않은 별도 컴퓨트 복사본으로, 밀도캐시 guide<1e-6이면 약120m 건너뛰는 분기만 제거했다. 공간 bin이 비었을 때와 실제밀도가 비었을 때의 건너뛰기는 남긴다. 재투영 OFF, 스트리밍 고정, 구름 생성6회로 고정했다. Original_1024Steps_NoLod는 원본 건너뛰기를 유지한 채 스텝256->1024, 거리LOD OFF다. 원인은 GPT가 코드와 추가실험으로 검증한다.
        화면에서 사선균열과 삼각형패치가 어느 비교에서 남거나 없어지는지 엄격히 확인하라. 색/형태를 바꾸어 숨긴 것인지도 보라. 정지사진으로 이동 떨림 전체가 해결되었다고 선언하지 말라. 기하 메시 찢어짐/플레인 교차라고 단정하지 말라: 실제3D텍스처 밀도레이마치, 표면플레인은 없다. 제안은 시각 검증방향만 제시하며 코드/명령은 제공하지 않는다. findings 최대3개, 한국어.''', images=images)
    folder = ROOT / '03_Gemini'
    folder.mkdir(parents=True, exist_ok=True)
    request_path = folder / 'request.json'
    request_path.write_text(json.dumps(request, ensure_ascii=False, indent=2), encoding='utf-8')
    packet = review.prepare(folder, request_path)
    (folder / 'packet.txt').write_text(str(packet), encoding='utf-8')
    print(packet)


if __name__ == '__main__':
    prepare()
