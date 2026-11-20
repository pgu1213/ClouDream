"""Package R2 ablations and deformation evidence for the next visual feedback loop."""

from pathlib import Path
from PIL import Image, ImageDraw, ImageFont, ImageOps
import review
from extract_cloud_frames import extract

ROOT = Path("D:/AI/Codex/CloudPaint_Rebuild_2026-11-04")


def board(names, target, columns=3):
    """Compose unchanged render pixels into labelled comparisons, preserving each original separately."""
    rows = (len(names) + columns - 1) // columns
    sheet = Image.new("RGB", (640 * columns, 546 * rows), "#152030")
    draw = ImageDraw.Draw(sheet)
    font = ImageFont.truetype("C:/Windows/Fonts/segoeui.ttf", 22)
    for index, name in enumerate(names):
        x = index % columns * 640
        y = index // columns * 546
        with Image.open(ROOT / f"04_Renders/{name}.png") as original:
            sheet.paste(ImageOps.contain(original.convert("RGB"), (640, 512)), (x, y + 32))
        draw.text((x + 6, y + 2), name, font=font, fill="white")
    path = ROOT / f"04_Renders/{target}.png"
    sheet.save(path)
    return path


def prepare():
    """Ask for actual visual progress and remaining failure modes without treating stage R2 as final."""
    deformation = board(["Deform_Basis", "Deform_TowerHalf", "Deform_TowerFull", "Deform_Wind", "Deform_Spread"], "R2_Deformations")
    ablation = board(["R2_Front", "R2_NoRim", "R2_NoSmallPuffs", "R2_PuffMax055"], "R2_Ablations", columns=2)
    views = board(["R2_Front", "R2_Back", "R2_Side"], "R2_Views")
    extract("BaPdpTnHPSU", interval=.25, start=5, end=11, label="fine")
    sheet = Image.new("RGB", (960, 1780), "#152030")
    draw = ImageDraw.Draw(sheet)
    font = ImageFont.truetype("C:/Windows/Fonts/segoeui.ttf", 22)
    for index, time in enumerate([5, 7, 9, 11]):
        x = index % 2 * 480
        y = index // 2 * 890
        path = ROOT / f"01_References/BaPdpTnHPSU/fine/frame_{time:07.3f}.png"
        with Image.open(path) as image:
            sheet.paste(image.convert("RGB"), (x, y + 32))
        draw.text((x + 5, y + 2), f"BaPdpTnHPSU t={time:.2f}s", font=font, fill="white")
    short = ROOT / "01_References/BaPdpTnHPSU/Short_Detail.png"
    sheet.save(short)
    images = []
    for name in ["R1_Front", "R2_Front", "R2_Close", "R2_Deformations", "R2_Ablations", "R2_Views"]:
        images.append({"id": name, "path": str(ROOT / f"04_Renders/{name}.png"),
                       "role": "candidate-or-ablation", "view": name})
    images.append({"id": "Short-detail", "path": str(short), "role": "video-reference-detail",
                   "view": "RealCloud short 5,7,9,11s; native480x854 source pixels"})
    request = {
        "revision": "Blender-R2-paint-and-shape", "project": "Blender CPStudy_Review",
        "shared_reference_ids": ["reference-gif-0", "reference-gif-46"],
        "capture_conditions": {"render": "Eevee Standard exposure0; primary whole/close views match R1/V3",
                               "deformation": "fixed scale17.2 target(0,0,4.8); source shape key changes, no camera changes across5panels",
                               "ablations": "sameR2 geometry except named puff-density/max test; noRim changes only grazing-opacity coefficient"},
        "previous_feedback": "R1 largeplanesremoved but clay/beads; hard edge; cream overcoverage; isotropicplaster. GPT accepted these as feedback, not proof of all viewpoints.",
        "implementation_changes": "R2 coherentwarp source ellipsoids; embeddedsecondarylobes; GN surface smallpuffs+union; .35macronormal; sidelight/rampdeepblue; anisotropiccellular dabs; grazingFresnel ditheredrim; removes isolated subvoxel remnants. Current mainmesh141800tris,1component,0boundary,0nonmanifold; no planes. Not game-performancevalidated.",
        "question": """R2를 실제 이미지로 평가하고 한국어로 답하라. R1보다 Cloud Paint에 가까워졌는지, 아니면 어두운 바위/스펀지/산호/조각처럼 보이는지 솔직하게 지적하라. 큰 부풀음, 크림색 림, 깊은 청보라 골짜기, 미세 붓터치를 나누어 평가하고 다음 GPT 수정에 가장 효과적인 2~4가지를 구체적인 시각 목표로 제안하라. 코드는 쓰지 말라. 미세 요철을 늘리기만 하는 제안보다 회화적이고 부드러운 구름에 필요한 중간 크기 곡률과 명암 연속성을 우선하라. R2_Ablations의 noRim/작은 puff 없음/max 큰 상태의 실제 차이를 비교하라. R2_Deformations는 카메라가 고정되어 있으므로 형태 변화와 표면 추종을 판단하되 정지 5개 상태만으로 시간 안정성을 통과 판정하지 말라.
추가 Short-detail은 1차에서 제안한 전작 5~11초 UI 판독 후속이다. 실제 읽히는 Detail accuracy/Remesh/Seed 값과 결과를 temporal_segments에 기록하고 1차 해석에 과장이 있으면 정정하라. 원본 소스는 없으며 공통 프레임워크는 가설이다. 완성을 과장하지 말고 이미지명과 위치를 포함한 findings 4~6개로 간결히 답하라.""",
        "images": images,
    }
    review.write_json(ROOT / "02_Analysis/prototype-request-02.json", request)
    print(ROOT / "02_Analysis/prototype-request-02.json")


if __name__ == "__main__":
    prepare()
