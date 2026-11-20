"""Assemble Gemini's source-grounded analyses and GPT's actual implementation decisions."""

import json
from pathlib import Path
import shutil
import review

ROOT = Path("D:/AI/Codex/CloudPaint_Rebuild_2026-11-04")
ANALYSIS = ROOT / "02_Analysis"


def collect_reviews():
    """List accepted model responses by their frozen request revision, preserving failed attempts too."""
    results = []
    for run in sorted((ANALYSIS / "runs").iterdir()):
        response = run / "review.accepted.json"
        if not response.exists():
            continue
        submitted = review.read_json(run / "submitted.json")
        packet = Path(submitted["packet"])
        request = review.read_json(packet / "request.json")
        results.append({"revision": request["revision"], "run": run,
                        "response": review.read_json(response), "request": request})
    return results


def write_analysis_reports(reviews):
    """Keep observed video actions separate from source-code hypotheses and parameter-reading corrections."""
    report = ["# 레퍼런스 영상 분석 — Gemini Argon High\n",
              "2026-11-04. 구독 계정 Argon High가 타임코드 시트와 원본 크기 UI/상세 프레임을 읽고 분석했다. GPT가 자료를 준비하고 아래 보고서를 조립했다. 원본 제품의 노드·셰이더 소스를 열람한 결과가 아니다.\n",
              "## 자료와 제품 관계\n",
              "- [RealCloud 쇼츠](https://www.youtube.com/shorts/BaPdpTnHPSU): 40초, Casey Sheep.\n",
              "- [Cloud Paint](https://www.youtube.com/watch?v=QyhDqCu4ERU): 30초, Casey Sheep.\n",
              "- [Real Cloud 도구 소개](https://www.youtube.com/watch?v=gO6crfvY7mM): 60초, Casey Sheep.\n",
              "- 전작의 기반을 공유할 가능성을 살피라는 사용자 설명에 따라 세 영상을 모두 핵심 자료로 사용했다. 공통된 입력 메시→다중 크기 로브→융합 흐름을 지지하는 관측과 렌더러별 차이를 분리했다. 동일 코드·노드 공유를 확정하지 않는다.\n",
              "## 공개 1차 문서로 확인한 범위\n",
              "[RealCloud 제작자 설명](https://superhivemarket.com/products/realcloud)은 메시 변환과 VDB 라이브러리, Cycles 대상을 명시한다. [Cloud Paint 문서](https://superhivemarket.com/products/cloud-paint/docs)는 메시를 Geometry Nodes로 변환하는 Eevee용 도구이며 게임 엔진 이식은 지원하지 않는다고 설명한다. 이 설명만으로 내부 셰이더나 밀착 요소의 형태를 단정하지 않았다.\n",
              "## 고해상도 후속 분석과 정정\n"]
    for item in reviews:
        if item["revision"] in {"reference-detail-02", "Blender-R2-paint-and-shape"}:
            report.append(f"\n### {item['revision']}\n\n")
            if item["revision"] == "reference-detail-02":
                report.append(item["response"]["summary"].replace("\\n", "\n") + "\n")
            for segment in item["response"].get("temporal_segments", []):
                report.append(f"\n#### {segment['video_id']} {segment['start_seconds']:.2f}–{segment['end_seconds']:.2f}초\n\n")
                for label, field in [("보이는 조작", "visible_action"), ("관측 결과", "observed_change"),
                                     ("메커니즘 가설", "mechanism_hypothesis"), ("남은 불확실성", "needed_detail")]:
                    report.append(f"- **{label}:** {segment[field]}\n")
                report.append(f"- 근거: `{segment['evidence_image_id']}`, 신뢰도: {segment['confidence']}. 원시 응답: `{item['run'].name}/review.accepted.json`.\n")
    report.append("\n## 전체 영상 개요 — 초기 1초 판독 보존\n\n아래는 1차 개요 관측이다. UI 수치와 인과 해석은 위 고해상도 후속 분석에서 정정한 내용이 우선한다.\n\n| 영상 | 구간(초) | 보이는 동작 / 관측 |\n|---|---|---|\n")
    for item in reviews:
        if item["revision"] == "CloudPaint-reference-analysis-01":
            for segment in item["response"].get("temporal_segments", []):
                action = segment["visible_action"].replace("|", "/").replace("\n", " ")
                report.append(f"| {segment['video_id']} | {segment['start_seconds']}–{segment['end_seconds']} | {action} |\n")
    report.append("\n## 분석의 한계\n\n전체 3편을 1초 간격으로 훑고 중요한 구간을 0.25초로 추출했다. Gemini에게 제공한 세부 시트는 사건 전후 대표 프레임이며 전체 60fps의 모든 프레임을 검사한 것은 아니다. 영상의 프레임 사이 조작, 화면에 보이지 않는 노드, Cloud Paint 표면의 정확한 메시/볼륨/짧은 카드 혼합 비율은 확정할 수 없다. 원본 영상과 원본 크기 추출 프레임은 `01_References`에 보존했다.\n")
    (ANALYSIS / "VIDEO_ANALYSIS_KO.md").write_text("".join(report), encoding="utf-8")
    evaluations = ["# Gemini 구현 평가 기록\n\n각 평가의 원문은 run 폴더의 review.accepted.json에 있다. GPT가 아래 조립 과정에서 결론을 더 낙관적으로 바꾸지 않았다.\n"]
    for item in reviews:
        if item["revision"].startswith("Blender"):
            summary = item["response"]["summary"].replace("\\n", "\n")
            evaluations.append(f"\n## {item['revision']}\n\n{summary}\n\n원시 기록: `{item['run'].name}`\n")
            for finding in item["response"]["findings"]:
                evaluations.append(f"\n- **{finding['id']} / {finding['priority']} / {finding['image_id']}**: {finding['observation']}\n  - 제안: {finding['suggestion']}\n")
    (ANALYSIS / "GEMINI_REVIEW_LOG_KO.md").write_text("".join(evaluations), encoding="utf-8")


def write_decisions():
    """Record GPT's independent architecture and concrete responses to each evaluator finding."""
    content = """# GPT 구현 계획과 채택 기록

## 실제 설계

기존 V3는 비교 기준으로 보존한다. 새 `CPStudy_Review` 씬과 `CloudPaintStudy.blend`에 독립 구현을 만든다. 영상의 입력 메시→구체/로브 분포→융합 반응을 채택하고, 원본 Cloud Paint 내부 구현을 그대로 복원했다고 주장하지 않는다.

입력 메시/형상 키 → 표면에 크기 범위를 가진 닫힌 퍼프 분포 → 기존 큰 매스와 부피 합집합 → 등가면 메시 → 작은 복셀 잔여물 제거 → 얕은 변위/노멀 → 라이브 곡률 차폐 근사 → 로컬/매크로 노멀·상방 랩 라이팅 → 크림/청보라 램프·회화적 댑 순서다. 실질적인 모든 코드와 Blender 조작은 GPT가 작성하고 Blender MCP로 실행했다.

## Gemini 조언 반영

| 입력 평가 | 판단과 실제 변경 | 확인 자료 |
|---|---|---|
| 1차 F01/F02: 큰 카드 교차·수풀 외곽 | 채택. V3의 600개 큰 평면 카드 경로를 새 기본 에셋에서 제거. 연속 부피 합집합 후보 R1 생성 | R1 전체/근접, V3 비교, R1 native snapshot |
| 1차 F03/F05: 다중 크기 로브와 임의 입력 | 채택. 소스 로브·GN 퍼프 크기 분포/밀도/시드를 분리하고 수잔·큐브·토러스에 같은 생성기를 적용 | Primitive Source/Converted, primitive_conversion.json |
| R1: 눈사람/점토·넓은 흰 면 | 채택. R2에서 소스의 작은 로브를 더 묻고 비대칭 변형, 매크로 법선과 어두운 팔레트 시도 | R1/R2 동일 카메라 전후 |
| R1: 딱딱한 외곽·등방성 회반죽 | 실험 채택. R2에 셀룰러 무늬와 grazing 소프트닝 추가 | R2 NoRim/NoSmallPuffs/PuffMax055 비교 |
| R2: 바위/고립 사마귀·너무 어둡고 가로 얼룩 | 실패 평가를 수용. R3에서 작은 고립 퍼프 대신 촘촘한 중간 크기 겹침, 더 부드러운 소스, 약한 변위, 등방성에 가까운 댑, 상방 랩과 크림 수광면 복구 | R3 전체/근접/뒤/옆, 기본 상태 메시 지표 |
| R2: 미세 찝힘·변형 팝핑 우려 | 복셀 8정점 잔여물을 연결 성분별로 제거. 기본 몸체 1개 연결 성분과 경계/비다양체 0 확인. 연속 프레임10–18 추가 | geometry_metrics.json, R3_Motion 원본과 비교 시트 |
| R1/R2: 표면에 밀착된 짧은 브러시 후보 | 선택 실험. R4는 큰 카드를 재도입하지 않고 .15×.12m 곡면 댑을 .003m 간격으로 배치. 몸체와 별도 객체·숨김 토글로 비교하며 평가 전에 채택하지 않음 | R3 body-only 대 R4 coat 전체/근접, micro_coat_metrics.json |
| R3: R4 코팅 기각 권고 | 채택. 효과가 작고 얇은 겹침을 만든다는 평가에 따라 최종 씬에서 코팅과 템플릿을 제거. 실험 native 파일은 보존 | CloudPaintStudy_R3_R4_Experiments.blend, 최종 coat_removed=true |
| R3: 균일한 팝콘·V자 골짜기·측면 투과 | 채택. R5는 몸통 퍼프를 더 매립하고 왕관부는 유지, 반경 범위를 .20~.78m로 확대, 오목부 필렛 .03m 및 캐비티 댑 변조. 본체 알파1로 고정하고 림은 페인팅 조명으로 처리 | R5 전체/근접/측면, final_native_validation.json |
| R5 최종 비교 | Gemini가 R3보다 R5를 후속 Unity 전환 설계 기준으로 채택 권고. 잔여 외곽 풀림·근접 결·일부 측면 위계는 한계로 공개 | 최종 R5 accepted 응답, GEMINI_REVIEW_LOG_KO.md |

## 제작자 자료를 재해석한 부분

RealCloud에서 개별 구체 분포와 Remesh 반응은 관측되었다. Cloud Paint와 동일 소스인지, 최종 붓터치가 고밀도 변위/인스턴스/볼륨의 어떤 조합인지는 보이지 않았다. 새 구현은 이 관측을 바탕으로 GPT가 설계한 별도 메시/셰이더다. `CloudCavity`는 이웃 평균 위치와 법선으로 계산한 곡률 차폐 근사이며 원본 AO나 물리 산란값이 아니다.

## 재현과 보존

최종 소스의 `build()`는 현재 최신 후보를 만든다. `upgrade_r2`/`upgrade_r3`는 당시 적용 흐름을 보존한 함수이고 공장 함수가 진화했으므로 이전 버전을 정확히 재생성하는 프리셋으로 해석하지 않는다. R1/R2의 실제 상태는 별도 `.blend` 스냅샷과 당시 원본 렌더/요청 JSON으로 보존했다. 기존 V3 `.blend`는 덮어쓰지 않았다.

Unity 런타임에는 GN과 Blender AO가 그대로 옮겨지지 않는다. 먼저 실제 시각 결과를 정하고, 정적 LOD/노멀·차폐 베이크 또는 런타임 필드 방식 중 선택해야 한다. 현재 고해상도 Blender 메시를 게임 성능 검증 완료 에셋으로 표현하지 않는다.
"""
    (ROOT / "implementation_decisions.md").write_text(content, encoding="utf-8")


def archive_code():
    """Snapshot the actual GPT tools and shared contract for independent future evaluation."""
    target = ROOT / "05_Code"
    target.mkdir(parents=True, exist_ok=True)
    for path in Path(__file__).resolve().parent.iterdir():
        if path.is_file() and path.suffix in {".py", ".json", ".ps1", ".txt", ".md"}:
            shutil.copyfile(path, target / path.name)
    contract = ROOT / "00_Shared_Contract"
    contract.mkdir(parents=True, exist_ok=True)
    for path in (review.WORKSPACE / "Docs/GeminiVisualReview").glob("*.md"):
        shutil.copyfile(path, contract / path.name)


if __name__ == "__main__":
    results = collect_reviews()
    write_analysis_reports(results)
    write_decisions()
    archive_code()
    print(f"Assembled {len(results)} accepted visual-analysis/review records.")
