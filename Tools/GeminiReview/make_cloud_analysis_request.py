"""Select explicit time-indexed boards and baseline images for the first Argon visual analysis."""

import json
from pathlib import Path

ROOT = Path("D:/AI/Codex/CloudPaint_Rebuild_2026-11-04")
images = []
sources = []
for video_id in ["BaPdpTnHPSU", "QyhDqCu4ERU", "gO6crfvY7mM"]:
    directory = ROOT / "01_References" / video_id
    metadata = json.loads((directory / "metadata.json").read_text(encoding="utf-8"))
    sources.append({key: metadata[key] for key in ["id", "title", "duration", "uploader", "webpage_url", "description"]})
    index = json.loads((directory / "overview/index.json").read_text(encoding="utf-8"))
    for number, board in enumerate(index["boards"]):
        images.append({"id": f"{video_id}-overview-{number}", "path": board["path"],
                       "role": "video-reference-sequence",
                       "view": f"{video_id} {board['first_seconds']}..{board['last_seconds']}s; reading order left-to-right, top-to-bottom"})
for name in ["Cards_PartialFacing", "Closeup_Surface"]:
    images.append({"id": "baseline-" + name, "role": "baseline",
                   "path": f"D:/AI/Codex/CloudLobe_03_2026-10-31/05_Review/{name}.png", "view": name})
question = """사용자가 V3를 '구체에 플레인을 붙인 수풀'로 평가했다. Blender에서 Cloud Paint GIF/영상과 유사한 구름을 새로 만들고 후속 Unity 변환 기반을 만드는 작업이다. 시각 분석은 Gemini, 실제 계획과 코드는 GPT다.
이번 요청은 1초 간격 영상 전체 개요의 시각 분석이다. 각 영상의 실제 변형 구간을 temporal_segments에 시간대별로 기록하라. 원본 입력 메시 편집/스케일/회전, 생성 파라미터 변화, 포그/밀도/라이팅, 카메라 궤도 이동, 컷 전환을 구별하라. 단순 회전을 형태 변형으로 오인하지 말라. 두 RealCloud 영상은 Cloud Paint와 별개 제품이라는 메타데이터를 감안하되 실제 보이는 UI가 다르면 관측을 우선하라. 원본 노드/셰이더는 보유하지 않는다.
사용자는 RealCloud를 Cloud Paint의 전작이며 공통 프레임워크를 공유할 가능성을 살피기 위해 제공했다. RealCloud 자료를 제외하지 말고 입력 메시/포인트/부피→구름 변환의 불변 관계와 편집 반응을 비교하라. 공통 기반 가능성을 지지/반박하는 관측과 구현 추정을 분리하라.
세밀히 더 볼 구간은 needed_detail에 영상ID와 시작/끝초, UI나 표면 확대 필요를 적어라. GPT가 해당 구간의 0.25~0.5초 원본 프레임을 후속 제공할 것이다. 보이지 않는 UI 명칭은 읽었다고 추측하지 말라.
Cloud Paint의 형태 위계/브러시 크기/밀도/외곽 밀착/명암 연속성과 V3의 수풀 인상을 비교하라. 카드 수를 늘리기만 하는 방식, 완전 볼륨 렌더, 일체형 미세 변위 메시+표면 붓터치, 제한적 짧은 실루엣 요소 등 구현 방향의 시각적 장단점을 조언하되 내부 원인을 확정하거나 코드를 작성하지 말라. GPT가 설계할 수 있도록 관측 목표, 예상 실패 모습, 비교해야 할 ablation을 제안하라.
각 이미지 설명은 짧게 하되 모든 제공 이미지를 실제로 열어라. findings는 핵심 6~10개, temporal_segments는 실제 전환들을 포함해 12~20개 정도로 구체화하라. 장기 게임 성능은 이번 정지 프레임들로 검증할 수 없음을 명시하라."""
request = {"revision": "CloudPaint-reference-analysis-01", "project": "Blender-first; future target D:/Dev/testCloud",
           "scene": "New separate Blender scene, V3 baseline preserved",
           "capture_conditions": {"source": "public source video frames; variable lighting/viewpoints; do not assume matching cameras",
                                  "sampling": "1 second; labelled contact sheets; full unmodified frames retained locally"},
           "video_sources": sources, "question": question, "images": images}
target = ROOT / "02_Analysis/reference-request-01.json"
target.parent.mkdir(parents=True, exist_ok=True)
target.write_text(json.dumps(request, ensure_ascii=False, indent=2), encoding="utf-8")
print(target)
