"""Compare geometry refinement and optical-base separation without concealing regressions."""

from pathlib import Path
import json
import review

ROOT=Path('D:/AI/Codex/CloudCandidateRefinement_2026-11-07')
PRIOR=Path('D:/AI/Codex/CloudMethodTournament_2026-11-07')


def prepare():
    """Ask whether the only conditionally promising route survives a second actual correction."""
    request=json.loads((ROOT/'03_Evaluation/request_R1.json').read_text(encoding='utf-8'))
    images=request['images'][:6]
    for revision in ['R1','R2_Geometry','R2_SoftBase']:
        views=['Front','Close','Edge','Side']
        if revision=='R1':views=views[:3]
        for view in views:
            images.append({'id':'H-'+revision.replace('_','-')+'-'+view,
                           'path':str(ROOT/'02_Renders'/revision/('H_OpticalBrush_'+view+'_L0.png')),
                           'role':'actual-hybrid-refinement','view':revision+'/'+view})
    request['images']=images
    request['revision']='optical-brush-second-correction-potential-decision'
    request['capture_conditions']['actual_dense_geometry']=json.loads((ROOT/'04_Validation/dense_geometry.json').read_text())
    request['capture_conditions']['actual_soft_base']=json.loads((ROOT/'04_Validation/soft_base.json').read_text())
    request['capture_conditions']['correction_limits']='R2_Geometry changes tessellation,coverage,placement and artist share together (not claimed a single-variable ablation). R2_SoftBase retains R2geometry and changes optical base + fresh matching visibility. SoftBase uses .033m reduced density with .8voxelGaussian; original native is .0165m, so resolution/filter effects combined. No code has a removed legacy cluster color accent: C MT material already did not use that P10 baked RGB term.'
    request['question']='''한국어 최종 발전가능성 판단. 모든17장을 실제읽어라. 사전/첫보정에서 Gemini는 B단독과C필드단독가능성낮음,H만조건부로지명했다. GPT는그조언을반영해H를두추가단계로실제보정했다.
H-R1은첫보정. H-R2-Geometry는1300패치/500500정점/약93만삼각형으로곡면을조밀하게했고,기존.0165m볼륨유지,다른퍼프로건너뛰는마지막경계대신첫광학경계찾기,부모지지법선기반그레이징페이드,경계미해결정점페이드,패치알파.70및넓은감쇠를쓴다. 수치변화가여러개여서효과를기하세분한가지로단정금지.
H-R2-SoftBase는그곡면그대로두고.033m축소밀도에.8voxel블러를가한바탕과그밀도에서새로적분한태양차폐를쓴다. 원본밀도그대로라고주장하지않으며해상도와블러효과가섞였다. 미세커널색강조항삭제라는제안은현C재질에그항이없어기각했고밀도쪽역할분리를시험했다.
세H버전을원래C기준과비교해1)기하파편/수풀/종이면실제감소2)짧고넓은붓면유지/상실3)솜털외곽보존/블러화4)큰2D명암그룹과구형반복을엄격판정. 발전가능성높음/조건부/낮음 중최종1개와이유를summary에명시하고, H의최적버전을1개선정하라. 전부원래C보다못하면솔직히말하라. 종이단면을숨기려고모두블러나점토가되었다면성공아님. 폴리곤증가가커서게임GPU적합성은미검증이며단순보편적해법이라고과장금지. 목표완성/Unity준비합격금지. 지금시제품을보존해후속연구할가치가있는지, 무엇을유지/중단할지를결론내라. findings4개이내.'''
    path=ROOT/'03_Evaluation/request_final.json'
    path.write_text(json.dumps(request,ensure_ascii=False,indent=2),encoding='utf-8')
    packet=review.prepare(ROOT/'03_Evaluation',path)
    (ROOT/'03_Evaluation/final_packet.txt').write_text(str(packet))
    print(packet)


if __name__=='__main__':
    prepare()
