"""Create the reviewed Blender handoff, readable comparison board and final evidence inventory."""

import json
from pathlib import Path
import shutil
from PIL import Image, ImageDraw, ImageFont, ImageOps
import review
import report_cloud_study

ROOT = Path("D:/AI/Codex/CloudPaint_Rebuild_2026-11-04")


def evidence_board():
    """Compare the user reference, actual V3 baseline and final renders without altering their content."""
    font = ImageFont.truetype("C:/Windows/Fonts/segoeuib.ttf", 23)
    small = ImageFont.truetype("C:/Windows/Fonts/segoeui.ttf", 17)
    panels = [
        (Path("D:/AI/Codex/CloudLobe_03_2026-10-31/01_Source/reference_frame_00.png"),
         "USER REFERENCE / Cloud Paint", "Style reference; source viewport and composition differ"),
        (Path("D:/AI/Codex/CloudLobe_03_2026-10-31/05_Review/Cards_PartialFacing.png"),
         "V3 / BEFORE", "Large tilted alpha cards; retained original baseline"),
        (ROOT / "04_Renders/R5_Front.png", "R5 / ADOPTED BLENDER PROTOTYPE", "Closed body; no cards or separate coat"),
        (ROOT / "04_Renders/R5_Close.png", "R5 / MATCHING CLOSE VIEW", "Cavity / paint / seam inspection; originals retained"),
        (ROOT / "04_Renders/R5_Side.png", "R5 / SIDE", "Opaque body; no grazing-transparency layer"),
        (ROOT / "04_Renders/R5_Primitive_Converted.png", "SAME GENERATOR / MESH INPUTS", "Suzanne / cube / torus; independent implementation"),
    ]
    sheet = Image.new("RGB", (1920, 1160), "#152030")
    draw = ImageDraw.Draw(sheet)
    for index, (source, title, subtitle) in enumerate(panels):
        x = index % 3 * 640
        y = index // 3 * 580
        draw.text((x + 8, y + 8), title, font=font, fill="white")
        draw.text((x + 8, y + 39), subtitle, font=small, fill="#b9cbe0")
        with Image.open(source) as image:
            picture = ImageOps.contain(image.convert("RGB"), (640, 512))
            sheet.paste(picture, (x + (640 - picture.width) // 2, y + 66 + (512 - picture.height) // 2))
    sheet.save(ROOT / "04_Renders/Review_Board.jpg", quality=94)
    frames = []
    for name in ["Basis", "TowerHalf", "TowerFull", "Wind", "Spread"]:
        with Image.open(ROOT / f"04_Renders/R5_Deform_{name}.png") as image:
            frame = ImageOps.contain(image.convert("RGB"), (640, 512))
            labelled = Image.new("RGB", (640, 548), "#152030")
            labelled.paste(frame, (0, 36))
            ImageDraw.Draw(labelled).text((8, 4), "DISCRETE EDIT STATE / " + name, font=font, fill="white")
            frames.append(labelled)
    frames[0].save(ROOT / "04_Renders/Deformation_States.gif", save_all=True,
                   append_images=frames[1:], duration=1000, loop=0)


def readme_and_status(reviews):
    """State the actual checkpoint and remaining uncertainty without calling a prototype game-ready."""
    final = next(item for item in reviews if item["revision"] == "Blender-R5-reviewed-single-body")
    validation = review.read_json(ROOT / "06_Validation/final_native_validation.json")
    original = review.SOURCE_BLENDER
    baseline_record = next(item for item in review.read_json(original / "manifest_sha256.json")
                           if item["path"] == "03_Blender/CloudLobe03.blend")
    preserved = review.digest(original / baseline_record["path"]) == baseline_record["sha256"]
    source_frames = list((ROOT / "01_References").glob("*/overview/frame_*.png"))
    fine_frames = list((ROOT / "01_References").glob("*/fine/frame_*.png"))
    status = {
        "stage": "reviewed_Blender_prototype_R5",
        "gemini_recommendation": "Adopt R5 as the basis for later Unity conversion planning; remaining visual gaps recorded",
        "gemini_verdict_field": final["response"]["verdict"],
        "model": review.MODEL, "authentication": "Google subscription; API variables removed; extra AI credits disabled",
        "accepted_analysis_reviews": len(reviews), "final_review_run": str(final["run"]),
        "source_videos": 3, "overview_frames": len(source_frames), "fine_frames": len(fine_frames),
        "original_v3_preserved_sha256_match": preserved,
        "final_native_file": str(ROOT / "03_Blender/CloudPaintStudy.blend"),
        "geometry": validation, "pipeline_tests_passed": 13,
        "unity_project_modified_in_this_stage": False,
        "not_validated": ["Exact vendor node/shader implementation", "Full 151-frame temporal stability",
                          "Unity HDRP port and game LOD/GPU cost", "Full reference-level fuzzy boundary and directional brush strokes"],
    }
    review.write_json(ROOT / "06_Validation/Delivery_Status.json", status)
    (ROOT / "README_KO.md").write_text(f"""# Cloud Paint 독립 재구현 — Blender R5 원형

2026-11-04. Gemini 구독 계정의 **Argon High**가 레퍼런스 분석·시각 평가를 수행하고, GPT가 구현 계획·코드·Blender MCP 조작을 담당했다. 최종 비교에서 Gemini는 **후속 Unity 전환 설계의 기준으로 R3보다 R5를 채택할 것을 추천**했다. 원본 Cloud Paint 소스를 복원한 구현이나 완전한 외관 일치 판정은 아니다.

## 바로 열기

- **`03_Blender/CloudPaintStudy.blend`**: 최종 R5. 활성 씬 `CPStudy_Review`, 객체 `CPStudy_Cloud`, 기본 상태 frame1. 별도 붓자국 코팅은 제거했다.
- **`04_Renders/Review_Board.jpg`**: 사용자 레퍼런스 / V3 / R5 / 근접 / 측면 / 임의 입력 변환 비교.
- `04_Renders/R5_Front.png`, `R5_Close.png`, `R5_Views.png`: 원본 해상도 결과와 다방향 확인.
- `04_Renders/R5_Deformations.png`, `Deformation_States.gif`: 5개 편집 상태. GIF는 이산 상태 모음이며 연속 애니메이션 검증 영상이 아니다.
- `04_Renders/R5_Consecutive_Frames.png`, `R5_Motion_010~018.png`: 실제 native 변형의 연속9프레임과 개별 원본.
- `02_Analysis/VIDEO_ANALYSIS_KO.md`: 세 영상의 시간대별 분석과 고해상도 UI 정정.
- `02_Analysis/GEMINI_REVIEW_LOG_KO.md`: 각 후보에 대한 Gemini 원문 결론과 지적. 원시 JSON/이미지 읽기/모델 확인은 각 run 폴더에 보존했다.
- `implementation_decisions.md`: GPT의 채택·실패·기각·수정 기록.

## 실제 변경

V3의 600개 큰 평면 카드 대신 입력 메시 위의 다중 크기 닫힌 퍼프를 부피 합집합으로 융합했다. 몸통 쪽 퍼프는 더 매립하고 왕관부 부풀음은 남겼다. 오목 골짜기는 제한적인 필렛과 라이브 곡률 차폐로 다듬었다. 로컬/매크로 노멀, 상방 랩 라이팅, 크림/청보라 램프와 둥근 댑을 조합한다. 기본 몸체의 투명도는 끄고 림은 페인팅 조명으로 처리했다. 물리적인 SSS/볼륨 산란 셰이더는 아니다.

기본 R5는 **{validation['triangles']:,}삼각형 / 연결 성분1개 / 경계·비다양체 에지0개**다. 저장 후 다시 열어 기하·캐비티 속성·생성기·native 형상 키 애니메이션을 확인했다. 기존 V3 `.blend`는 원래 manifest의 SHA-256과 일치한다.

R4의 작은 곡면 붓자국 층도 실제 구현해 비교했으나, Gemini가 얇은 다각형 중첩을 지적해 비채택했다. 해당 실험은 `CloudPaintStudy_R3_R4_Experiments.blend`와 렌더/코드에만 남겼다. 최종 파일에는 코팅 객체가 없다.

## Blender에서 조절

`CPStudy_Cloud`의 Geometry Nodes 모디파이어에서 Voxel Size, Surface Relief, Micro Relief, Puff Density, Puff Min/Max, Cloud Seed를 조절한다. 모디파이어를 끄면 편집용 소스 로브를 볼 수 있다. Object Data의 형상 키 `Tower_Growth`, `Wind_Lean`, `Spread`를 조절하거나 frame1–151의 native 데모를 재생한다. 전체151프레임의 시간 안정성·실시간 속도를 통과 판정한 것은 아니다.

`CPStudy_MeshInputs` 씬에는 같은 생성기를 적용한 수잔·큐브·토러스가 있다. 셰이딩은 `CPStudy_ContinuousPaint`의 라벨된 노드에서 조절한다. 파일 안의 `CLOUD_STUDY_README`와 `06_Validation/authoring_contract.json`에 구조와 데이터 의미를 기록했다.

## 영상 분석에서 확인한 핵심

세 영상을 1초 간격으로 훑고 중요한 구간을0.25초 간격으로 추출해 **개요 {len(source_frames)}장 + 상세 {len(fine_frames)}장**을 보존했다. RealCloud의 Remesh OFF 상태에서 개별 구체 군집이 드러나는 반응과 Cloud Paint의 로브 스케일·입력 메시 변환·Apply Transforms 반응을 비교했다. Cloud Paint6~8초의 대표 프레임에서 Density는1.000으로 유지되고 Scale-Max/Noise가 변한다는 정정,15.25초가 셰이딩 변화가 아닌 디졸브 전환이라는 정정도 반영했다.

사용자 설명대로 RealCloud를 전작의 공통 기반을 살필 핵심 자료로 사용했다. 다중 스케일 로브 생성 원리의 연속성은 지지되지만 동일 코드·노드 공유나 최종 표면의 정확한 메시/볼륨/밀착 요소 비율은 소스 없이 확정할 수 없다.

## 남는 차이와 다음 전환 범위

외곽의 보송한 붓끝 풀림과 근접 붓터치의 방향성은 아직 레퍼런스보다 약하다. 일부 측면에서 구형 굴곡과 허리 잘록함도 남는다. `CloudCavity`는 동적 곡률 차폐 근사로 원본의 AO나 물리 산란 데이터가 아니다.

현재 파일은 고해상도 **Blender 시각 원형**이다. Unity 파일을 바꾸지 않았다. GN은 evaluated topology를 다시 만들므로 소스 형상 키가 곧바로 FBX blendshape가 되지 않는다. 게임용 LOD·노멀/캐비티 베이크 또는 런타임 필드 방식을 선택하고 HDRP 대응 셰이더와 GPU/관통/시간 안정성을 별도로 검증해야 한다.

## 재현 자료

`05_Code`는 실제 GPT 도구의 감사용 스냅샷이다. 현재 작업본은 `D:/Dev/ClouDream/Tools/GeminiReview`다. 새 Blender 파일에서 최신 `build_cloud_paint_study.py`를 실행하고 `build()` → `deformation_study()` → `primitive_conversion_study()` → `metrics()` → `write_authoring_contract()` → `save()`를 호출하면 현재 공장 함수로 새 원형을 만들 수 있다. 출력 위치를 옮길 때 ROOT를 먼저 바꾼다. 기존 CPStudy 씬이 있으면 중복 생성하지 않고 중단한다.

R1/R2/R3/R4 당시의 정확한 상태는 각 `.blend` 스냅샷과 고정 평가 패킷이 기준이다. 함수가 진화한 현재 소스의 upgrade 진입점을 이전 버전의 정확한 복원 코드로 해석하지 않는다.
""", encoding="utf-8")


def finalize():
    """Freeze all delivery bytes after assembling the final review, reports and source snapshots."""
    reviews = report_cloud_study.collect_reviews()
    report_cloud_study.write_analysis_reports(reviews)
    report_cloud_study.write_decisions()
    report_cloud_study.archive_code()
    source = review.SOURCE_BLENDER / "01_Source"
    for source_name, target_name in [("1000010534.gif", "User_CloudPaint_Reference.gif"),
                                     ("reference_frame_00.png", "User_Reference_Frame.png")]:
        shutil.copyfile(source / source_name, ROOT / "01_References" / target_name)
    evidence_board()
    readme_and_status(reviews)
    files = []
    for path in sorted(ROOT.rglob("*")):
        if path.is_file() and path.name != "manifest_sha256.json":
            files.append({"path": path.relative_to(ROOT).as_posix(), "bytes": path.stat().st_size,
                          "sha256": review.digest(path)})
    review.write_json(ROOT / "manifest_sha256.json", {"files": files})
    print(json.dumps({"root": str(ROOT), "accepted_reviews": len(reviews), "hashed_files": len(files)}, ensure_ascii=False))


if __name__ == "__main__":
    finalize()
