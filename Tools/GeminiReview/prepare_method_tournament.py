"""Freeze a genuinely different-method comparison for subscription Argon visual review."""

import json
from pathlib import Path
import sys
import hashlib
import review

ROOT=Path('D:/AI/Codex/CloudMethodTournament_2026-11-07')
PRIOR=Path('D:/AI/Codex/CloudLightingMechanism_2026-11-06')
P11=Path('D:/AI/Codex/CloudPainterlyTrial_2026-11-05')


def write(path,value):
    """Store Unicode evaluation requests and parameter provenance."""
    path.write_text(json.dumps(value,ensure_ascii=False,indent=2),encoding='utf-8')


def before():
    """Ask for visual failure criteria before implementing five independent representation routes."""
    for folder in ['01_Reference','02_Renders','03_Evaluation','04_Validation','05_Source','06_Final','07_Trials_Record','08_Data']:
        (ROOT/folder).mkdir(parents=True,exist_ok=True)
    images=[]
    for name in ['Reference_original','upper-emphasis','lower-emphasis','Orange_outline_user']:
        images.append({'id':name.replace('_','-'),'path':str(PRIOR/'01_Reference'/(name+'.png')),'role':'primary-user-reference','view':name})
    images.append({'id':'previous-P11','path':str(P11/'03_Renders/Native_F_Front.png'),'role':'known-insufficient','view':'Previous smooth3Dlobes+comb-likepaint; does not meet newtarget'})
    request={'revision':'five-representation-methods-preanalysis','project':str(ROOT),'shared_reference_ids':[],
        'capture_conditions':{'target':'3Dcloud that reads as2Dpainterly:largecoolvaluegroups,exposedwarmledges,darkwedges,shortbroadpaintpatches,airyboundary. Do notcopyreferencecomposition.',
          'GPT_methods':['A continuousmesh,artistnormal/colorfield+visibilitymask','B curvedoverlappingmeshbrushpatches,sharedlighting,smallrelief(noold600largeuprightcards)','C trueVDBdensity,3Dlighting/normalfield+sunpathcache','D hybridinsetpaintmesh+opticaldensityboundary','E surfacepaintmeshwithanisotropicKuwaharacompositor'],
          'test_contract':'Allfive willactually becreated/rendered byGPT viaBlenderMCP. Sharedguide,registeredFront/Close/Edge/Side,camera/exposure,lights,fixedseed. Technique-specificrenderdifferencesdeclared. Userasksonewinner;othersrecordonly. DoNOTselectwinnerbeforeimages.',
          'known_failures':'PreviousP11too3D/comb. Priorcoarsesolarcachegrid andnearestVoronoinormalpatchesfailed. OldV3alreadytransferrednormals;avoidfalsestatementotherwise. OriginalCloudPaintalgorithm/planesunconfirmed.'},
        'question':'''한국어 시각 분석만. 사용자가한가지방법에매몰되지말고여러표현방식을실제로구현/비교한뒤가장유사한하나만선별하도록요청했다. GPT는위5개원리가다른방식을실제로만들예정이며아직새후보없다.
새정지레퍼런스의2D회화읽힘/큰값그룹/명암경계조각/기하/솜털외곽을관찰하고,5방식을공정하게비교할평가우선순위와실패조건을4개로집중해서정의. 원본카드/볼륨실제사용확정금지. 특히A표면경계딱딱함,B기와/잎/껍질,C구슬/안개/격자,D후광/이중경계,E블러/유화뭉개짐/화면고정무늬부작용을어떻게구별할지기록. 구도일치점수가아닌디자인원리/빛반응/시점변화기준이다. 새후보실패/우승을미리판정하지말라. Gemini는평가만하고구현계획/코드는GPT가한다.''','images':images}
    path=ROOT/'03_Evaluation/request_before.json'
    write(path,request)
    sources=[P11/'06_Prototype/PainterlyNativeTrial.blend',P11/'02_Data/P11_native_fields_R2.vdb',
             Path('D:/AI/Codex/CloudCottonBoundary_2026-11-05/01_Blender/CottonCloud_Final.blend')]
    hashes=[]
    for source in sources:
        with source.open('rb') as stream:
            hashes.append({'path':str(source),'sha256':hashlib.file_digest(stream,'sha256').hexdigest()})
    write(ROOT/'04_Validation/input_hashes.json',hashes)
    packet=review.prepare(ROOT/'03_Evaluation',path)
    (ROOT/'03_Evaluation/before_packet.txt').write_text(str(packet))
    print(packet)


def candidates(revision='R1'):
    """Submit every actual method under registered views, without letting the evaluator skip weaker routes."""
    request=json.loads((ROOT/'03_Evaluation/request_before.json').read_text(encoding='utf-8'))
    request['revision']='five-method-comparison-'+revision
    images=request['images'][:3]
    methods=['A_SurfaceField','B_CurvedBrush','C_TrueVolume','D_HybridBoundary','E_ScreenPaint']
    for method in methods:
        for view in ['Front','Close','Edge','Side']:
            path=ROOT/'02_Renders'/revision/(method+'_'+view+'_L0.png')
            if not path.exists():raise FileNotFoundError(path)
            images.append({'id':method.replace('_','-')+'-'+view,'path':str(path),'role':'actual-created-candidate','view':method+'/'+view})
    request['images']=images
    request['capture_conditions'].update({'engine':'All nativeBlender5.2.3EEVEE,1280x1024,Standard exposure0,128TAA,256volume steps,tile2,commonregisteredcameras,Sun0same3.0energy+fill.32.',
          'implementation_facts':'A onecontinuoushull withsoftoverlapcustomnormals+ShaderToRGBactualshadow+grazingmask;B2600curvedprojecteddabsrelief.018-.036m+inset.03mcore,sharedpatchnormals,UVedge;CfullnativeP10density.0165m+soft3Dnormalfield+finerdiscretesuncache(artisticexp(-.14tau));Dsamevolume+inset.075mpaintmesh;EAsurface+actualanisotropicKuwahara4pxcompositor.',
          'limits':'Differentrepresentationsinherentlydiffer incoverage/lightingcomputation. Volumemethodshadowis3discretebakes,notfreelydynamic;meshShaderToRGBrespondstoactualSun. NoUnitygameGPUclaim. Novelalgorithmsours,notsourceaddonrestoration.'})
    request['question']='''한국어 실제 비교 평가. 5방법을모두실제로만들고Front/Close/Edge/Side를동일조건으로렌더했다. 레퍼런스의구도가아닌회화적생성원리/명암군집/넓은붓조각/부드러운경계가목표다. 모든23이미지를실제읽어라.
각방법A~E의장점과실패를반드시각각정리하고, P0큰2D값그룹과명암경계넓은붓단차, P1솜털외곽과다각도일관성을기준으로전체상대순위1~5위를summary에제시. 전부부족하더라도사용자가하나를선별하라했으므로상대적으로가장유망한1개와준우승1개를명시하되목표완성이나성능합격을뜻하지않는다고구분.
선정자의후속보정에서가장효과클2가지와준우승자가추월할가능성조건을관측근거로제시. 사전예상에맞춰억지로순위를정하지말고실제결과의후광/이중경계/잎·기와/바위/격자/블러/3D구슬반복을냉정히본다. 익숙한표현방식을가산하지말라. 실제원본같은알고리즘이라단정금지. findings방법별1개씩+선정근거1개총6개정도로집중. 다음에보정후재평가할예정이며아직최종패키징선택은GPT가한다.'''
    if revision=='R3':
        request['capture_conditions']['implementation_facts']='CORRECTED R3: Every copied hull clears inherited materials and explicitly sets MT_SurfacePaint at index0 on all faces. Every compositor RLayers points to its own scene. Actual A/E/cores use same R2 broad overlapping artist normals (.78macro,.22local,1800patches). B remains2600real curved dabs with per-patch normals. C/D same new native .0165m density(no .085m radial microkernel lattice), fresh R2 sun visibility. C pure volume(no compositor), D samevolume+inset hull, E proper A+6px anisotropic Kuwahara. Eight linear palette stops form wider plateaus. Additional ORIGINAL C R1 is a valid volume control (its material was correct), C R2_filtered illustrates filter ablation.'
        request['capture_conditions']['invalid_prior_comparisons']='R1/R2 MESH METHODS DID NOT USE INTENDED MATERIAL: copied mesh inherited CF_H_StrokePaint at polygon index1 and new material was only appended. Their ranks are excluded. First E also referenced source scene; corrected earlier. R3 is first fully audited five-method comparison. Do not reuse prior winner as assumption. Only C R1 as a standalone true-volume image remains a valid control.'
        for revision_control in ['R1','R2']:
            for view in ['Front','Close','Edge']:
                images.append({'id':'C-control-'+revision_control+'-'+view,
                  'path':str(ROOT/'02_Renders'/revision_control/('C_TrueVolume_'+view+'_L0.png')),
                  'role':'valid-volume-variant-control','view':revision_control+'/'+view})
        request['question']='''한국어 엄격한 최종 방법 선별. 모든29이미지를 실제 읽어라. 중요한 정정: R1/R2의 메시 기반 A/B/D/E가 복사 메시의 기존 재질 슬롯을 상속하여 의도한 새 재질을 사용하지 않은 구현 오류를 GPT가 발견했다. 첫 E는 타씬도 참조했다. 해당 과거 순위는 최종선택 근거에서 배제한다. 이번 R3은 GPT가 실제 슬롯/폴리곤 인덱스와 컴포지터씬을 점검·수정한 첫 온전한 5방법 비교다. 기존Gemini평가를 답습하지 말라.
R3 A/B/C/D/E 각각 Front/Close/Edge/Side가 있다. C-control-R1(볼륨만은 최초에도 올바른 재질), C-control-R2(미세구슬밀도 제거+3px필터)는 보정퇴행을 숨기지 않는 대조다. R3 C는 R2새밀도+팔레트/넓은법선, 필터없음. 5가지 '방식' 순위1~5와 C방식 내 최적버전 R1/R2/R3까지 명시하고, 사용자가 요청한 가장유사한 최종작업물1개를 반드시 선별하라. 전부미달이면 상대최선이라고 쓰고 완성판정금지. C후보를 유리하게/불리하게 선입견금지.
P0큰2D값그룹/짧고넓은명암붓단차와 P1솜털테두리/다각도일관성으로 판정. R2가 좁쌀을 없앤 대신 플라스틱/블러로 퇴행했다면 반드시 지적하고 R1이 낫다고 정직하게 말하라. E는 이제 실제ShaderToRGB로 동적조명응답하지만 솜털을 달성했는지는 이미지로만 판단. 아트스칼라를 물리조명으로 단정금지. 원본알고리즘과 동일함/Unity성능/시간안정성 합격금지. 방법별장점실패와 후보선택근거6~7findings로 집중, 후속미해결2개를명시. 추가 무한보정계획 대신 이번실제비교에서 하나를 선택한다.'''
    path=ROOT/'03_Evaluation'/('request_'+revision+'.json');write(path,request)
    packet=review.prepare(ROOT/'03_Evaluation',path)
    (ROOT/'03_Evaluation'/(revision+'_packet.txt')).write_text(str(packet))
    print(packet)


if __name__=='__main__':
    if len(sys.argv)>1:candidates(sys.argv[1])
    else:before()
