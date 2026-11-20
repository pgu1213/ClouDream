"""Prepare independent candidate-refinement evidence for subscription Argon visual review."""

from pathlib import Path
import json
import shutil
import hashlib
import sys
import review

ROOT=Path('D:/AI/Codex/CloudCandidateRefinement_2026-11-07')
PRIOR=Path('D:/AI/Codex/CloudMethodTournament_2026-11-07')


def prepare(stage='before'):
    """Freeze actual controls and new candidates while preserving prior selected native assets."""
    for name in ['01_Reference','02_Renders','03_Evaluation','04_Validation','05_Source','06_Prototype','07_Data','08_Record']:
        (ROOT/name).mkdir(parents=True,exist_ok=True)
    images=[]
    for name in ['Reference_original','upper-emphasis','lower-emphasis']:
        source=PRIOR/'01_Reference'/(name+'.png')
        shutil.copy2(source,ROOT/'01_Reference'/source.name)
        images.append({'id':name.replace('_','-'),'path':str(source),'role':'primary-user-reference','view':name})
    for method,revision in [('C_TrueVolume','R1'),('B_CurvedBrush','R3')]:
        for view in ['Front','Close','Edge']:
            images.append({'id':'Control-'+method.replace('_','-')+'-'+view,
                           'path':str(PRIOR/'02_Renders'/revision/(method+'_'+view+'_L0.png')),
                           'role':'valid-previous-control','view':method+'/'+revision+'/'+view})
    question='''한국어 시각 분석. 이전 실제 5방식 비교에서 C유효R1이 상대최선, B곡면붓조각이2위였다. C는근접좁쌀/부드러운블러/측면구형반복, B는넓은붓면은좋지만종이교차/외곽가시로실패했다. 사용자는 발전가능한 후보를 실제 더 다듬고 가능성을 판단하라고 했다. 새결과는아직없으니승자예측금지. 9장 실제읽고 두 기존후보의 장점중보존할것, 보정의성공/퇴행을판별할2~3기준을구체화하라. GPT가아래독립실험을계획했다. (1)B의 모든정점을실제밀도경계에맞춰붙이고낮은돌출/부드러운알파/그레이징페이드/공유차폐로종이면을줄인재설계, (2)C의밀도는완전히보존하고밝기/법선장만중규모붓패치로조절, (3)불투명메시코어없이C의광학외곽과경계안쪽낮은곡면붓조각결합. 기존실패D인셋코어중첩과동일시하지말되성공보장금지. 이들은우리독립설계이며원본CloudPaint구현이라는주장금지. 시각평가만하고코드/구현계획은GPT가수행한다.'''
    if stage!='before':
        for method in ['B_Conformal','C_FieldPaint','H_OpticalBrush']:
            for view in ['Front','Close','Edge','Side']:
                images.append({'id':method.replace('_','-')+'-'+view,
                               'path':str(ROOT/'02_Renders'/stage/(method+'_'+view+'_L0.png')),
                               'role':'actual-refined-candidate','view':method+'/'+view})
        question='''한국어 실제 후보 발전가능성 판단. 모든21이미지를 실제읽어라. 이전5방식평가의유효C_R1/B_R3와새보정3개를동일카메라/광원/노출로비교했다. 핵심은발전가능성이지완성찬사가아니다. B_Conformal은모든정점이밀도경계에붙는낮은곡면패치+메시기반, C_FieldPaint는기존밀도/차폐그대로하고법선/붓필드만새로, H_OpticalBrush는불투명코어없이기존C볼륨+그레이징페이드낮은곡면패치다. 변경사실은메타데이터이고실제시각적장점은이미지로판단. 새3개각각1)기존대비개선2)퇴행3)발전가능성높음/조건부/낮음 판정과근거를제시하라. 좁쌀/종이면/수풀/블러/하드테두리/등고선얼룩/이중경계를특히확인. 레퍼런스의큰2D명암그룹과짧고넓은명암붓단차,솜털외곽이다. 한후보를추가보정할만하면1개지명하고최고효과2개만권고. 모두낮으면그렇다고말하라. 이전C가좋다는선입견으로새후보를우대하거나패치라는이유만으로기각금지. 자유조명/게임성능/시간안정성은통과판정금지. findings4~5개이내.'''
    request={'revision':'candidate-potential-'+stage,'project':str(ROOT),'shared_reference_ids':[],
             'capture_conditions':{'scope':'Standalone Blender prototypes only; previous native and Unity unchanged',
               'baseline':'C valid R1 / B corrected R3; previous invalid material-slot captures excluded',
               'planned_methods':'B conformal geometry/soft coverage, C fixed-density3Dstylefield, H optical boundary+interior dabs without opaque core',
               'render':'1280x1024 Eevee,Standard exposure0,Sun0 plusfill,same prior registeredcameras; volume actual256samples/tile2'},
             'question':question,'images':images}
    if stage!='before':
        request['capture_conditions']['actual_projection']=json.loads((ROOT/'04_Validation/conformal_contract.json').read_text())
        request['capture_conditions']['actual_style']=json.loads((ROOT/'04_Validation/paint_contract.json').read_text())
        request['capture_conditions']['actual_binding_audit']=json.loads((ROOT/'04_Validation/material_audit.json').read_text())
    path=ROOT/'03_Evaluation'/('request_'+stage+'.json')
    path.write_text(json.dumps(request,ensure_ascii=False,indent=2),encoding='utf-8')
    packet=review.prepare(ROOT/'03_Evaluation',path)
    (ROOT/'03_Evaluation'/(stage+'_packet.txt')).write_text(str(packet))
    sources=[PRIOR/'06_Final/Cloud_Selected.blend',PRIOR/'08_Data/MT_OpticalFields.vdb']
    if stage=='before':
        hashes=[]
        for source in sources:
            with source.open('rb') as stream:
                hashes.append({'path':str(source),'sha256':hashlib.file_digest(stream,'sha256').hexdigest()})
        (ROOT/'04_Validation/input_hashes.json').write_text(json.dumps(hashes,indent=2))
    print(packet)


if __name__=='__main__':
    stage='before'
    if len(sys.argv)>1:
        stage=sys.argv[1]
    prepare(stage)
