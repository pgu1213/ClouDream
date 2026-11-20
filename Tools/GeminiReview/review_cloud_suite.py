"""Freeze shape-transfer evidence for subscription Argon High visual review."""

import json
import sys
from pathlib import Path
from PIL import Image, ImageDraw, ImageFont
from cloud_suite_config import ROOT, R5, STYLE, SUNS, style_hash
import review


def fit(path, width, height):
    """Place a complete unchanged render on a labeled evidence board."""
    image = Image.open(path).convert('RGB')
    image.thumbnail((width, height), Image.Resampling.LANCZOS)
    output = Image.new('RGB', (width, height), '#14202b')
    output.paste(image, ((width - image.width) // 2, (height - image.height) // 2))
    return output


def sources_board():
    """Show different source topologies and proportions before evaluating the painterly shader."""
    font = ImageFont.truetype('C:/Windows/Fonts/arial.ttf', 20)
    ids = ['S01', 'S02', 'S03', 'M01', 'M02', 'M03', 'L01', 'L02', 'L03', 'T01', 'C00']
    board = Image.new('RGB', (1600, 1000), '#14202b')
    draw = ImageDraw.Draw(board)
    draw.text((12, 6), 'INPUT GEOMETRY / normalized framing; dimensions labeled in world metres', font=font, fill='white')
    for index, key in enumerate(ids):
        x = index % 4 * 400
        y = index // 4 * 320 + 35
        data = json.loads((ROOT / '07_Data' / key / 'source.json').read_text())
        board.paste(fit(ROOT / '02_Renders/Sources' / (key + '.png'), 395, 285), (x, y + 26))
        draw.text((x + 8, y), key + ' ' + data['label'] + ' / ' + str(data['world_extent']) + 'm', font=font, fill='#efd2a2')
    path = ROOT / '08_Record/Source_Shapes.jpg'
    board.save(path, quality=95)
    return path


def side_light_board(revision='R1'):
    """Include cavity/overhang side views and multiple physical sun directions in one contact sheet."""
    font = ImageFont.truetype('C:/Windows/Fonts/arial.ttf', 20)
    cases = []
    for key in ['M02', 'L01', 'L03']:
        cases.extend([(key, 'Side', 0), (key, 'Front', 1), (key, 'Front', 2)])
    cases.extend([('M03', 'Side', 0), ('T01', 'Side', 0), ('C00', 'Side', 0)])
    board = Image.new('RGB', (1600, 1050), '#14202b')
    draw = ImageDraw.Draw(board)
    draw.text((12, 5), revision + ' / other views and freshly baked sun directions', font=font, fill='white')
    for index, (key, view, sun) in enumerate(cases):
        x = index % 4 * 400
        y = index // 4 * 340 + 30
        path = ROOT / '02_Renders' / revision / (key + '_' + view + '_L' + str(sun) + '.png')
        board.paste(fit(path, 395, 316), (x, y + 24))
        draw.text((x + 8, y), key + ' ' + view + ' Sun' + str(sun), font=font, fill='#efd2a2')
    path = ROOT / '08_Record/Sides_Lights.jpg'
    board.save(path, quality=95)
    return path


def packet(stage):
    """Declare exact evidence and unverified limits instead of requesting blanket quality guarantees."""
    images = [dict(id='CloudPaint-Reference', path=str(ROOT / '01_Reference/Reference_original.png'), role='primary-user-reference', view='reference'),
              dict(id='R5-Front', path=str(R5 / '02_Renders/Trials/C_WarmShoulder_Front_L0.png'), role='previous-style-baseline', view='Front'),
              dict(id='R5-Close', path=str(R5 / '02_Renders/Trials/C_WarmShoulder_Close_L0.png'), role='previous-style-baseline', view='Close')]
    if stage == 'pre':
        images.append(dict(id='Source-Shapes', path=str(sources_board()), role='actual-input-geometry-only', view='source-contact'))
        for key in ['S02', 'M03']:
            for view in ['Front', 'Close']:
                images.append(dict(id=key + '-' + view, path=str(ROOT / '02_Renders/R1' / (key + '_' + view + '_L0.png')),
                                   role='actual-initial-generalized-baker', view=view))
        question = '''한국어 사전 교차 분석. 사용자는 소/중/대 다양한 구름에서도 R5 스타일이 유지되고 특정 구름 모양에 하드코딩된 구현이 아니길 원한다.
        GPT는9개새구름+외부Suzanne+기존형태재생성대조의11개입력을만들었고, 먼저리본S02와구멍있는M03을실제로새베이크했다.
        구현이전문제: 고정중심(0,0,4.2), 고정붓개수, 이전메시그림자재사용우려. 이번엔 정규화된메시SDF의local/broad Gaussian gradient로법선을구하고, 실제표면적에비례한붓밀도(큰3.75/작은7.5개/정규면적), 같은PNG/팔레트/대비수식을전형태에적용했다.
        모든메시의밀도와태양차폐를새로계산한다. 최장축10 canonical단위에서생성후실제크기3~32m로배치하고density/emission을1/scale보정해광학스타일일관성을시험한다.
        광원NdotL은공급벡터를쓰지만차폐는방향별베이크다. 3기존방향+새4번째방향을시험하며임의방향도재베이크함수입력으로받을수있다. 실시간자유조명보장이아니다.
        현재두형태가R5화풍을옮겼는지, 흔들릴수있는비율/구멍/얇은형태/극단크기및음영가드레일을정리하라. '어떤메시든품질보장'선언금지. 최종평가에서반드시볼항목을3개로좁혀제안. 원인관찰구분, 코드작성금지.'''
    else:
        capture_revision = 'R1'
        if stage == 'final':
            capture_revision = 'R2_WORLD'
        side_light_board(capture_revision)
        for key in ['S01', 'S02', 'S03', 'M01', 'M02', 'M03', 'L01', 'L02', 'L03']:
            images.append(dict(id=key + '-Front', path=str(ROOT / '02_Renders' / capture_revision / (key + '_Front_L0.png')),
                               role='actual-unmodified-shared-style-shape', view='Front'))
        for key in ['S02', 'M01', 'M03', 'L01', 'L03', 'T01', 'C00']:
            images.append(dict(id=key + '-Close', path=str(ROOT / '02_Renders' / capture_revision / (key + '_Close_L0.png')),
                               role='actual-common-rule-closeup', view='Close'))
        for key in ['S01', 'M02', 'L02', 'M03']:
            images.append(dict(id=key + '-NewSun', path=str(ROOT / '02_Renders' / capture_revision / (key + '_Front_L3.png')),
                               role='actual-heldout-sun-direction', view='FrontSun3'))
        images.append(dict(id='T01-ForeignMesh', path=str(ROOT / '02_Renders' / capture_revision / 'T01_Front_L0.png'), role='actual-foreign-mesh-stress', view='Front'))
        images.append(dict(id='Sides-Lights', path=str(ROOT / '08_Record/Sides_Lights.jpg'), role='actual-other-views-and-lights-contact', view='contact'))
        question = '''한국어 엄격한형태전이평가. 소형3종/중형3종/대형3종과외부Suzanne/이전형태를모두동일코드/PNG/팔레트/붓면밀도/크기규칙으로베이크했다. 개별자산별미술보정은없고style_sha256하나로고정했다.
        소형은3~4m, 중형9~12m, 대형22~32m이며이미지는최장축기준정규프레이밍이므로화면크기가같다. 실제월드크기가같다는뜻은아니다.
        1) 각크기군과리본/분리조각/탑/앤빌/구멍/다중셀/넓은층/아치에서큰2D명암면,따뜻한양부와청보라음부,솜털경계가같은화풍으로읽히는지평가. 소/중/대중하나만좋아보이는종속성이있는지명시.
        2) 얇거나오목한부분의닫힘/검은틈/경계강조/표면스티커,깊은음부편평함,과한구슬/반점등취약형태를실제위치로지적.
        3) 새로운Sun3은태양방향을새로입력하고차폐를각메시에서실제재베이크했다. 라이팅반응이그림에고정됐다는시각적증거가있는지또는변화하는지평가. 네방향만으로모든광원품질보장금지.
        기존R5형태와다른모든입력에같은방법이동작하는것과동일품질보장은구별하라. 균일스타일이관찰돼도임의토폴로지/실시간/GPU/성능합격은금지.
        그대로공유할규칙과전체형태에공통으로고칠규칙을구분해핵심findings5개이하. 특정자산에만예외코드를추가하라는제안은피하고실패범위를정직히기록. summary에9구름개별간단판정과가장취약한형태1개명시. 코드작성금지.'''
    request = dict(revision='Cloud-shape-suite-' + stage, project=str(ROOT), shared_reference_ids=[],
                   capture_conditions=dict(style=STYLE, style_sha256=style_hash(), sun_directions=SUNS,
                       renderer='Blender5.2 EEVEE1024x820 Standard exposure0, two isolated moment passes+R5 WarmShoulder compositor',
                       scope='Blender standalone shape transfer; Unity/large-world clouds/weather unchanged',
                       quality_limits='Finite closed orientable mesh inputs. Repaired Suzanne84 boundary edges recorded. No arbitrary mesh/light guarantee.'),
                   images=images, question=question)
    if stage == 'final':
        from cloud_suite_config import STYLE_R2, hash_for
        request['capture_conditions']['style'] = STYLE_R2
        request['capture_conditions']['style_sha256'] = hash_for('R2')
        request['capture_conditions']['renderer_correction'] = 'Final volumes explicitly WORLD density space with inverse world-scale compensation. Initial OBJECT+manual compensation double-counted scale. Only current WORLD captures are final evidence.'
        request['capture_conditions']['scale_results'] = json.loads((ROOT / '04_Validation/scale_image_comparison.json').read_text())
        for key, view in [('S02', 'Close'), ('M03', 'Front'), ('C00', 'Close')]:
            request['images'].append(dict(id=key + '-R1World-Control', role='matched-initial-policy-world-control', view=view,
                path=str(ROOT / '02_Renders/R1_WORLD' / (key + '_' + view + '_L0.png'))))
        request['question'] += '''\n이번최종자료는모두WORLD밀도공간+1/scale보정이다. 이전R2파일럿에는OBJECT모드의자동보정과수동보정중복이있었으나R1/R2쌍은동일조건이었다. 이번에는새WORLD이미지만평가하고세장R1World대조로개선을재확인하라.
        모든최종그림은R2공유두께/주축/정규화/중규모billow규칙이며자산별예외는없다. 수정된렌더설정에서도세크기군과여러위상에공통화풍이유지되는지, 가장취약한형태와남은한계를명시하라. 원래R5의구도와세부밀도는다르므로픽셀일치로화풍을판단하지말라. 공통파이프라인의실증과임의메시/임의광원의동등품질보장은구별하라.'''
    path = ROOT / '03_Evaluation' / ('request_' + stage + '.json')
    path.write_text(json.dumps(request, ensure_ascii=False, indent=2), encoding='utf-8')
    output = review.prepare(ROOT / '03_Evaluation', path)
    (ROOT / '03_Evaluation' / (stage + '_packet.txt')).write_text(str(output))
    print(output)


def adaptive_packet():
    """Compare a single global geometry-adaptive policy on thin, holed and original inputs."""
    from cloud_suite_config import STYLE_R2, hash_for
    images = [dict(id='CloudPaint-Reference', path=str(ROOT / '01_Reference/Reference_original.png'), role='primary-user-reference', view='reference'),
              dict(id='R5-Front', path=str(R5 / '02_Renders/Trials/C_WarmShoulder_Front_L0.png'), role='previous-style-baseline', view='Front')]
    for key in ['S02', 'M03', 'C00']:
        for revision in ['R1', 'R2']:
            for view in ['Front', 'Close']:
                images.append(dict(id=key + '-' + revision + '-' + view,
                    path=str(ROOT / '02_Renders' / revision / (key + '_' + view + '_L0.png')),
                    role='actual-global-policy-controlled-comparison', view=view))
            images.append(dict(id=key + '-' + revision + '-NewSun',
                path=str(ROOT / '02_Renders' / revision / (key + '_Front_L3.png')),
                role='actual-new-sun-direction', view='FrontSun3'))
    request = dict(revision='Cloud-shape-suite-adaptive-policy-control', project=str(ROOT), shared_reference_ids=[],
                   capture_conditions=dict(shared_R2=STYLE_R2, style_sha256=hash_for('R2'),
                       normalized='Same geometry, camera, palette, exposure and world dimensions; R2 changes geometry-derived fields globally',
                       changes='Thickness BVH rays; width/count and broad/local normal blend adapt to thickness; major-axis tangent alignment for anisotropic shapes; small tilt attenuates on smooth geometry; thickness-limited medium density billow.',
                       confounds='These adaptive mechanisms changed together. This is one global recipe comparison, not isolated causal proof of each mechanism.',
                       scope='Only three pilot inputs here. No arbitrary mesh/light quality or realtime guarantee.'),
                   images=images,
                   question='''한국어. 사전분석에서 지적한 리본 톱니띠/원시링반점/고정스케일 문제를고치기위해GPT가R2공통기하적응규칙을실제만들었다.
                   자산이름으로분기하거나한자산만색/광원을수정하지않았다. 메시의실제두께로붓폭/밀도/법선혼합을조정하고표면주축접선에따라붓을배향하며,매끈한곳의작은노멀흔들림을줄이고두께에제한된중간밀도변위를추가했다.
                   모든20원본을읽고 S02리본 R1대R2, M03링R1대R2, C00이전형태의R1대R2를각각개선/동등/퇴행판단. R2가리본의수직톱니띠를줄이는지, 링의구멍/내벽유지와암부반점/메시같은원호가어떤지, 기존형태스타일을크게손상하지않는지평가.
                   동일R2전체정책을남은소중대모든형태에도적용할가치가있는지판단하라. R1/R2중하나를전체적용후보로선별. 개별자산예외코드제안금지. 개선이작으면작다고하고링이도넛처럼남는사실을숨기지말것. 이전에잘됐다는이유로보장하지말것. findings4개이하.''')
    path = ROOT / '03_Evaluation/request_adaptive.json'
    path.write_text(json.dumps(request, ensure_ascii=False, indent=2), encoding='utf-8')
    result = review.prepare(ROOT / '03_Evaluation', path)
    (ROOT / '03_Evaluation/adaptive_packet.txt').write_text(str(result))
    print(result)


if __name__ == '__main__':
    if sys.argv[1] == 'adaptive':
        adaptive_packet()
    else:
        packet(sys.argv[1])
