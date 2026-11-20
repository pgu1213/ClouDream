"""Compare unchanged Blender/Unity pixels and ask subscription Argon High about rendering transfer only."""

from pathlib import Path
import json
import shutil
import sys
import numpy as np
from PIL import Image, ImageDraw, ImageFont

ROOT = Path('D:/AI/Codex/CloudUnityTransfer_2026-11-11')
SOURCE = Path('D:/AI/Codex/CloudShapeSuite_2026-11-11')


def fit(path, width, height):
    """Fit actual complete captures on comparison boards without repainting or warping pixels."""
    image = Image.open(path).convert('RGB')
    image.thumbnail((width, height), Image.Resampling.LANCZOS)
    output = Image.new('RGB', (width, height), '#152131')
    output.paste(image, ((width - image.width) // 2, (height - image.height) // 2))
    return output


def analyze():
    """Measure all matched orthographic views and the new perspective control in original resolution."""
    records = []
    cases = []
    for identifier in ['S02', 'M01', 'L02']:
        for view, sun in [('Front', 0), ('Close', 0), ('Side', 0), ('Front', 3)]:
            cases.append((identifier, view, sun))
    cases.append(('M01', 'Perspective', 0))
    for identifier, view, sun in cases:
        label = identifier + '_' + view + '_L' + str(sun)
        blender = ROOT / '01_Reference' / ('Blender_' + label + '.png')
        if view != 'Perspective':
            shutil.copy2(SOURCE / '02_Renders/R2_WORLD' / (label + '.png'), blender)
        unity = ROOT / '03_Captures' / ('Unity_' + label + '.png')
        before = np.asarray(Image.open(blender).convert('RGB'), dtype=np.float32)
        after = np.asarray(Image.open(unity).convert('RGB'), dtype=np.float32)
        assert before.shape == after.shape
        foreground = np.max(np.abs(before - before[0, 0]), axis=-1) > 5
        delta = np.abs(before - after)
        evidence = json.loads(unity.with_suffix('.json').read_text())
        assert evidence['samples'] >= 128 and evidence['width'] == 1024 and evidence['height'] == 820
        records.append(dict(id=identifier, view=view, sun=sun, blender=str(blender), unity=str(unity),
            mean_full_rgb=float(delta.mean()), mean_cloud_rgb=float(delta[foreground].mean()),
            percentile95_cloud=float(np.quantile(delta[foreground], .95)),
            percentile99_cloud=float(np.quantile(delta[foreground], .99)), maximum_rgb=float(delta.max()),
            cloud_pixels_over16=float(np.mean(np.max(delta[foreground], axis=-1) > 16)),
            captured=evidence, metric='Absolute encoded8bitRGB channel differences, foreground from Blender background difference>5; not alpha identity or physical light validation'))
    (ROOT / '05_Validation/pixel_comparison.json').write_text(json.dumps(records, indent=2))
    font = ImageFont.truetype('C:/Windows/Fonts/arial.ttf', 24)
    small_font = ImageFont.truetype('C:/Windows/Fonts/arial.ttf', 18)
    for view, sun, filename in [('Front', 0, 'Blender_Unity_Front.jpg'), ('Close', 0, 'Blender_Unity_Close.jpg'),
                                ('Side', 0, 'Blender_Unity_Side.jpg'), ('Front', 3, 'Blender_Unity_NewSun.jpg')]:
        board = Image.new('RGB', (1600, 2050), '#111c29')
        draw = ImageDraw.Draw(board)
        draw.text((16, 8), 'BLENDER EEVEE / reference', font=font, fill='white')
        draw.text((816, 8), 'UNITY HDRP / actual 3D Play render', font=font, fill='#f3d4a5')
        for row, identifier in enumerate(['S02', 'M01', 'L02']):
            record = next(item for item in records if item['id'] == identifier and item['view'] == view and item['sun'] == sun)
            y = 55 + row * 660
            board.paste(fit(record['blender'], 790, 632), (5, y + 23))
            board.paste(fit(record['unity'], 790, 632), (805, y + 23))
            draw.text((15, y), identifier + ' / ' + view + ' Sun' + str(sun), font=small_font, fill='#bdd1e6')
            draw.text((815, y), 'cloud RGB MAE ' + format(record['mean_cloud_rgb'], '.3f') + ' /255', font=small_font, fill='#bdd1e6')
        board.save(ROOT / filename, quality=96)
    row = records[-1]
    board = Image.new('RGB', (1600, 730), '#111c29')
    draw = ImageDraw.Draw(board)
    draw.text((16, 8), 'ACTUAL PERSPECTIVE CAMERA / Blender vs Unity / same M01 fields and lens', font=font, fill='white')
    board.paste(fit(row['blender'], 790, 632), (5, 70))
    board.paste(fit(row['unity'], 790, 632), (805, 70))
    board.save(ROOT / 'Blender_Unity_Perspective.jpg', quality=96)
    print([(item['id'], item['view'], item['sun'], round(item['mean_cloud_rgb'], 3)) for item in records])
    return records


def prepare_review(records):
    """Freeze 26 raw images and the exact Unity/Blender contracts for visual engine-transfer evaluation."""
    sys.path.insert(0, str(Path(__file__).parents[1] / 'GeminiReview'))
    import review
    images = []
    for item in records:
        label = item['id'] + '-' + item['view'] + '-L' + str(item['sun'])
        images.append(dict(id='B-' + label, path=item['blender'], role='primary-user-reference', view=item['view']))
        images.append(dict(id='U-' + label, path=item['unity'], role='actual-unity-play-transfer', view=item['view']))
    request = dict(revision='Blender-R2-WORLD-to-Unity-HDRP-3D-volume-transfer', project='D:/Dev/testCloud', shared_reference_ids=[],
        capture_conditions=dict(source='CloudShapeSuite R2_WORLD, Blender5.2.3 EEVEE Standard exposure0',
            unity='6000.6.7f1 HDRP17.6 D3D12 Linear, isolated CloudVolumeTransferTest scene,1024x820 normal GameView',
            runtime='Six real Texture3D fields per asset, full GPU camera-ray integration of separate fine/proxy moments; no Blender rendered image/card as runtime asset',
            compositor='Temporal averaging of raw moments before the same WarmShoulder ramp; after-postprocess HDRP pass with explicit exposure/postprocess disabled for matched reference',
            sampling='640 ray samples,128 progressive frame samples per still; resets on camera/asset/sun changes. No moving-camera TAA or game GPU performance claim.',
            poses='Front/Close/Side orthographic and new Sun3 for three classes, plus matched M01 perspective camera',
            play_evidence=json.loads((ROOT / '05_Validation/play_capture_batch.json').read_text()),
            pixel_metrics=records,
            limitations='Static baked sunlight directions; reference-only full-camera background output. Terrain/opaque-depth integration is not implemented; no normal HDRP dynamic-light, mutual-cloud-shadow or production performance guarantee.'),
        images=images,
        question='''한국어. 사용자는 방금 만든 Blender 그래픽이 Unity로 그대로 옮겨지는지 실제시험을 요청했다. 지금단계는Unity이식허용이며기존문서의이전Blender-only단계를현재금지로해석하지말라.
        소형S02/중형M01/대형L02를같은셰이더와원본밀도/법선/차폐필드로실제이식했다. 각케이스B=Blender실제렌더, U=Unity의실제PlayGameView다.26원본을모두실제로읽고대응쌍만비교하라.
        이전CloudPaint목표와의차이는이미알고있는원본자체한계이다. 이번핵심은Unity에서추가된퇴행/차이와유지된디자인요소다. 원본보다구름모양이나명암이좋아야한다는새목표를만들지말라.
        1) 세크기군의큰2D붓면, 따뜻한양부/청보라음부,솜털외곽/미세갈필이Blender대비어떻게옮겨졌나?
        2) 근접/측면/새광원/실제원근카메라에서도추가된형태뒤틀림,회색화,반점,오클루전소실,분리된픽셀/경계노이즈가있는가?
        3) 픽셀완전일치는아니지만시각적그래픽이식이성공/부분성공/실패중무엇인지summary에서명확하게판단. 실제observed차이만우선지적하고원인가설과구분하라.
        4) 정상Play프레임과정지128샘플로그는있지만실시간움직임TAA/성능/내부비행/지형깊이합성/임의Unity광원합격은금지. 기존일부defects가양쪽같으면이식회귀라고하지말라. 핵심findings4개이하, 남은엔진차이와게임통합한계구분.''')
    path = ROOT / '04_Evaluation/request.json'
    path.write_text(json.dumps(request, ensure_ascii=False, indent=2), encoding='utf-8')
    packet = review.prepare(ROOT / '04_Evaluation', path)
    (ROOT / '04_Evaluation/packet.txt').write_text(str(packet))
    print(packet)


if __name__ == '__main__':
    values = analyze()
    prepare_review(values)
