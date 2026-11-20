"""Submit separated fine-opacity and bitmap-latched lighting results for final C selection."""

from pathlib import Path
import json
import review

ROOT=Path('D:/AI/Codex/CloudC_DeferredPaint_2026-11-07')
PRIOR=Path('D:/AI/Codex/CloudMethodTournament_2026-11-07')


def prepare():
    """Compare the new optical-frequency separation with both original C and the failed simple deferred route."""
    request=json.loads((ROOT/'03_Evaluation/request_R1.json').read_text(encoding='utf-8'))
    images=request['images'][:7]
    for name in ['C_PaintedPlanes','C_PaintedSoft']:
        for view in ['Front','Close','Edge','Side']:
            images.append({'id':name.replace('_','-')+'-'+view,
              'path':str(ROOT/'02_Renders/R3'/(name+'_'+view+'_L0.png')),
              'role':'actual-bitmap-latched-C','view':name+'/'+view})
    for view in ['Front','Close','Edge']:
        images.append({'id':'FrequencySplit-'+view,'path':str(ROOT/'02_Renders/R2'/('C_FrequencySplit_'+view+'_L0.png')),
                       'role':'actual-frequency-separation-control','view':view})
    images.append({'id':'DryBrush-Additive-Close','path':str(ROOT/'02_Renders/R1/C_DryBrush_Close_L0.png'),
                   'role':'failed-additive-pigment-control','view':'Close'})
    for name in ['Brush_DryGouache','Brush_SoftScumble']:
        images.append({'id':name.replace('_','-'),'path':str(ROOT/'07_Data'/(name+'.png')),'role':'actual-generated-bitmap-input','view':name})
    request['images']=images
    request['revision']='C-fine-opacity-bitmap-latched-planes-R3'
    request['capture_conditions']['frequency_separation']=json.loads((ROOT/'04_Validation/frequency_split_contract.json').read_text())
    request['capture_conditions']['painted_planes']=json.loads((ROOT/'04_Validation/painted_planes_contract.json').read_text())
    request['capture_conditions']['latching']=json.loads((ROOT/'04_Validation/latched_field_contract.json').read_text())
    request['question']='''한국어 최종 C보정 비교. 모든21장을 실제읽어라. 사용자추가지시로이미지사용을허용했고두PNG를실제로만들어3D명암필드에썼다. 앞선R1단순가산/팔레트후단적용은Gemini가퇴행으로기각했다. GPT는그조언을받아두실제단계로보정했다.
1.FrequencySplit대조: 최종투명도A와광학에너지B는원래.0165mC밀도의 CP_FineOpacity 레이어에서그대로얻고,넓은별도밀도는 CP_BroadLighting 레이어에서내부조명/붓모멘트에만쓴다. 프록시가최종윤곽에기여하지않고두밀도는한레이어에서물리적으로겹치지않는다. 같은씬/카메라를공유. 화면블러없음.
2.C-PaintedPlanes/Soft: 단순스칼라붓가산을0으로하고,실제PNG붓발자국이덮는3D영역안에서법선과차폐를앵커값으로묶는orderedoverpaint필드를쓴다. max24지지앵커를가중평균하는것이아니라고정순서로PNG커버리지를덧칠한다. 사각플레인/카드없음. 밝은팔레트에완만한숄더를추가했다. dry/soft는입력PNG만다르고동일구조다.
원래C와R1실패대조와비교해새C가실제로더비슷해졌는지,특히좁쌀대신짧고넓은붓면/큰값그룹이형성되는지,2D읽힘이개선됐는지판정하라. 같은alpha라는메타데이터만으로시각적솜털보존을인정하지말고후광/암테두리/색포화도실제확인. 등고선/보로노이얼룩/에어브러시/점토/화면고정무늬이면실패. 두생성이미지의실제차이도판정. 원본C포함가장유사한1개를summary에명시하고,새최선이개선/동등/퇴행중어느것인지세부디자인요소별로정직하게기록. 전부미달이라도확실히개선된부분은분리해주고목표완성판정금지. 새최선의후속보정에서가장효과클2개만권고. 원본알고리즘동일/Unity성능/연속시간합격금지. findings5개이내.'''
    path=ROOT/'03_Evaluation/request_planes.json'
    path.write_text(json.dumps(request,ensure_ascii=False,indent=2),encoding='utf-8')
    packet=review.prepare(ROOT/'03_Evaluation',path)
    (ROOT/'03_Evaluation/planes_packet.txt').write_text(str(packet))
    print(packet)


if __name__=='__main__':
    prepare()
