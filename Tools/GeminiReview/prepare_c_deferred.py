"""Freeze C-only optical/deferred-art experiments for subscription Argon visual review."""

from pathlib import Path
import json
import hashlib
import shutil
import sys
import review

ROOT=Path('D:/AI/Codex/CloudC_DeferredPaint_2026-11-07')
PRIOR=Path('D:/AI/Codex/CloudMethodTournament_2026-11-07')


def prepare(stage='before'):
    """Keep the best prior C immutable and evaluate new methods from actual registered captures."""
    for folder in ['01_Reference','02_Renders','03_Evaluation','04_Validation','05_Source','06_Final','07_Data','08_Record']:
        (ROOT/folder).mkdir(parents=True,exist_ok=True)
    images=[]
    for name in ['Reference_original','upper-emphasis','lower-emphasis']:
        source=PRIOR/'01_Reference'/(name+'.png')
        shutil.copy2(source,ROOT/'01_Reference'/source.name)
        images.append({'id':name.replace('_','-'),'path':str(source),'role':'primary-user-reference','view':name})
    for view in ['Front','Close','Edge','Side']:
        images.append({'id':'C-Baseline-'+view,'path':str(PRIOR/'02_Renders/R1'/('C_TrueVolume_'+view+'_L0.png')),
                       'role':'valid-prior-C','view':view})
    question='''한국어 시각 분석만. 사용자는다른후보보정보다C가가장유사하므로C를다시더비슷하게만들라고요청했다. GPT는원본C의.0165m밀도/솜털을보존하고새실험을한다. 이전C의단순필드보정은효과미미,전역밀도블러는점토화,H곡면메시는레이스/스티커로실패했다. 같은제안반복으로해결보장금지.
새실험은매볼륨샘플에서팔레트색을넣어평균내는대신,실제밀도로조명스칼라/3D붓신호를광학적분하고불투명도로정규화한후에아트팔레트를적용하는독립설계다(후단톤해석). 미세광학외곽과명암면해석의단계를분리하려는것이며원본CloudPaint구현이라는주장은아니다. 필요시3D중규모비등방붓신호의중요도와팔레트전이폭을분리비교할계획. 화면블러/Kuwahara/플레인을붙이는방법은쓰지않는다. 아직새결과없으니성공/승자예측금지. 레퍼런스와기존C7장을실제읽고,새시도를어떤관측으로판정해야할지3개실패조건(등고선/좁쌀증폭/외곽손상포함)에집중해정리하라. 코드/구현은GPT담당이다.'''
    if stage!='before':
        for method in ['C_Deferred','C_DryBrush','C_SoftBrush','C_ToneBlocks']:
            for view in ['Front','Close','Edge','Side']:
                images.append({'id':method.replace('_','-')+'-'+view,'path':str(ROOT/'02_Renders'/stage/(method+'_'+view+'_L0.png')),
                               'role':'actual-C-only-variant','view':method+'/'+view})
        question='''한국어 실제 C보정 비교. 모든19장을실제읽어라. C-Baseline은유효기존C. 새세후보는모두같은.0165m밀도이며카드/메시없음. 조명/브러시값을광학적분한후정규화하고컴포지터에서팔레트를적용한다. C-Deferred는원조명, C-BrushDeferred는새3D비등방붓신호, C-SoftSteps는붓신호+세값그룹팔레트다. 메타데이터의정확한수식/한계도읽되효과는이미지로만판단. 전체2D읽힘,명암경계의짧고넓은붓면,큰명암그룹,솜털외곽,측면구형반복을비교. 원래C보다개선했는지정직히결론내리고가장가까운1개(원래C포함)를지명하라. 등고선/아메바/구슬점묘/화이트클리핑/미세노이즈과장/평면스티커/후광이면실패. 최유망새후보에최대효과2가지보정만권고하고그이유를명시. 전부못하면그렇게말하라. 광학적분후팔레트는조명동적물리모델이아니며새원본알고리즘복원/Unity성능/연속시간합격금지. findings5개이내.'''
    request={'revision':'C-optical-deferred-'+stage,'project':str(ROOT),'shared_reference_ids':[],
             'capture_conditions':{'scope':'Blender native C-only study, no Unity changes','target':'3D cloud read as2Dpainterly, not copy composition',
              'actual_engine':'Blender5.2EEVEE Standard exposure0, same1280x1024,camera andSun0/fill aspriorC',
              'principle':'Keep opacity/density fine; postpone nonlinear art palette until after optical integration. Independent design, not source restoration.'},
             'question':question,'images':images}
    if stage!='before':
        request['capture_conditions']['implementation']=json.loads((ROOT/'04_Validation/deferred_contract.json').read_text())
        request['capture_conditions']['bitmap_contract']=json.loads((ROOT/'04_Validation/bitmap_contract.json').read_text())
        for name in ['Brush_DryGouache','Brush_SoftScumble']:
            images.append({'id':name.replace('_','-'),'path':str(ROOT/'07_Data'/(name+'.png')),
                           'role':'actual-generated-brush-input','view':name})
        request['question']='''한국어 실제 C보정 비교. 모든25장을실제읽어라. C-Baseline은유효기존C. 새4후보는모두같은.0165m밀도이며카드/메시없음. 조명/브러시값을광학적분한후정규화하고컴포지터에서팔레트를적용한다. C-Deferred는원조명, C-DryBrush와C-SoftBrush는각각첨부두생성PNG의알파를실제3D867개접선프레임에투영한붓신호, C-ToneBlocks는DryBrush와동일신호에값그룹팔레트다. 화면에그림을덧붙인것은아니다. 메타데이터의정확한수식/한계도읽되효과는이미지로만판단. 전체2D읽힘,명암경계의짧고넓은붓면,큰명암그룹,솜털외곽,측면구형반복을비교. 원래C보다개선했는지정직히결론내리고가장가까운1개(원래C포함)를지명하라. 등고선/아메바/구슬점묘/화이트클리핑/미세노이즈과장/평면스티커/후광이면실패. 두PNG중어느입력이결과에서유효한지도비교하되효과미미하면솔직히말하라. 최유망새후보에최대효과2가지보정만권고. 전부못하면그렇게말하라. 광학적분후팔레트는동적물리모델이아니며원본알고리즘복원/Unity성능/연속시간합격금지. findings6개이내.'''
    path=ROOT/'03_Evaluation'/('request_'+stage+'.json')
    path.write_text(json.dumps(request,ensure_ascii=False,indent=2),encoding='utf-8')
    packet=review.prepare(ROOT/'03_Evaluation',path)
    (ROOT/'03_Evaluation'/(stage+'_packet.txt')).write_text(str(packet))
    if stage=='before':
        hashes=[]
        for source in [PRIOR/'06_Final/Cloud_Selected.blend',PRIOR/'08_Data/MT_OpticalFields.vdb']:
            with source.open('rb') as stream:digest=hashlib.file_digest(stream,'sha256').hexdigest()
            hashes.append({'path':str(source),'sha256':digest})
        (ROOT/'04_Validation/input_hashes.json').write_text(json.dumps(hashes,indent=2))
    print(packet)


if __name__=='__main__':
    stage='before'
    if len(sys.argv)>1:stage=sys.argv[1]
    prepare(stage)
