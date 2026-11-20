"""Record the checked user hypothesis without modifying the cloud prototype."""

import argparse
from pathlib import Path
import shutil
import review

ROOT = Path("D:/AI/Codex/CloudPaint_FrameworkCheck_2026-11-04")
ASSET_ROOT = Path("D:/AI/Codex/CloudPaint_Rebuild_2026-11-04")


def record(run):
    """Preserve the evaluator response and distinguish visual evidence from source-code identity."""
    submitted = review.read_json(run / "submitted.json")
    packet = Path(submitted["packet"])
    review.verify_packet(packet)
    result = review.read_json(run / "review.accepted.json")
    review.validate_review(result, [item["id"] for item in submitted["images"]], "visual-review")
    audit = review.read_json(run / "event_audit.json")
    if audit["runtime_model"] != review.MODEL or not audit["all_selected_images_read"]:
        raise ValueError("Required model or image-read evidence was not verified.")
    asset_manifest = review.read_json(ASSET_ROOT / "manifest_sha256.json")["files"]
    expected = next(item for item in asset_manifest if item["path"] == "03_Blender/CloudPaintStudy.blend")
    actual = review.digest(ASSET_ROOT / expected["path"])
    status = {
        "scope": "read-only framework hypothesis check",
        "runtime_model": audit["runtime_model"],
        "authentication": "existing subscription login; no API credentials; extra AI credits disabled",
        "user_images": 7, "CloudPaint_comparison_sheets": 3,
        "all_selected_images_read": True,
        "cloud_native_file_unchanged": actual == expected["sha256"],
        "native_sha256": actual, "run": str(run), "packet": str(packet),
        "conclusion": "Shape-generation lineage and separate rendering layer strongly supported; identical code/nodes or shader-only change unconfirmed",
    }
    review.write_json(ROOT / "Verification_Status.json", status)
    summary = result["summary"].replace("\\n", "\n")
    (ROOT / "Gemini_Analysis_KO.md").write_text(
        "# Gemini Argon High 원문 분석\n\n" + summary + "\n\n"
        + "\n\n".join(
            f"## {item['id']} / {item['image_id']}\n\n"
            f"관측: {item['observation']}\n\n가설: {item['hypothesis']}\n\n제안: {item['suggestion']}"
            for item in result["findings"]
        ), encoding="utf-8")
    (ROOT / "REPORT_KO.md").write_text("""# RealCloud → Cloud Paint 공통 기반 가설 확인

2026-11-04. 사용자 첨부7장과 기존 Cloud Paint 영상의 대응 시트3장을 구독 계정의 Gemini Argon High가 모두 읽었다. GPT는 근거를 조립하고 주장 범위를 검토했다. 이번 작업에서 Blender/Unity 에셋을 수정하지 않았다.

**판정: ‘기존 메시를 가이드로 구름 형태를 생성하는 기반을 계승하고, 회화적 렌더링 층을 발전시켰다’는 해석이 현재 증거에 가장 잘 맞는다. 다만 동일 코드·노드 재사용과 ‘셰이더만 교체’는 미확인이다.**

## 이미지가 지지하는 단계

| 근거 | 화면에서 확인되는 것 | 해석 범위 |
|---|---|---|
| 2~5번 | 원본 수잔 형태가 남은 채 이마·눈구멍·귀·턱 표면에 크기 다른 구체성 요소가 분포한다. 4번은 원본 표면이 크게 드러난다. | 입력 메시가 형태 가이드인 기하 생성 계층. 2D 화면 테두리에만 붙는 구조가 아니다. 내부 공간까지 채우는지는 보이지 않는다. |
| 1번 대 2~5번 | Remesh ON에서는 융합된 표면처럼 보이고 OFF에서는 개별 요소·교차가 드러난다. | 선택적인 융합/리메시 단계의 존재를 지지한다. 단일 폐곡면·연결 성분 수·정확한 알고리즘은 이미지로 증명하지 못한다. 다른 파라미터도 달라 순수한 ON/OFF 통제 비교는 아니다. |
| 7번 | 렌더 모드의 수잔과 Density/Scattering/Soft/AO 계열 제어가 보인다. | 큰 형태를 만드는 기하와 밀도·산란·음영을 만드는 렌더링 계층의 분리를 강하게 지지한다. 낮은 샘플 수의 입자 노이즈를 실제 붓터치 기하로 단정하지 않는다. |
| 6번 | 구름 자산 브라우저 선택과 거친 컨테이너 외곽, 렌더링된 구름이 보인다. | VDB 라이브러리 계열 자산일 가능성이 높다. 앞의 수잔 변환과 동일 데이터/파이프라인이라는 증거에서는 분리한다. |
| Cloud Paint 대응 시트 | 임의 메시→구름 변환과 Scale-Max/Noise 제어에 따른 형태 반응이 보인다. | 같은 종류의 형태 생성 원리를 계승했을 가능성이 높다. 원본 Geometry Nodes 그래프가 같다는 증거는 아니다. |

현재 관측에 맞는 작업 모델은 다음과 같다.

`입력 메시 가이드 → 다중 크기 구체/로브 분포·변형 → 필요시 융합/Remesh → 전용 렌더링·화풍 계층`

## ‘세부는 셰이더’의 범위

큰 방향은 타당하다. 밀도, 산란, 음영과 회화적 색·명암 전이를 기하 생성과 분리해서 연구해야 한다. 다만 회색 기하 화면에도 작은 요철이 이미 존재하고 Cloud Paint의 노이즈/스케일 제어도 형태에 반응하므로, 미세 표현 전체를 셰이더 하나로 설명할 근거는 부족하다. 기하 변위, 노멀, 밀도장, 짧은 표면 요소 등이 섞였을 가능성은 남는다.

[RealCloud 제작자 설명](https://superhivemarket.com/products/realcloud)은 메시 변환과 전용 셰이더, VDB 라이브러리를 별도 기능으로 소개하고 셰이더의 Cycles 지원을 명시한다. [Cloud Paint 문서](https://superhivemarket.com/products/cloud-paint/docs)는 Geometry Nodes를 통한 메시 변환과 Eevee 지원을 설명한다. 공개 자료에서 두 제품의 동일 노드·코드 직접 공유 선언은 확인하지 못했다.

참고로 [현재 Cloud Paint V2 제품 설명](https://superhivemarket.com/products/cloud-paint)은 기존 회화형과 별도의 새로운 flat-paint 생성기를 구분한다. 이번 계승 가설은 우리가 보고 있는 기존 회화형 워크플로에 대한 것이며 모든 V2 생성기로 확대하지 않는다.

## 기존 구현에 대한 의미

R5의 단일 닫힌 불투명 메시와 곡률 차폐는 GPT가 선택한 독립 구현이다. 원본이 반드시 동일한 구조라고 확인된 것은 아니다. 다음 구현 연구는 형태 생성부를 먼저 고정하고, 같은 기하에 회색 재질·볼륨 렌더링·회화형 셰이딩을 각각 적용해 어느 계층이 어떤 차이를 만드는지 분리 비교하는 것이 적절하다. 구체의 개수나 작은 추가 기하를 계속 늘리는 것만으로 화풍 차이를 설명해서는 안 된다.

## 보존 자료

- `Gemini_Analysis_KO.md`: Gemini 분석 원문 결론 및 지적.
- `Verification_Status.json`: 모델·이미지 읽기·에셋 미변경 확인.
- `packets/.../captures/User-01~07.png`: 사용자 첨부 원본 바이트 복사본. 원본 크기를 유지했다.
- `runs/.../review.accepted.json`, `events.ndjson`, `event_audit.json`: 구조화 응답, 실제 읽기 기록, 모델 확인.
- `framework-request.json`: GPT가 제공한 검토 질문과 비교 조건.

`Detail accuracy1/2/3`의 정확한 수식, 내부 충전, 구체의 각진/잘린 면의 원인은 아직 확정하지 않았다. 이들은 원본 노드나 통제된 와이어프레임/기하 비교가 있어야 확인할 수 있다.
""", encoding="utf-8")
    code = ROOT / "Source"
    code.mkdir(exist_ok=True)
    for name in ["prepare_framework_check.py", "record_framework_check.py"]:
        shutil.copyfile(Path(__file__).parent / name, code / name)
    files = []
    for path in sorted(ROOT.rglob("*")):
        if path.is_file() and path.name != "manifest_sha256.json":
            files.append({"path": path.relative_to(ROOT).as_posix(), "sha256": review.digest(path)})
    review.write_json(ROOT / "manifest_sha256.json", {"files": files})
    print(ROOT / "REPORT_KO.md")
    print(f"Native asset unchanged: {status['cloud_native_file_unchanged']}; files hashed: {len(files)}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--run", type=Path, required=True)
    arguments = parser.parse_args()
    record(arguments.run)
