"""Ask Gemini to choose between the two best C refinements and check additional limited evidence."""

from pathlib import Path
import json
import review

ROOT=Path('D:/AI/Codex/CloudC_DeferredPaint_2026-11-07')
PRIOR=Path('D:/AI/Codex/CloudMethodTournament_2026-11-07')


def prepare():
    """Freeze final paired captures and disclose the exact extent of motion and lighting validation."""
    request=json.loads((ROOT/'03_Evaluation/request_planes.json').read_text(encoding='utf-8'))
    images=request['images'][:6]
    for view in ['Front','Close','Edge','Side']:
        images.append({'id':'C-R4-'+view,'path':str(ROOT/'02_Renders/R4'/('C_PaintedPlanes_'+view+'_L0.png')),
                       'role':'actual-final-refinement','view':view})
    for view in ['Close','Edge']:
        images.append({'id':'C-R3-'+view,'path':str(ROOT/'02_Renders/R3'/('C_PaintedPlanes_'+view+'_L0.png')),
                       'role':'previous-best-refinement-control','view':view})
    for index in [1,2]:
        images.append({'id':'C-R4-Sun'+str(index),'path':str(ROOT/'02_Renders/Lighting'/('C_PaintedPlanes_Front_L'+str(index)+'.png')),
                       'role':'actual-discrete-light-direction','view':'sun'+str(index)})
    for name in ['Orbit','Arc']:
        images.append({'id':name+'-Contact','path':str(ROOT/'08_Record'/(name+'_Contact.jpg')),
                       'role':'limited-offline-camera-sequence','view':name})
    images.append({'id':'DryGouache-Input','path':str(ROOT/'07_Data/Brush_DryGouache.png'),'role':'actual-generated-bitmap-input','view':'PNG'})
    request['images']=images
    request['revision']='C-painted-planes-final-R4-versus-R3'
    request['capture_conditions']['R4_changes']=json.loads((ROOT/'04_Validation/final_refinement.json').read_text())
    request['capture_conditions']['opacity_check']=json.loads((ROOT/'04_Validation/opacity_pixel_comparison.json').read_text())
    request['question']='''한국어 최종 선별. 모든17이미지를실제읽어라. 앞선21장평가에서Gemini는C-PaintedPlanes_R3를원래C보다더유사한1개로선별했고,붓경계번짐/밝은림안쪽평탄화/암부대비를후속과제로지적했다. GPT는그조언을반영하여R4에서proxy광학밀도및방출을같이1.8배로해표면앞쪽조명모멘트를강조하고,밝은영역에만fine원조명편차를최대16%복원했으며암부팔레트대비를연속적으로보강했다. FineOpacity는바꾸지않았다. 별도실측으로원래C와새C의Edge 알파RGBA값은픽셀완전동일(평균/최대차0)임을확인했다. 동일alpha가곧색을포함한시각적보송함동일을증명하지않는다는점도평가하라.
R4와R3의근접/외곽전후,원래C기준,3개이산태양방향,8개분리궤도표본과12개의1도간격오프라인카메라위치를보라. 카메라보드는거친패턴변화/평면성/후광을점검할수있지만연속인터랙티브TAA/무미끄러짐/Unity성능합격은금지.
최종선별을R4/R3/원래C중1개로명시. 구슬점묘억제와큰2D붓면/암부위계/외곽공기감이원래C대비확실히개선됐는지, R4가R3보다개선/동등/퇴행인지구분. 미세구슬재발/밝은영역단조로움/등고선/점토/과한암부가있으면엄격히지적. 이제최종패키징할것이므로무한수정계획대신선별결론과남은차이2개를집중정리. 목표완성/원본알고리즘복원/게임준비주장금지. findings4개이내.'''
    path=ROOT/'03_Evaluation/request_final.json'
    path.write_text(json.dumps(request,ensure_ascii=False,indent=2),encoding='utf-8')
    packet=review.prepare(ROOT/'03_Evaluation',path)
    (ROOT/'03_Evaluation/final_packet.txt').write_text(str(packet))
    print(packet)


if __name__=='__main__':
    prepare()
