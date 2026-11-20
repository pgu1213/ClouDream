"""Give subscription Argon High immutable repair evidence and explicitly bounded GPT measurements."""
from pathlib import Path
import json
import sys

sys.path.insert(0,str(Path(__file__).resolve().parents[1]/'GeminiReview'))
import review

ROOT=Path('D:/AI/Codex/CloudMotionFix_2026-11-12')


def main():
    """Ask Gemini to check visible artifacts and preservation of the existing style, without certifying motion or GPU cost from stills."""
    images=[]
    labels=['Motion_Legacy_55','Motion_Fix_55','Motion_Fix_75','Reference_Fix_Converged']
    final_default=len(sys.argv)>1 and sys.argv[1]=='Default'
    if final_default:
        labels=['Motion_Fix_55','Reference_Fix_Converged']
        images.append(dict(id='FinalDefault',path=str(ROOT/'Default/02_Sequences/Motion_Fix_55_NoHistory/15.png'),
            role='selected-final-default',view='Same pose and .55 scale; stable moving rays, temporal history OFF'))
    for label in labels:
        images.append(dict(id=label,path=str(ROOT/'Verified/02_Sequences'/label/'15.png'),
            role='matched-pose-play',view='Same deterministic camera pose at sequence frame15, no HUD, ordinary Play EndOfFrame'))
    images.append(dict(id='ComparisonBoard',path=str(ROOT/'00_Boards/Fix_Comparison.jpg'),
        role='comparison-board',view='Four images and matching slit closeups'))
    request=dict(revision='Cloud-motion-repair',project='D:/Dev/testCloud',
        scene='Assets/CloudSkyEnvironment/Scenes/CloudSkyFlight.unity',shared_reference_ids=[],
        capture_conditions=dict(camera='Perspective70, same frame15 physical pose: start (468.971741,4967.896,-8592.778), right12m+yaw0.6deg',
            lighting_and_exposure='Same L0 and WarmShoulder, postprocess disabled',anti_aliasing='HDRP None; cloud raw optical moments',
            resolution='1280x820',render_scale='Legacy55/Fix55=.55; Fix75=.75; reference=1',
            brush='Original world-space brush unchanged',depth_offset_meters='No mesh/cards/PDO',
            capture_mode='Normal Play EndOfFrame, no Camera.Render',frame_evidence='Verified/proof.json; all sequence physical poses match'),
        question='''한국어. 사용자는 구름 이동 때의 떨림과 사선으로 찢어지는 명암 결함을 수정하라고 했다. 이번 범위는 오류 수정이며 구름 화풍/형태 재설계가 아니다. Legacy는 원래 레이마치/120m 밀도가이드 점프/시간지터/재투영을 보존한 대조군이다(새 리소스배치에 맞춘 bin원점 및 빈 resolve dispatch 어댑터만 추가). Fix는 잘못된 평균밀도 가이드 빈공간 판정을 제거했다. 구름 경계상자와 소스Fine+Proxy의 보수적 점유 브릭에서 계산한 정확한 거리변환으로 안전한 빈공간 거리를 구한다. 왜곡 Jacobian의 상한과 브릭 반경/조회 오프셋을 차감하고 공간 bin 경계에서 점프를 제한한다. 생성·원본 밀도·브러시·조명 자료는 같다. 이동 광선은 고정된 픽셀/스텝 중심을 쓰고, 이전 지터 좌표 보정·현재3x3이웃값 범위제한·연속 깊이/알파 신뢰도·작아진 이력가중치로 재투영을 분리했다. 기준 Reference는 같은 수정 밀도 적분기를 전체해상도/더작은0.25소스복셀스텝/1024스텝/32정지샘플로 각물리포즈에서 수렴시킨 수치대조군이지 물리적 정답이 아니다.
        GPT는 별도고정카메라16프레임에서 연속RGB변동0.764->0.0073, 같은이동포즈의 수렴기준 대비 잔차시간변동0.562->0.208(Fix55),0.175(Fix75)를 측정했다. 이는 정해진 테스트의 수치이며 모든 시점의 떨림 해결을 보장하지 않는다. 보수적 빈공간의 독립 원시밀도 검사에서는1m이상 점프1008개에서 오류0을 확인했지만 수학적 전역 검증을 대신하지는 않는다. GPU비용과 일반Play안정성은 GPT가 로그로 검증한다.
        실제 사진에서 긴 사선과 삼각 패치가 사라졌는지, 주변구름 음영/색/화풍을 불필요하게 지우거나 과도하게 번지게 했는지 엄격히 보라. Legacy55와 Fix55가 동일 배율인 대조군이다. Fix75와 기준은 해상도와예산도다르므로 공정성 한계를 명시하라. remaining 문제는 현재 목표와 관련된 것만 최대3개 기록하라. 프레임15와 보드만으로 실제 이동 떨림/스트리밍/성능 전체를 합격시키지 말라. 시각분석만하고 코드/명령을주지말라.''',images=images)
    folder=ROOT/'03_Gemini'
    if final_default:
        folder=folder/'Default'
        request['revision']='Cloud-motion-final-default'
        request['question']+='''\n추가 최종 기본값 검토다. FinalDefault는 Fix55와 동일한 .55배율/128이동스텝/고정샘플/안전거리 적분이며 이동재투영만 OFF다. 동일포즈 수렴기준과 비교한 평균오차는 HistoryON0.216->OFF0.1675, 잔차시간변동0.208->0.194로개선되어최종기본값은OFF를선택했다. Optional재투영은개선된코드로남겨두지만기본사용하지않는다. FinalDefault에서이전수정대비균열재발/과한선명화/색이나주름이손상되었는지만관측하라. 스틸로이동해결을합격시키지말라. findings최대2개.'''
    folder.mkdir(exist_ok=True)
    path=folder/'request.json'
    path.write_text(json.dumps(request,ensure_ascii=False,indent=2),encoding='utf-8')
    packet=review.prepare(folder,path)
    (folder/'packet.txt').write_text(str(packet),encoding='utf-8')
    print(packet)


if __name__=='__main__':
    main()
