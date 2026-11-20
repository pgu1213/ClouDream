"""Prepare a mechanism-focused visual review, distinct from matching a reference composition."""

import json
import hashlib
from pathlib import Path
import shutil
import review
import sys
from PIL import Image

ROOT=Path('D:/AI/Codex/CloudLightingMechanism_2026-11-06')
PREVIOUS=Path('D:/AI/Codex/CloudPainterlyTrial_2026-11-05')
REFERENCE=Path('C:/Users/pgu51/AppData/Local/Temp/codex-clipboard-8a9f1905-c100-4d6f-a9d2-19d72cfcc148.png')


def digest(path):
    """Record exact source bytes before the analysis touches any new output."""
    with path.open('rb') as stream:
        return hashlib.file_digest(stream,'sha256').hexdigest()


def prepare():
    """Give Argon the new primary reference, emphasized regions, and actual P11 limitations."""
    for folder in ['01_Reference','02_Analysis','03_Experiments','04_Evaluation','05_Validation','06_Source']:
        (ROOT/folder).mkdir(parents=True,exist_ok=True)
    shutil.copyfile(REFERENCE,ROOT/'01_Reference/Reference_original.png')
    image=Image.open(REFERENCE)
    crops=[('upper-emphasis',(250,175,485,420)),('lower-emphasis',(460,425,750,600)),('shadow-control',(640,65,900,295))]
    images=[{'id':'new-primary-reference','path':str(ROOT/'01_Reference/Reference_original.png'),'role':'primary-reference','view':'User new reference1200x600; composition matching is explicitly NOT the goal.'}]
    for name,rectangle in crops:
        path=ROOT/'01_Reference'/(name+'.png')
        crop=image.crop(rectangle)
        crop.resize((crop.width*2,crop.height*2),Image.Resampling.NEAREST).save(path)
        images.append({'id':name,'path':str(path),'role':'unaltered-pixel-detail-crop','view':str(rectangle)+' original pixel rectangle; nearest2x, no added detail. Emphasis rectangles approximately cover user red annotations; actual original contains no red strokes.'})
    for name in ['Native_B_Close','Native_F_Close','Native_F_Front']:
        images.append({'id':'P11-'+name.replace('_','-'),'path':str(PREVIOUS/'03_Renders'/(name+'.png')),'role':'actual-current-trial','view':name+'; different shape/camera from reference, mechanism comparison only'})
    request={'revision':'strict-lighting-mechanism-reference-analysis','project':str(ROOT),'shared_reference_ids':[],
        'capture_conditions':{
            'scope':'Analysis and isolated mechanism falsification, not asset adoption or reference composition copying. This new PNG is the primary reference for this task, overriding olderGIF priority where needed.',
            'P11_code_verified':'P11=.72halfLambert+.28upwrap times(.82localcurvaturecavity+.18),3stop broad smoothstep palette. Coarse guide normals before microdensity. Optional tangent3Dscalar brush modifies light near arbitrary scalar.60. NO sun-path visibility/transmittance/selfshadow term. Existing view ray optical extinction is NOT sunlight shadow. No perstroke ID/normal/light visibility for coherent paint groups. Native density unchanged, no plane coat.',
            'uncertainty':'One reference still cannot identify exact light position, exposure, topology, shading normals, physical vsNPR split or original addon algorithm. Current source not original reference source.'},
        'question':'''한국어 엄격한 디자인/조명 메커니즘 분석. 사용자는 이미지구도/명암복제를원하지않고, '태양을받을때어느영역이왜밝고,왜명암전이가매끈하지않고붓조각/밝은섬/어두운홈으로나뉘는가'를재사용파이프라인으로만들수있는지묻는다.
1) upper-emphasis와lower-emphasis에서 실제관측되는디자인을분리: 큰조명방향/전면밝은턱-어두운뒤면/밝은영역속어두운틈/그늘속작은따뜻한면/중간스케일군집/각진조각모양·위계/빛경계와최외곽밀도경계차이. 각관측에좌표근거를주고원인과혼합하지말라.
2) 원인가설은 별도로: mesogeometry/occlusion(빛경로차폐)/shadingnormal·perpatchnormal/비선형톤램프/브러시마스크/산란·rim·컬러그레이딩 등. 정지이미지로어느것을확정할수없는지명시. '일반조명은원래매끄럽다'는전제도반례(불규칙기하·그림자·밀도)에따라교정.
3) P11F가이요구를현재충족했는지엄격히판정. 부드러운scalar색노이즈가방향성붓터치처럼보이는것과, 실제빛에반응하는조각형명암생성은다르다. P11에는sunvisibility항이없다는코드사실을시각추정으로뒤집지말라. 비슷해보인다는이유로가능/완성을확정하지말라.
4) GPT가만들어야할시각검증계약을3~5개만제시: 같은형태·카메라,광원회전,빛차폐만바꾸는대조,patchnormal·tonewidth·mask별분리. 모양/구도/무작위seed를바꿔맞추기금지. Gemini는시각평가만하고실제계획/코드는GPT가수행. 아직새후보가없으므로새에셋성공판정금지.''',
        'images':images}
    path=ROOT/'04_Evaluation/request_analysis.json'
    path.write_text(json.dumps(request,ensure_ascii=False,indent=2),encoding='utf-8')
    sources=[PREVIOUS/'06_Prototype/PainterlyNativeTrial.blend',PREVIOUS/'02_Data/P11_native_fields_R2.vdb',PREVIOUS/'02_Data/runtime_fields.npz']
    (ROOT/'05_Validation/input_hashes.json').write_text(json.dumps([{'path':str(p),'sha256':digest(p)} for p in sources],indent=2),encoding='utf-8')
    packet=review.prepare(ROOT/'04_Evaluation',path)
    (ROOT/'04_Evaluation/analysis_packet.txt').write_text(str(packet),encoding='utf-8')
    print(packet)


def prepare_followups(kind):
    """Keep motion/outline evidence separate from controlled lighting diagnostics."""
    request=json.loads((ROOT/'04_Evaluation/request_analysis.json').read_text(encoding='utf-8'))
    images=[]
    if kind=='motion':
        index=json.loads((ROOT/'07_Video_8_11/index.json').read_text(encoding='utf-8'))
        for number,board in enumerate(index['boards']):
            images.append({'id':f'motion-board-{number:02d}','path':board['path'],'role':'all-native-interval-frames','view':f'QyhDqCu4ERU native60fps8..11s; intervalframes{board["frames"][0]}..{board["frames"][-1]}. Thumbnail coverage, nativeoriginals retained.'})
        for seconds in [8.0,9.5,11.0]:
            images.append({'id':'native-'+str(seconds).replace('.','p'),'path':str(ROOT/'07_Video_8_11'/f'detail_{seconds:.1f}.png'),'role':'native-full-frame','view':f'Native1920x1080 at{seconds}s; source is an edited promotional video.'})
        for name in ['Orange_outline_user','Orange_inner_hole']:
            images.append({'id':name.replace('_','-'),'path':str(ROOT/'01_Reference'/(name+'.png')),'role':'user-selection-outline-evidence','view':name})
        images.append({'id':'P11-current-front','path':str(PREVIOUS/'03_Renders/Native_F_Front.png'),'role':'current-trial','view':'different camera/shape, stylistic mechanism comparison only'})
        request['revision']='CloudPaint8to11-all-native-motion-and-outline'
        request['capture_conditions'].update({'video':'QyhDqCu4ERU181nativeframes8.000..11.000inclusive at60fps,allrepresentedon10boards;3nativeframesenlarged. GPT sees an editorial crossfade about8.6..8.85s between Cloud_Assets_015 and Stylized_Cloud_Gen. Do NOT call whole3s onecontinuousorbit or samepresetcontrolledtest.',
             'official_docs':'Current CloudPaint docs confirm GN modifier converts mesh, Eeveeonly and higherpolygoncounts,any-angle3D; public product describesV2flatpaint system asSEPARATEfromV1painterly. Marketing term realvolume is NOT proof ofOpenVDB/density rendering. Nooriginalnodegraph.'})
        request['question']='''한국어 엄격 분석. 사용자의4추가질문에이미지/영상근거로답한다.
1) 왜원본은3D지만2D회화처럼읽히고P11은즉시3D덩어리로읽히는가? 매끈한방사형음영·구형실루엣·같은크기로브반복vs큰색면그룹·의도적으로불연속인중규모면·선택적디테일·외곽/내부엣지위계로관측을분리. 단지2D텍스처라서라고단정금지.
2) 원본카드/플레인가능성은남지만그것과우리과거수풀실패는기하/법선/가시성/패치크기·배치·겹침/조명통합설계차이가될수있다. 현재입력에과거카드원본이미지는없으므로실패원인확정금지. 곡면패치/볼륨/알파헐대안을분리.
3) Orange-outline-user 및 inner-hole: 선택선과가시구름테두리가다르다는관측은어떤가설을지지하고무엇은증명못하는가? 사각카드단정/즉VDB단정금지. 선택외곽이재질알파·밀도와다르게생길수있지만정확한Blenderoutline패스는이번그림만으로확정못한다. 원본메시vs평가된출력컨테이너도확정못함.
4)10보드181프레임전부읽고8..11의실제시점변화에서실루엣·로브가림·붓터치/하늘경계·얇은면노출을확인. 8.6..8.85교차페이드와9초이후orbit/줌을분리. camera/object/viewportrotation을혼동하지말라. 전체프레임을개별fullres로정독했다고주장금지. 노드그래프자체는안보이며UI소켓명이보일뿐이다. 실제읽히는CloudDensity/ScaleMinMax/Noise/Sharpness/Seed/SelfOcclusion/ShadingDimensionality/ShadowIntensity같은제어만기록하고구현수식으로취급하지말라. source수치와현재우리사용자목표를연결하되원본shader확정금지.
핵심findings4~6개,영상은temporal_segments로전환/시점변화/관측/가설/판독한계구분. 원본플레인사용가능성에정성적증거강도만제시하고가짜확률쓰지말라. 평가자역할만수행.'''
    else:
        selected=['S0_Close_1_Base_unpainted','S0_Close_2_Visibility_only','S0_Close_3_Patch_normal_only',
                  'S0_Close_4_Normal_and_visibility','S0_Close_5_N_V_sharp_tone','S0_Close_6_N_V_tone_shape','S0_Close_7_Tone_only']
        for name in selected:
            images.append({'id':name.replace('_','-'),'path':str(ROOT/'03_Experiments/M1'/(name+'.png')),'role':'controlled-mechanism-ablation','view':name})
        images.append({'id':'light-response','path':str(ROOT/'03_Experiments/Light_Response.png'),'role':'three-sun-directions','view':'TopP11scalarpaint, bottomN+V+tone+shape. Same density/camera/seed; three discrete light directions, notcontinuousmotion.'})
        for name in ['Reference_original','upper-emphasis','lower-emphasis']:
            images.append({'id':name.replace('_','-'),'path':str(ROOT/'01_Reference'/(name+'.png')),'role':'primary-reference','view':name})
        request['revision']='strict-mechanism-ablation-success-and-failure'
        request['capture_conditions'].update({'experiment':'Same reducedP11density.0495m,800x640,constant sky,exactsamecamera/seed/opacity acrossall48runs. Normalfield andsolarshadow/T separate. Nooriginalassetmodified. Componentdiagnostic,NOTfinalassetcandidate.',
            'variables':'Baseunpainted→Vonly;Base→patchNonly;Nonly→N+V;N+V→sharpTone;sharpTone→ellipticalmask threshold. Toneonly is control. P11scalar baseline hascontinuouspaint, nottheunpaintedcontrol.',
            'sun_visibility':'GPUintegral of actualdensityalongSun, cached112x67x98,.0495msteps,tauearlystop24. RawT=exp(-tau), NPRshaderexplicitlycompressesexp(-.28tau) forreadability. Coarsecache/lowdensityresolution causesgrid/axisartifactrisks. Notphysicallycorrectscattering.',
            'patchnormals':'2200fixedsurfacepatches sampledfromsameguide. Perturbednormals blended.65 withparent;nearestpartition canmakecobblestone/facets. Diagnosticnotfinalpatchdesign;newgeometryNOTadded. Compactelliptical3Dmask onlynudgeslightthreshold.065.',
            'tone':'Same3palettecolors; onlytransitionwidth/narrowbandshapechanges. Opacityunchanged; noreferencecompositionmapping/no2Dpaintbake.'})
        request['question']='''한국어 엄격한 메커니즘검증. 사용자요구는'레퍼런스와비슷한지'가아니라태양을받을때왜밝은턱/어두운홈/그늘속밝은섬이생기며표면그림자경계가왜불연속으로읽히는지재사용파이프라인가능성이다.
각실제대조에서 (1) 역할이관측되는가 (2) 목표그래픽형태까지성공했는가를별도로판정. Base대비Vonly의조명경로차폐,patchNonly의조각별방향반응,조합/톤폭/형상마스크의경계역할을읽어라. 불규칙해졌다는이유로회화적목표달성으로선언금지. 실제Vonly/조합에보이는격자·계단·세로줄,patchNonly의큰다각형/보로노이조각은진단부작용으로명시하고레퍼런스의붓터치로오인하지말라. Coarse광캐시와저해상도밀도원인기여는검증없이하나로확정금지.
빛방향3개에서같은패치의명암반응이바뀌는것은보이나원본과같은방식인지알수없다. NdotL을쓰는것은volume물리법칙이아니라예술적surfaceproxy임을기록. 코드상태양가림이진짜0이면노멀만바꿔directlight를복원할수없으며,그늘속밝은섬은앞쪽노출면/간접산란/스타일규칙등을구분해야한다.
결론을'구성요소실행가능/빛반응원리확인/레퍼런스수준화풍실증아직미달/원본방법미확정'로구분해서기술. 새에셋채택판정이아니며needs_revision가능. findings4~6개,이미지좌표근거,남은필수검증3개만. 성능/내부비행/일반시점/정식Unity파이프라인판정금지.'''
    request['images']=images
    path=ROOT/'04_Evaluation'/('request_'+kind+'.json')
    path.write_text(json.dumps(request,ensure_ascii=False,indent=2),encoding='utf-8')
    packet=review.prepare(ROOT/'04_Evaluation',path)
    (ROOT/'04_Evaluation'/(kind+'_packet.txt')).write_text(str(packet),encoding='utf-8')
    print(packet)


if __name__=='__main__':
    if len(sys.argv)>1:
        prepare_followups(sys.argv[1])
    else:
        prepare()
