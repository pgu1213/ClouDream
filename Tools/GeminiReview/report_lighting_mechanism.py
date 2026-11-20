"""Deliver a falsifiable design pipeline with explicit limits on source reconstruction claims."""

import json
import hashlib
from pathlib import Path
import shutil
from PIL import Image,ImageDraw,ImageFont

ROOT=Path('D:/AI/Codex/CloudLightingMechanism_2026-11-06')
HERE=Path(__file__).resolve().parent


def digest(path):
    """Check source preservation and delivered evidence without reading huge files at once."""
    with path.open('rb') as stream:
        return hashlib.file_digest(stream,'sha256').hexdigest()


def read(relative):
    """Read current-study JSON, retaining Korean findings as UTF-8."""
    return json.loads((ROOT/relative).read_text(encoding='utf-8'))


def write(relative,value):
    """Save precise audit results alongside the explanatory report."""
    (ROOT/relative).write_text(json.dumps(value,ensure_ascii=False,indent=2),encoding='utf-8')


def make_reference_map():
    """Annotate analysis regions on a separate copy; never repaint the user's reference."""
    original=Image.open(ROOT/'01_Reference/Reference_original.png').convert('RGB')
    board=Image.new('RGB',(1200,820),(19,29,42))
    board.paste(original,(0,0))
    draw=ImageDraw.Draw(board)
    font=ImageFont.truetype('C:/Windows/Fonts/arial.ttf',20)
    rectangles=[('A',(250,175,485,420),(255,120,90)),('B',(460,425,750,598),(255,120,90)),
                ('C',(640,65,900,295),(110,205,245)),('D',(615,0,855,55),(250,220,100))]
    for label,rectangle,color in rectangles:
        draw.rectangle(rectangle,outline=color,width=3)
        draw.rectangle((rectangle[0],rectangle[1],rectangle[0]+28,rectangle[1]+28),fill=color)
        draw.text((rectangle[0]+6,rectangle[1]+2),label,font=font,fill=(10,20,30))
    rows=['A: Firm broken light/shadow transitions; angular dark wedges and exposed warm fragments.',
          'B: A lit front ledge can overlap a shaded recess. Same image region is not one shared shadow.',
          'C: Broad cool value grouping with selective medium-scale facets, not uniform noise.',
          'D: Thin bright crests and airy outer boundary; distinct from interior paint-edge design.']
    for number,text in enumerate(rows):
        draw.text((16,620+number*44),text,font=font,fill='white')
    board.save(ROOT/'02_Analysis/Reference_design_regions.png')


def collect_reviews():
    """Audit all three Argon reviews and preserve raw opinions separately from GPT conclusions."""
    records=[]
    sections=['# Gemini 시각 분석 원문\n\n구독계정 `gemini-4-argon-high`. 원문은 관측 자료이며 아래 강한 표현이나 가설을 모두 사실로 채택한 것은 아니다. GPT의 교정은 REPORT_KO.md와implementation_decisions.md를 우선한다.\n']
    for run in sorted((ROOT/'04_Evaluation/runs').glob('*-visual-review')):
        if not (run/'review.accepted.json').exists():
            continue
        data=json.loads((run/'review.accepted.json').read_text(encoding='utf-8'))
        audit=json.loads((run/'event_audit.json').read_text(encoding='utf-8'))
        assert audit['runtime_model']=='gemini-4-argon-high'
        assert audit['all_selected_images_read'] and audit['only_read_or_completion_tools_observed']
        records.append({'run':run.name,'verdict':data['verdict'],'image_count':len(data['seen_images']),
                        'runtime_model':audit['runtime_model'],'all_images_read':True,
                        'image_ids':[i['image_id'] for i in data['seen_images']]})
        sections.append('\n## '+run.name+' / '+data['verdict']+'\n\n'+data['summary']+'\n')
        for finding in data['findings']:
            sections.append('\n### '+finding['id']+'\n\n'+finding['image_id']+' '+str(finding['region_xywh'])+
                            '\n\n관측: '+finding['observation']+'\n\n가설: '+finding['hypothesis']+
                            '\n\n제안: '+finding['suggestion']+'\n\n검증: '+finding['verification']+'\n')
        sections.append('\n미평가: '+'\n'.join(data['not_assessable'])+'\n')
        for segment in data.get('temporal_segments',[]):
            sections.append('\n영상 구간: '+json.dumps(segment,ensure_ascii=False)+'\n')
    assert len(records)==3
    video=next(r for r in records if 'motion-board-00' in r['image_ids'])
    assert all(f'motion-board-{i:02d}' in video['image_ids'] for i in range(10))
    (ROOT/'Gemini_Reviews_KO.md').write_text(''.join(sections),encoding='utf-8')
    write('05_Validation/review_audit.json',records)
    return records


def package():
    """Publish conclusions that distinguish implementation possibility, current results, and unknown source details."""
    records=collect_reviews()
    make_reference_map()
    preserved=read('05_Validation/input_hashes.json')
    for item in preserved:
        assert digest(Path(item['path']))==item['sha256']
    experiments=read('05_Validation/ablation.json')
    assert len(experiments)==48
    assert all(item['camera_alpha_max_difference']==0 for item in experiments)
    video=read('07_Video_8_11/index.json')
    assert video['native_frames']==181
    seen_frames=set()
    for board in video['boards']:
        seen_frames.update(board['frames'])
    assert seen_frames==set(range(1,182))
    checks={'input_files_unchanged':preserved,'controlled_renders':48,'lights':3,'camera_views':2,'shader_variants':8,
            'all_diagnostic_alpha_differences':0,'numeric_checks':read('05_Validation/numeric_checks.json'),
            'video_frames':181,'video_board_coverage_complete':True,'video_boards_read_by_Argon':10,
            'native_full_frames_in_video_review':3,'outline_metric':read('05_Validation/outline_stability.json'),
            'source_algorithm_verified':False,'original_card_usage_verified':False,
            'reference_style_reached':False,'Blender_assets_modified':False,'Unity_assets_modified':False}
    write('05_Validation/final_checks.json',checks)
    decisions='''# GPT 채택·기각 및 교차 검증

## 채택한 관측/검증

- 새PNG의A/B강조 영역은 밝은 전면 턱/어두운 틈/따뜻한 작은 노출면/중간 크기 단차가 섞여 있다. 외곽의 솜털과 내부 명암 경계는 다른 디자인 문제다.
- 현재P11은 법선·캐비티·연속적 스칼라 붓결만 있고 태양 경로 차폐가 없다. 카메라 광선의 감쇠를 태양빛 자기 그림자로 바꿔 설명하지 않는다.
- 별도48대조에서V/N/톤폭의 역할은 관측됐으나V캐시 계단·세로줄/N의보로노이 다각형이 남는다. 원리 구성요소 작동과 목표 화풍 달성은 별도 판정이며 후자는 미달이다.
- 8–11초181원본프레임 보드10장과3원본프레임을 Gemini가 열람했다. 8.6–8.85초의교차페이드와이후3D시점변화는구분한다.

## 보류/기각한 모델 해석

- “선택선이1픽셀도안변한다”: 기각. 영상색상마스크 비교는완전일치하지않는다. 압축/AA/미세시점/선별오류가섞여원인확정도못한다. 거시적외곽유사성과가시디테일변화의관측만보존한다. 이관측만으로정점이안변했다/셰이더만변했다는결론도금지한다.
- “Shading Dimensionality0.47이법선평탄화비율이다”, “SelfOcclusion이실제Tsun이다”: 원본그래프가없으므로미확인. UI이름/숫자는입력존재증거다.
- “원본은곡면패치를기와처럼배치하고알파로사각단면을완전히없앴다”: 구현후보가설로만보존. 카드/메시패치/알파헐/볼륨을구분할수없고전체얇은면노출도검증안됐다.
- “기존카드는균일크기/코어노멀전달이없었다”: 실제V3코드와맞지않는다. 기존도크기0.82–1.25m분산과코어노멀/AO전달을했다. 돌출0.10–0.24m,틸트35–55°,개별퍼프노멀32%,이진클립은실제조건이다. 어느요소가수풀인상의주원인인지추가분리실험없이는확정안한다.
- “하프램버트/업랩이물리간접산란이다”: 기각. 이실험에서는예술적바이어스다. NdotL도구름의물리산란법칙이아닌표면대리셰이딩이다.
- “불규칙한그림자가생겼으니목표달성”: 기각. 격자·자갈형패치도불규칙해보일수있다.

## 구현 범위

새레퍼런스관측·영상분석·읽기전용P11데이터의독립GPU진단만수행했다. 실제Blender/Unity에진단을도입하지않았고기존에셋은해시로보존을확인했다. 신규코드는진단셰이더/실행·검증·자료제작뿐이다. 기존Renderer에는별도진단셰이더경로를받는선택인자만추가했고기본경로는그대로다.
'''
    (ROOT/'implementation_decisions.md').write_text(decisions,encoding='utf-8')
    (ROOT/'REPORT_KO.md').write_text('''# 세부 명암·2D 회화 인상의 생성 원리 — 엄격 검증

2026-11-06. **재사용 가능한 구성요소의 실행 가능성과 빛 반응은 확인했지만, 현재P11이 새 레퍼런스 수준을 달성했다는 판정은 내릴 수 없다.** 원본이 사각 플레인/곡면 패치/알파 헐/볼륨 중 어떤 조합인지도 미확정이다. 구도/색 위치를 따라 그리거나 원본노드를 복원했다고 주장하지 않는다.

## 1. 먼저 바로잡을 점

이전 P11 평가의 “조건부 추천”은 P10 대비 후보 가치에 대한 말이었다. 이번처럼 '어느 조각이 왜 밝아지고 명암 경계가 왜 쪼개지는가'를 기준으로 보면 P11은 미충족이다. 전체 유사성으로 사용자의 요구를 대체하면 안 된다.

“일반 조명이라면 그림자가 매끈해야 한다”는 전제는 매끈한 구면, 저주파 법선, 단순한 빛 조건에서만 맞는다. 중간 크기 요철, 정면과 뒷면, 빛 차폐가 불규칙하면 일반 조명에서도 명암이 쪼개진다. 회화성에는 조각을 어떤 위계와 색면으로 묶는가가 추가된다.

## 2. 빨간 강조 영역을 디자인 요소로 분리

![디자인 영역](02_Analysis/Reference_design_regions.png)

| 화면에서 보이는 요소 | 밝아지거나 어두워지는 원인 후보 | 필요한 파이프라인 데이터 |
|---|---|---|
| 전면으로 나온 밝은 턱, 바로 뒤 어두운 홈 | 앞쪽면이 태양을 향함 + 뒤쪽으로 가는 빛이 다른 덩어리에 막힘 | 중간 크기 형상/밀도,방향장,태양 경로 가시성 |
| 밝은 영역 속 쐐기형·다각형 어두운 조각 | 국소뒷면/중간단위차폐/패치법선/명암매핑 | 패치 또는군집 단위방향과가시성 |
| 그늘처럼 보이는 화면 영역의 작은 크림색 섬 | 그늘 뒤쪽과 다른 앞쪽노출면일수있음. 간접광·다중산란·미술적보정도후보 | 깊이/중첩관계,직사광/간접기여 분리 |
| 둥근 그라데이션 대신 짧고 넓은 단차 | 패치 내부 명암을 묶고 패치 사이 전이를 짧게함 | 패치ID/지지영역/공유조명값,톤전이폭 |
| 넓은 청보라 암부에 일부 디테일만 남음 | 개별 요철의모든밝기를그리지않고큰값영역으로그룹화 | 큰차폐/음영장과선택적디테일마스크 |
| 하늘 경계의 짧은 보풀 | 내부색면과다른밀도/피복도전이 | 실제밀도또는알파/피복도장 |

**같은 화면의 그늘 안이라고 모두 같은3D그림자에 들어 있는 것은 아니다.** 앞쪽으로 튀어나와 빛을 받는 조각이 뒤의 어두운 로브에 투영돼 보일 수 있다. 반면 진짜태양빛이완전히막힌점에서는법선만돌려직사광을복구할수없다. 그때밝기를주려면간접산란/다른광원/명시적스타일규칙이필요하다.

물리적투과율은 `T_sun(p)=exp(-integral sigma_t(p+sL) ds)`다. 태양경로투과율과카메라경로투과율은다른적분이다. [PBRT의Transmittance설명](https://www.pbr-book.org/4ed/Volume_Scattering/Transmittance)은이구분과빛차폐를설명한다. 볼륨물리조명은입사/출사방향의위상함수를쓰며표면법선을필수로쓰지않는다. 여기서NdotL은회화성제어를위한대리모델이다. [PBRT Phase Functions](https://www.pbr-book.org/4ed/Volume_Scattering/Phase_Functions)

## 3. 3D인데 2D 그림처럼 읽히는 이유

원본의 회화 인상은 **깊이를 유지하면서 묘사 규칙을 그림처럼 정리한 결과**로 해석할 수 있다. 큰 청보라 음영이 여러 로브를 가로질러 묶이고, 중간 크기 붓조각에서 값이 끊기며, 명암 경계와 돌출부에 디테일이 선택적으로 집중된다. 단단한 내부 엣지와 솜털 같은 외곽 엣지가 공존한다.

우리 P11은 각 공 모양 로브마다 연속적인 NdotL과 캐비티가 되풀이돼 작은 구를 설명하는 그라데이션이 많다. 길고 부드러운 스칼라 붓결은 그 밑의 구면 명암을 숨기지 못한다. 이미 발광 기반 아트 라이팅이므로 'PBR 광택을 끄면 2D가 된다'는 설명도 맞지 않는다. 형상 위계, 큰 명암 그룹, 붓 영역 단위의 음영 설계가 함께 달라져야 한다.

`Shading Dimensionality`라는입력은이런조형감을조절할의도가있다는정황이지만,0.47이정확히어떤법선혼합/명암식이라는뜻인지는원본그래프없이모른다.

## 4. 플레인을 썼다면 왜 우리 결과는 수풀이었나

원본의플레인사용은가능성이남아있지만미확정이다. 평면/곡면패치의역할은'눈에보이는독립잎'일수도,'여러3D덩어리가공유하는빛을운반하는붓피복영역'일수도있다. 같은플레인이라도패치크기·기울기·돌출·겹침·가시성·공유노멀·광역음영에따라결과가달라진다.

실제 V3는 600쿼드, 폭 0.82–1.25m, 틸트 35–55도, 돌출 0.10–0.24m, 코어 노멀에 개별 퍼프 노멀 32% 혼합, 이진 알파 클립이었다. **우리도 이미 코어 노멀/AO 전달을 했다.** 따라서 '원본은 노멀 전달을 했고 우리는 안 했다'거나 '우리는 완전히 같은 크기 카드만 썼다'고 설명하면 틀린다. 들린 큰 판과 개별 퍼프 음영 및 교차가 독립 물체로 읽히는 것은 원인 후보지만 기여도는 별도 대조가 필요하다.

원본이카드기반이라면시험할원리는'카드를더붙이기'보다군집조명공유,짧고넓은패치,곡면/기와식가림,조명과실제면법선분리,실루엣밖으로튀는조각억제다. 이들을원본사용기법으로확정하지않는다. **커스텀노멀은빛을바꿀뿐실제평면교차/깊이문제를없애지않고,알파도자동으로면교차를융합하지않는다.** 이번에는플레인재도입을진행하지않았다.

## 5. 주황색 선과 보이는 구름 테두리의 차이

사용자이미지는주황선이하늘쪽허공과안쪽구멍에걸쳐있고,가시구름보다각진선분으로이어진다. 이는**선택/지원기하의범위와최종렌더의가시범위가다를수있다**는정황이다.

- 메시의일부를재질알파/침식으로지움: 가능.
- 곡면/다수패치에브러시마스크를씌움: 가능.
- 밀도또는광학효과가들어간컨테이너: 가능.
- 따라서사각플레인이라고확정: 불가.
- 따라서VDB라고확정: 불가.
- 원본입력메시선인지평가된GN출력선인지/정확한선택패스: 이자료만으로미확정.

![외곽과가시디테일](07_Video_8_11/Outline_vs_Appearance.png)

8.00–8.583초에는대체로비슷한주황지지외곽안에서가시디테일이달라진다. 하지만Gemini의'주황선1픽셀도안변함'주장은채택하지않았다. 실제영상색상마스크는일치하지않으며,색상추출/압축/AA/미세시점/형상변화의기여를이측정만으로분리못한다. 내부정점은외곽이비슷해도변할수있어'셰이더만변했다'는증거도아니다.

## 6. 영상8–11초에서확인한것

원본은1920×1080/60fps다. **8.000–11.000초181프레임전부를추출해보드10장으로검토했고,3개선택프레임은원본해상도로추가검토**했다. 전부를개별최대해상도로읽었다는뜻은아니다.

| 구간 | 관측 | 증거의 한계 |
|---|---|---|
|8.000–8.583초|Cloud_Assets_015의고정에가까운뷰,Cloud Noise입력/가시디테일변화|원본노드없이어느데이터가변했는지확정불가|
|약8.600–8.850초|Cloud_Assets_015와Stylized_Cloud_Gen화면이겹치는교차페이드|하나의3D물체가연속변형되는장면아님|
|약8.867–9.483초|다른구름화면에서뷰포트회전/확대|객체/프리셋/설정이앞구간과같다는통제비교아님|
|9.500–11.000초|기즈모방향과로브가림이변하고앞뒤밝은면이서로가려짐|3D공간배치를지지. 모든각도·빌보드없음·카드없음을입증하지않음|

이좁은구간에서는노골적인종이단면이뚜렷하게드러나지않고회화적표면이유지된다. 따라서화면고정그림1장만보여준다고설명하기는어렵지만,3D에배치된카드/곡면패치/빌보드구성까지배제할수는없다. '뷰포트회전'을실제렌더Camera오브젝트회전으로단정하지않는다. [원본영상8초](https://www.youtube.com/watch?v=QyhDqCu4ERU&t=8)

## 7. 실제로보인제어와구현가능한노드를구분

영상오른쪽은**Geometry Nodes모디파이어의노출입력UI**이며내부그래프가아니다. 읽히는제어는AutoFill Mesh/Animation,Cloud Density,Scale-Min/Max,Cloud Noise,Cloud Sharpness,Cloud Seed,Highlight/Shadow색,Self Occlusion,Shading Dimensionality,Shadow Intensity등이다. 입력이름은수식/노드구조의증거가아니다.

공식문서는메시를GN모디파이어로변환하고UI에서그룹입력을조절하는워크플로와Eevee지원을명시한다. 'real volume'이라는제품표현만으로수학적인밀도볼륨/OpenVDB를확인한것은아니다. 현재제품의V2flat-paint는기존V1회화형과별도시스템이라고설명하므로둘을섞지않는다. [공식문서](https://superhivemarket.com/products/cloud-paint/docs), [제품의V1/V2구분](https://superhivemarket.com/products/cloud-paint)

다음은**우리가새로설계할때사용가능한기능후보**이며원본노드목록이아니다.

| 역할 | Geometry Nodes 후보 | Shader/렌더링 후보 |
|---|---|---|
|큰형태와분포|Distribute Points on Faces,Instance on Points,Scale/Rotate Instances,Set Position|밀도/형태입력재사용|
|패치방향과공유음영|Normal,Capture/Store Named Attribute,Sample Nearest Surface,Align Rotation to Vector,Set Mesh Normal|전달받은군집방향으로조명계산|
|카드/곡면붓의가시영역|Mesh Primitive/Curve to Mesh,Set Material,필요시Realize Instances|Image Texture/Noise,UV/Object좌표,Color Ramp,Transparent/Mix Shader 또는Alpha|
|톤과그룹화|패치ID/앵커/군집자료전달|NdotL또는BSDF조명→Shader to RGB→Map Range/Color Ramp같은NPR경로|
|볼륨경로를고르면|Mesh to Volume/Points to Volume,Volume데이터와그리드|Density/VolumeInfo와볼륨셰이더,별도의빛경로차폐근사|

Set Mesh Normal은Blender4.5에서GN에추가된기능이다. [Blender4.5공식변경사항](https://developer.blender.org/docs/release_notes/4.5/geometry_nodes/) Shader to RGB는Eevee의NPR구현후보지만'Eevee전용제품이므로반드시이노드씀'이라는결론은내리지않는다. [Blender공식노드설명](https://docs.blender.org/UATEST/manual/en/dev/render/shader_nodes/color/shader_to_rgb.html)

## 8. 재사용 파이프라인 제안

```mermaid
flowchart TD
    A[3D 큰 형상과 중간 크기 군집] --> B[로컬 패치 ID·지지영역·방향·법선]
    A --> C[태양 경로 차폐·주변광 입력]
    B --> D[패치와 큰 군집 단위 조명]
    C --> D
    D --> E[큰 명암 그룹화와 팔레트]
    B --> F[짧고 넓은 불규칙 전이 마스크]
    E --> G[회화적 내부 색면]
    F --> G
    A --> H[별도 밀도·피복도·광학 경계]
    G --> I[깊이와 투과율을 유지한 합성]
    H --> I
```

직사광대리모델을쓴다면 `D_i(p,L)=V_sun(p,L)*max(dot(N_i,L),0)`처럼**방향반응과가림을별도입력**으로둔다. 이후주변광/스타일바이어스를별도항으로넣고,패치·군집별로조명값을묶은다음팔레트와전이형상으로명암경계를만든다. 이는제안식이며원본코드나물리볼륨산란식이아니다.

마스크는아무곳에흰색을더하는무늬가아니라'어느영역이같은붓조각이며어디서값이바뀌는가'를정의해야한다. 큰암부의모든요철에하이라이트를재생성하지않도록큰차폐/명암그룹이국소반응을제어해야한다. 밀도/피복도는별도경로로유지해내부의단단한붓경계와솜털외곽을동시에가질수있게한다.

## 9. 실제진단실험과엄격한판정

P11의동일한축소밀도(.0495m),카메라2개,시드고정,태양방향3개에서8구성=**48개렌더**를만들었다. 구도맞춤/레퍼런스색위치베이크는없다. 기존Blender/Unity에적용하지않은독립진단이다.

| 대조 | 무엇을확인했나 | 목표수준판정 |
|---|---|---|
|무브러시기준→태양가림만|기존P11에없는큰빛차폐가생김|격자·계단·세로줄이남아미달|
|무브러시기준→패치법선만|같은로브에방향이다른밝고어두운조각생김|보로노이/자갈형큰다각형이므로미달|
|패치법선→법선+가림|국소조각방향과상류차폐가별도로작용|화풍목표미달|
|조합→짧은톤전이|기존신호의경계를더선명하게만듦|기저아티팩트도증폭됨|
|톤전이만|형상신호없이램프만좁혀서는원하는붓영역이안생김|미달|
|조합→타원전이마스크|작은경계형상변조|기저다각형/줄무늬를해결못함|
|같은필드에서태양3방향|밝은면과가림이광원에따라달라짐|세조건의원리확인,일반시점/애니메이션인증아님|

[기능별근접대조](03_Experiments/Ablation_Close.png), [광원반응대조](03_Experiments/Light_Response.png). 이그림은불합격진단을포함하며새에셋완성본으로제시한것이아니다.

### 수치확인

- 48렌더사이카메라알파차이는0이다. 조명실험중밀도/외곽데이터를변경하지않았다.
- 실제밀도를태양쪽으로적분한광학두께캐시112×67×98를사용했다. CPU96지점대조의tau최대오차는약0.01475였다. 이는half저장/적분정밀도범위의대조이며모든점수렴·원본광수송정확도를뜻하지않는다.
- 읽기쉬운진단을위해셰이더는실제투과율exp(-tau)대신**exp(-0.28tau)**를사용했다. 이것은명시적인미술적압축이며물리적인다중산란계산이아니다.
- 새진단의기존P11대조군은기존셰이더와floatRGBA최대차이약1.79e-7이다. 새분기추가후연산차이규모로기록하며정확한0이라고표현하지않는다.
- 실제게임GPU예산/캐시갱신비용/카메라관통/날씨/다중구름/형태변형은검증하지않았다.

**구성요소실행과세광원에서의역할은확인했다. 레퍼런스수준의조각형회화명암은아직실증하지못했다.** 조합이얼룩덜룩해졌다는이유로목표를달성했다고평가하지않는다.

## 10. 다음구현을합격으로부를조건

1. 형상/카메라/시드를고정하고빛을돌릴때같은패치의명암이일관되게반응할것.
2. 정상적으로노출된작은면과진짜완전차폐영역을구분하고,노멀변조가가려진곳에이유없는직사광을만들지않을것.
3. 중간크기명암조각이생기되보로노이자갈·격자·수풀·빗살로변하지않을것.
4. 넓은암부는하나의값그룹으로남고모든작은공에독립적하이라이트가재발생하지않을것.
5. 내부톤경계를조정해도외곽투과율은독립적으로보존되고,시점변화/중첩에서판교차·팝핑·붙은무늬처럼미끄러짐이노출되지않을것.

마지막조건의일반적통과는이번3개이산광원실험만으로확인할수없다. 원본과동등한제작원리를검증하려면원본.blend/노드또는와이어프레임·단색재질·알파/깊이·법선패스를분리한추가자료가필요하다.

## 기록

Gemini구독 `gemini-4-argon-high`로레퍼런스분해/진단평가/영상검토3회를수행했다. 모든선택이미지완료읽기와모델을감사했다. 영상선택선불변·원본노멀평탄화·기와형패치배치등일부강한모델주장은GPT가보류/기각했다. 상세내용은 [implementation_decisions.md](implementation_decisions.md),원문은 [Gemini_Reviews_KO.md](Gemini_Reviews_KO.md)에있다. 기존P11.blend/VDB/runtimeNPZ해시는작업전후일치한다.
''',encoding='utf-8')
    contract={'target':'Light-responsive painterly patch shading with soft optical boundary, not composition matching',
              'components':['mesoscale_shape','patch_support_and_ID','patch_or_cluster_normal','sun_visibility','large_value_grouping','palette_and_edge_width','optical_alpha'],
              'proven':'Components execute in an independent fixed-density renderer and respond across3discreteSun directions',
              'not_proven':['reference_quality','source_algorithm','source_plane_usage','time_stability','game_performance','original_GN_topology'],
              'current_P11_status':'Does not satisfy the new detailed-lighting criterion',
              'diagnostic_status':'needs_revision: grid/vertical artifacts and Voronoi/facet-like patches',
              'required_tests':['light_direction_response_at_fixed_shape','occlusion_and_normal_orthogonal_ablation','medium_patch_quality_without_grid_or_bush','large_shadow_value_grouping','opacity_and_view_consistency']}
    write('02_Analysis/design_contract.json',contract)
    source=ROOT/'06_Source'
    for name in ['analyze_lighting_mechanism.py','test_lighting_mechanism.py','validate_lighting_mechanism.py','inspect_cloudpaint_motion.py','check_cloudpaint_outline.py','report_lighting_mechanism.py','run_painterly_trial.py','review.py','cli-lock.json','review.schema.json']:
        shutil.copyfile(HERE/name,source/name)
    for name in ['SHARED_GOALS_KO.md','REVIEW_PROTOCOL_KO.md']:
        shutil.copyfile(HERE.parents[1]/'Docs/GeminiVisualReview'/name,source/name)
    files=[]
    for path in sorted(ROOT.rglob('*')):
        if path.is_file() and path.name not in ['manifest_sha256.json','delivery_check.json']:
            files.append({'path':path.relative_to(ROOT).as_posix(),'bytes':path.stat().st_size,'sha256':digest(path)})
    write('manifest_sha256.json',{'files':files})
    mismatches=[f['path'] for f in files if digest(ROOT/f['path'])!=f['sha256']]
    write('delivery_check.json',{'checked_files':len(files),'mismatches':mismatches,'total_bytes':sum(f['bytes'] for f in files)})
    assert not mismatches
    print(json.dumps({'reviews':len(records),'video_frames':181,'diagnostic_renders':48,'files':len(files),
                      'assets_preserved':True,'reference_style_reached':False,'mismatches':mismatches},ensure_ascii=False))


if __name__=='__main__':
    package()
