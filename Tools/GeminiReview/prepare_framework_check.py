"""Ask the subscription reviewer to verify the user's RealCloud / Cloud Paint framework hypothesis."""

from pathlib import Path
import review

ROOT = Path("D:/AI/Codex/CloudPaint_FrameworkCheck_2026-11-04")
TEMP = Path("C:/Users/pgu51/AppData/Local/Temp")
ATTACHMENTS = [
    "d60e7266-ccd9-494b-9b2a-0f602716ede8",
    "8030c837-4da0-42ac-8852-ed43a3e72066",
    "a8aeca35-b0fd-4a19-8958-bfaed9466812",
    "c1759355-a9e3-40d0-9862-a05dc76d4960",
    "0367a4fd-217a-4269-b617-6e89184596cf",
    "7fe40213-3610-4e5f-ae6f-9fba3000a162",
    "61cbc9a5-51f0-493a-bba2-3cfc92c01bf7",
]


def prepare():
    """Select only the user's seven images and relevant previously extracted Cloud Paint evidence."""
    images = []
    for index, identifier in enumerate(ATTACHMENTS, 1):
        images.append({"id": f"User-{index:02d}", "path": str(TEMP / f"codex-clipboard-{identifier}.png"),
                       "role": "user-reference", "view": f"User attachment #{index}; image order is not guaranteed to be chronological"})
    base = Path("D:/AI/Codex/CloudPaint_Rebuild_2026-11-04/01_References/QyhDqCu4ERU")
    for name in ["CP-convert", "CP-density", "CP-density-UI"]:
        images.append({"id": name, "path": str(base / name / "detail.png"),
                       "role": "CloudPaint-video-comparison", "view": "Previously extracted original video timestamps are labelled in each panel"})
    request = {
        "revision": "RealCloud-CloudPaint-framework-hypothesis-check",
        "project": "Read-only research; do not modify Blender or Unity assets",
        "shared_reference_ids": [],
        "capture_conditions": {"source": "7 user attachments plus 3 time-labelled Cloud Paint evidence sheets",
                               "note": "Mixed source solid/rendered views; do not confuse library VDB asset with mesh-conversion output"},
        "user_hypothesis": "RealCloud coats an existing mesh with numerous sphere-like elements to establish form and uses a shader for fine rendering; Cloud Paint probably carries over that framework and develops a painterly shader.",
        "primary_document_facts": {
            "RealCloud": "Creator page states mesh-to-cloud conversion, its own shader, 200 VDB assets, and Cycles-only shader. https://superhivemarket.com/products/realcloud",
            "CloudPaint": "Creator docs state mesh conversion via Geometry Nodes and Eevee-only support. https://superhivemarket.com/products/cloud-paint/docs",
            "version_scope": "Cloud Paint V2 product page separately describes a NEW flat-paint generator alongside the original V1 painterly system. The user's Cloud Paint video is the original painterly workflow; do not generalize its lineage to every V2 generator. https://superhivemarket.com/products/cloud-paint",
        },
        "question": """이번 사용자 요청은 에셋 수정이 아니라 가설 확인이다. 현재 R5 채택 판단에 얽매이지 말고 새 증거로 독립적으로 검토하라. GPT는 이번에 Blender/Unity 코드를 바꾸지 않는다.
사용자가 제시한 7장을 반드시 실제로 열어 다음을 구분하라.
1) 원본 수잔 메시를 가이드로 3D 표면/공간에 크기 다른 구체성 요소를 분포하는 기하 생성 단계는 어디까지 직접 확인되는가? 화면 2D 테두리 전용 배치와 3D 표면 배치를 구분하고, 내부 충전 여부는 보이지 않으면 단정하지 말라.
2) Remesh ON인User-01과 OFF인User-02~05는 무엇을 지지하는가? 여러 파라미터가 동시에 다르므로 동일 조건 ON/OFF만의 완벽한 비교라고 주장하지 말라. Detail accuracy1/2/3의 화면 수치와 형상 변화는 읽되 각각을 밀도/반경/해상도에 정확히1:1 대응하는 함수로 확정하지 말라. 구체의 잘린 면/낮은 분할/원본 메시 노출에 대한 대안도 명시하라.
3) User-07의 Density/Scattering/Soft/AO UI와 Cycles 렌더는 렌더링 계층 분리 가설을 얼마나 지지하는가? User-06은 VDB 라이브러리 에셋을 선택한 화면일 가능성을 별도로 다루고, 이 화면을 앞의 수잔 변환기와 동일한 기하 파이프라인의 증거로 삼지 말라. 거친 입자가 렌더 샘플 노이즈일 가능성도 구분하라.
4) Cloud Paint 비교 시트의 메시 변환과 Scale/Noise 제어가 공통 형태 생성 원리를 계승했을 가능성을 지지하는가? '같은 원리의 계승 가능성 높음', '동일 노드/코드 재사용 확인', '형상은 동일하고 셰이더만 교체'를 명확히 나누어 판정하라. 회화적인 세부가 전부 셰이더인지, 추가 변위/기하/노멀/밀도장도 가능한지 설명하라.
5) 다음 구현 연구에 필요한 분리는 GPT가 설계하므로 코드를 쓰지 말고, 같은 기하에 셰이딩만 바꿔 비교하는 검증의 필요성 정도를 제안하라. 새 에셋이나 대규모 개선 목록은 요청하지 않는다.
응답은 한국어. seen_images의 각 설명은 핵심만 짧게, findings는 증거 이미지명/위치와 관측/가설을 나눠 4~6개, summary는 '확인됨 / 강하게 지지됨 / 미확인'의 세 수준으로 사용자 가설에 직접 답하라. 이전 구현이 단일 닫힌 메시를 선택했다는 이유로 원본도 반드시 같은 구조라고 합리화하지 말라. 원본 소스/와이어프레임은 보유하지 않는다.""",
        "images": images,
    }
    target = ROOT / "framework-request.json"
    review.write_json(target, request)
    print(target)


if __name__ == "__main__":
    prepare()
