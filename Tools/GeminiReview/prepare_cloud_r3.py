"""Freeze the R3 body, optional R4 coat, conversion examples and native consecutive frames."""

from pathlib import Path
import review
from prepare_cloud_r2 import board

ROOT = Path("D:/AI/Codex/CloudPaint_Rebuild_2026-11-04")


def prepare():
    """Keep visual choice and temporal caveats with the evaluator rather than declaring success in code."""
    board(["R3_Front", "R3_Back", "R3_Side"], "R3_Views")
    board(["R3_Deform_Basis", "R3_Deform_TowerHalf", "R3_Deform_TowerFull", "R3_Deform_Wind", "R3_Deform_Spread"], "R3_Deformations")
    board([f"R3_Motion_{frame:03d}" for frame in range(10, 19)], "R3_Consecutive_Frames")
    board(["R3_Primitive_Source", "R3_Primitive_Converted"], "R3_Primitive_Comparison", columns=2)
    images = []
    for name in ["R3_Front", "R3_Close", "R4_Coat_Front", "R4_Coat_Close", "R3_Views", "R3_Deformations", "R3_Consecutive_Frames", "R3_Primitive_Comparison"]:
        images.append({"id": name, "path": str(ROOT / f"04_Renders/{name}.png"), "role": "candidate-or-verification", "view": name})
    request = {
        "revision": "Blender-R3-and-R4-coat-ablation", "project": "Blender CPStudy_Review",
        "shared_reference_ids": ["reference-gif-0", "reference-gif-46"],
        "capture_conditions": {"render": "Eevee; Standard; exposure0; whole/close same camera as earlier",
                               "consecutive_frames": "native keyed deformation, frames10..18 at24fps, fixed camera; BODY ONLY",
                               "coat": "R4 only: curved12triangle soft stamps .15x.12m; .003moffset; follows evaluated hull. Not V3 .8~1.25m tilted cards."},
        "previous_feedback": "Gemini R2: darkbasalt/sponge, isolatedwarts, missingmediumscale, anisotropicstripes, ineffective narrowrim. GPT accepted and revised.",
        "implementation_changes": "R3: smoother 19-lobe guide; dense3.2/m² overlapping medium puffsradius.30..62m; lower relief; nearisotropicrounddabs; upwardwrap+adjustedside light/ramp; .18macronormal; live geometry-curvature cavity proxy plus optional shaderAO; broad grazing transparency. Closedbody183904tris,1component,0boundary/nonmanifold. R4 is optional separatecurvedmicrodabgeometry, not yet adopted.",
        "question": """실제 이미지들을 보고 R3/R4 중 어느 쪽이 Cloud Paint와 더 가까운지 평가하라. R2의 바위 인상이 줄고 구름의 겹친 부풀음/밝은크림왕관/청보라골짜기/둥근붓터치가 생겼는지 솔직히 말하라. 특히 R4의 작은곡면붓자국이 실제로 회화적질감을 더하는지, 효과없거나 종이/털 인상을 되살리는지 판단해 채택/비채택을 추천하라. 전체적인 형상과 표면의 남은 차이를 분리하고, 한두번의 다음미세보정으로 개선할 핵심항목을 2~4개로 제한하라. 완성/동일소스/게임성능을 선언하지 말라.
R3_Primitive_Comparison은 동일생성기가 수잔·큐브·토러스에 작동하는지에 대한 시각증거다. R3_Deformations는5상태, R3_Consecutive_Frames는10..18연속프레임(0.375초)의 BODY ONLY 표본이다. 관측가능한거시형상추종과심한팝핑유무를 보되 짧은9프레임으로 전체151프레임이나 R4코팅의 시간안정성까지 통과판정하지말라. R4는곧게세운큰평면카드가아니지만추가투명기하층이므로 실제효과를엄격히평가하라. 각이미지는짧게설명하고findings4개정도로우선순위화하라. 코드작성은GPT가한다.""",
        "images": images,
    }
    target = ROOT / "02_Analysis/prototype-request-03.json"
    review.write_json(target, request)
    print(target)


if __name__ == "__main__":
    prepare()
