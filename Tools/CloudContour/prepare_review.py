"""Supply matched source and environment silhouettes to subscription-only Argon High."""
from pathlib import Path
import json
import sys

sys.path.insert(0,str(Path(__file__).resolve().parents[1]/'GeminiReview'))
import review

ROOT=Path('D:/AI/Codex/CloudContourDetail_2026-11-12')


def main():
    """Evaluate actual contour hierarchy, preserving cloud softness without interpreting polygon count as a visual score."""
    images=[dict(id='Candidates',path=str(ROOT/'00_Boards/Contour_Candidates.jpg'),role='same-budget-comparison',view='Rows Before/Balanced/Dense; columns S/M/L; same lens/pose/nominal width per source')]
    for name in ['Before_Source1_View0','Balanced_Source1_View0','Balanced_Source1_View1','Dense_Source1_View0',
                 'Before_Environment','Balanced_Environment','Balanced_Source2_View0']:
        images.append(dict(id=name,path=str(ROOT/'Study/01_Captures'/(name+'.png')),role='actual-normal-play',view='Same source/camera/lighting per matching view; no Camera.Render'))
    request=dict(revision='Low-poly-cloud-contour',project='D:/Dev/testCloud',
        scene='Assets/CloudSkyEnvironment/Scenes/CloudSkyFlight.unity',shared_reference_ids=['reference-gif-0'],
        capture_conditions=dict(camera='Isolated source perspective50, nominal width2000m, fixed two angles; environment uses original saved70-degree camera',
            lighting_and_exposure='Original WarmShoulder palette and L0. New shape normals and four fixed self-shadow directions rebaked; exposure disabled',
            anti_aliasing='HDRP AA None; stable motion and32 still raw-moment samples',resolution='1280x820',
            render_scale='Isolated comparisons .75; world .55 for all sets',brush='Original painted normal variation transferred to new curvature; existing world brush retained',
            depth_offset_meters='No cards or PDO',capture_mode='Actual ordinary Play EndOfFrame',frame_evidence='Study/proof.json'),
        question='''한국어. 최신사용자는 거대구름이큰동그란구체여러개처럼보여서 테두리에더명확한형태의디테일을더하되폴리곤은되도록적게사용하는균형을원한다. 이전의수풀같은플레인방식은금지다. GPT가 소스S/M/L의표면에서모양과크기가다른돌출부를고르게가아닌군집으로생성하고부모밀도에묻어붙여하나의연속표면을만들었다. BlenderMCP에서통합메시를S2400/M4800/L3200삼각형으로줄이고LOD1/2는절반/1/4로만들었다. 실제저폴리메시에서광선교차수로안팎을판정해볼륨을베이크했고미세노멀·넓은페인트노멀·고정4방향차폐를다시구웠다. 작은수치찌꺼기복셀은연결요소검사로제거했다. 런타임은기존공통볼륨렌더러이므로메시를구름마다추가하지않는다. 원래절차분포·크기·카메라·팔레트는유지한다. 순수메시렌더러를개발한것은아니다.
        Balanced는중간크기윤곽과작은굴곡의위계, Dense는더작은돌출을더많이배치한동일폴리곤예산후보다. Dense의L02에는단순화/내보내기단계의퇴화삼각형수정뒤열린모서리3개가남아그세트전체는최종채택대상에서제외한다. 다만정상인DenseM01는시각적인빈도비교로제공한다. 최종예상선택은3종모두닫힌정상메시인Balanced이나, GPT의선택을무조건지지하지말라.
        원본대비큰구형외곽이실제로잘게나뉘어명확한구름형태로보이는지, 작은구체를붙인진주껍질/산호/양배추/수풀로변한것은아닌지, 실루엣과내부명암이구름으로읽히는지엄격히관측하라. SourceS/M/L에서일관성이있는지와두각도/실제하늘환경에서도효과가보이는지판단하라. 과한주름/단단함/작은조각/깎인테두리가보이면지적하라. 전체CloudPaint동일성이나모든메시품질완성으로선언하지말라. GPU비용은GPT가별도계측한다. 사진으로시간안정성과폴리곤수는검증하지말라. findings최대4개. 제안은시각목표만, 코드나실행명령을제공하지말라.''',images=images)
    folder=ROOT/'05_Gemini'
    if len(sys.argv)>1 and sys.argv[1]=='Soft':
        folder=folder/'Soft'
        images=[]
        for name in ['Before_Source1_View0','Balanced_Source1_View0']:
            images.append(dict(id=name,path=str(ROOT/'Study/01_Captures'/(name+'.png')),role='previous-same-pose',view='Before original and rejected hard-lighting contour candidate'))
        for name in ['SoftBalanced_Source0_View0','SoftBalanced_Source1_View0','SoftBalanced_Source1_View1','SoftBalanced_Source2_View0','SoftBalanced_Environment']:
            images.append(dict(id=name,path=str(ROOT/'SoftStudy/01_Captures'/(name+'.png')),role='revised-normal-play',view='Same mesh geometry/poly budget, revised broad lighting only'))
        request['images']=images
        request['revision']='Low-poly-contour-soft-lighting'
        request['question']='''한국어. 현재사용자는구름이큰구체모음처럼보여서테두리형태디테일을더하되적은폴리곤으로명확한모양과최적화를원한다. 게임은실제3D볼륨이며플레인방식은쓰지않는다. 앞선평가에서Before대비Balanced의외곽세분화와중원거리개선은확인했지만 내부과도한세부노멀/차폐고랑때문에점토·뇌산호·바위같다는P1을받았다. SoftBalanced는같은Blender저폴리메시S2400/M4800/L3200와같은윤곽밀도를사용하고, 조명외피만소스0.28단위로넓게필터링해Paint노멀을만든다. 미세노멀에서국소기하비중을낮추고 기존붓결의변동을남겼다. 자기차폐역시넓은외피에서다시구워40%다중산란근사하한을뒀다. 이것은화면블러/후처리가아니며실제광학밀도의테두리디테일은유지된다. 미세프린지노이즈도절반으로줄였다. 하늘분포·소스폴리곤수·카메라·팔레트·노출은같다.
        같은포즈의Before_Source1/거부했던Balanced_Source1/수정SoftBalanced_Source1을직접비교하고, 내부산호느낌이줄고부드러운크림빛덩어리가회복되는지엄격히보라. 실루엣세분화가사라져원래큰구체로돌아간것은아닌지, S/M/L과측면·환경에서도균형이유지되는지확인하라. 여전히각진면/납작한정상부/작은부유점/부드러움과명확성의한계가있다면분리해기록하라. 사용자요청범위의시범적용으로선택할만한지평가하되원본CloudPaint전체화풍동일성이나임의메시품질보장은금지한다. 사진으로GPU비용·실제이동안정성을합격시키지말라. 시각분석만하며코드/명령은제공하지말라. findings최대3개.'''
    folder.mkdir(exist_ok=True,parents=True)
    path=folder/'request.json'
    path.write_text(json.dumps(request,ensure_ascii=False,indent=2),encoding='utf-8')
    packet=review.prepare(folder,path)
    (folder/'packet.txt').write_text(str(packet),encoding='utf-8')
    print(packet)


if __name__=='__main__':
    main()
