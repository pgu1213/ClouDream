"""Prepare a focused check of the reviewed single-surface refinement."""

from pathlib import Path
import review
from prepare_cloud_r2 import board

ROOT = Path("D:/AI/Codex/CloudPaint_Rebuild_2026-11-04")


def prepare():
    """Verify the last feedback was applied without treating similarity as exact reconstruction."""
    board(["R5_Front", "R5_Back", "R5_Side"], "R5_Views")
    board(["R5_Deform_Basis", "R5_Deform_TowerHalf", "R5_Deform_TowerFull", "R5_Deform_Wind", "R5_Deform_Spread"], "R5_Deformations")
    board([f"R5_Motion_{frame:03d}" for frame in range(10, 19)], "R5_Consecutive_Frames")
    images = []
    for name in ["R3_Front", "R5_Front", "R5_Close", "R5_Side", "R5_Views", "R5_Deformations", "R5_Consecutive_Frames"]:
        images.append({"id": name, "path": str(ROOT / f"04_Renders/{name}.png"),
                       "role": "candidate-or-verification", "view": name})
    request = {
        "revision": "Blender-R5-reviewed-single-body", "project": "Blender CPStudy_Review",
        "shared_reference_ids": ["reference-gif-0", "reference-gif-46"],
        "capture_conditions": {"renderer": "Eevee Standard exposure0; same front/close/side camera as R3",
                               "time": "native keyed deformation, consecutive10..18 at24fps; full-size originals retained; presented as contact sheet"},
        "previous_feedback": "R3 accepted as cloud-like improvement, but uniformpopcorn midpuffs, pinchedvalleys, side transparency stains. Gemini explicitly rejected R4 coat.",
        "implementation_changes": "R5 removed R4 coat; single closed188496tri hull. Puffsize .20..78m, density2.9; body-normal-dependent burial.23m/uppercrown.03m to reveal larger integrated masses. Concave-only fillet capped.03m, cavity dab modulation. Body opacity1; removed broadgrazingtransparency; painted grazingrimlighting instead. No original vendor shader/source.",
        "question": """R3에서 권한 R4코팅비채택과4가지수정을실제반영한R5를검증하라. R5가R3의구름인상을유지하면서균일한구체반복/날카로운골짜기/측면투과얼룩을어느정도줄였는지,혹시기하나색감이후퇴했는지관측하라. 레퍼런스대비여전히부족한붓터치·외곽경계·형태위계를분리해서간결하게기록하라. 이단계는Blender원형한개와변형생성기검토이며Unity이식성능이나GoldMaster판정은요청하지않는다. 추후Unity전환설계에쓸기준으로R5를채택할지R3를유지할지추천하고이유를명시하라. 개선제안은추가2개정도로우선순위화하고새로운대규모기능목록은늘리지말라.
연속표본은9프레임접촉시트라거시변형및큰팝핑만볼수있다. 미세깜빡임과151프레임전체시간안정성은미검증으로남겨라. 모든제공이미지를실제로열고이미지명과좌표를포함한findings3~4개로한국어평가하라. 코드는GPT가담당한다.""",
        "images": images,
    }
    target = ROOT / "02_Analysis/prototype-request-05.json"
    review.write_json(target, request)
    print(target)


if __name__ == "__main__":
    prepare()
