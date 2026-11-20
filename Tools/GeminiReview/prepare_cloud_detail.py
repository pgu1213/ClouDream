"""Prepare targeted temporal evidence and a separately evaluated first reconstruction."""

import json
from pathlib import Path
import sys
from PIL import Image, ImageDraw, ImageFont, ImageOps

from extract_cloud_frames import extract
import review

ROOT = Path("D:/AI/Codex/CloudPaint_Rebuild_2026-11-04")
ANALYSIS = ROOT / "02_Analysis"


def panel_board(video, times, name, crop_right=False):
    """Show four known timestamps with source UI pixels preserved when a crop is requested."""
    directory = ROOT / "01_References" / video
    frames = directory / name
    frames.mkdir(parents=True, exist_ok=True)
    font = ImageFont.truetype("C:/Windows/Fonts/segoeui.ttf", 24)
    width, height = 960, 566
    if crop_right:
        height = 1110
    sheet = Image.new("RGB", (width * 2, height * 2 + 40), "#152030")
    draw = ImageDraw.Draw(sheet)
    draw.text((8, 3), f"{video} | {name} | chronological left-to-right, top-to-bottom", font=font, fill="white")
    for index, time in enumerate(times):
        x = index % 2 * width
        y = index // 2 * height + 40
        source = directory / "fine" / f"frame_{time:07.3f}.png"
        with Image.open(source) as image:
            if crop_right:
                image = image.crop((image.width // 2, 0, image.width, image.height))
            picture = ImageOps.contain(image.convert("RGB"), (width, height - 30))
            sheet.paste(picture, (x, y + 30))
        draw.text((x + 5, y + 1), f"t={time:06.2f}s", font=font, fill="#ffddaa")
    target = frames / "detail.png"
    sheet.save(target)
    return {"id": name, "path": str(target), "role": "video-reference-detail",
            "view": f"{video}; timestamps {times}; right half UI crop={crop_right}"}


def accept_initial():
    """Validate the recovered analysis after accommodating the CLI's completion event format."""
    run = ANALYSIS / "runs/20261104-220541-723385-visual-review"
    packet = ANALYSIS / "packets/20261104-215847-557885-prepared"
    events = [json.loads(line) for file in ["prior.events.ndjson", "events.ndjson"]
              for line in (run / file).read_text(encoding="utf-8").splitlines() if line.strip()]
    submitted = review.read_json(run / "submitted.json")
    value = review.read_json(run / "review.returned.json")
    audit = review.audit_events(events, submitted["images"], packet)
    review.verify_packet(packet)
    review.validate_review(value, [item["id"] for item in submitted["images"]], "visual-review")
    review.write_json(run / "event_audit.json", audit)
    review.write_json(run / "review.accepted.json", value)
    (ANALYSIS / "Gemini_Initial_Analysis_KO.md").write_text(value["summary"], encoding="utf-8")


def prepare_requests():
    """Select dense frame evidence and independent prototype evidence with clear questions."""
    extract("QyhDqCu4ERU", interval=.25, start=6, end=28.5, label="fine")
    extract("gO6crfvY7mM", interval=.25, start=21, end=26.5, label="fine")
    detail_images = []
    for name, times in [
        ("CP-density", [6, 6.75, 7.5, 8.25]),
        ("CP-shading", [12, 13, 14, 15.25]),
        ("CP-convert", [19, 20.5, 22.5, 25]),
        ("CP-transforms", [26, 26.75, 27.5, 28.25]),
    ]:
        detail_images.append(panel_board("QyhDqCu4ERU", times, name))
        detail_images.append(panel_board("QyhDqCu4ERU", times, name + "-UI", crop_right=True))
    detail_images.append(panel_board("gO6crfvY7mM", [23.75, 24.5, 25.25, 26], "RC-packing"))
    detail_images.append(panel_board("gO6crfvY7mM", [23.75, 24.5, 25.25, 26], "RC-packing-UI", crop_right=True))
    request = {
        "revision": "reference-detail-02", "project": "Blender-first independent reconstruction",
        "shared_reference_ids": ["reference-gif-0"],
        "capture_conditions": {"source": "native 1920x1080 video; full frames retained at 0.25s; contact sheets/crops labelled",
                               "crop": "UI boards contain right 50% at native pixels, not upscaled guesses"},
        "previous_analysis_summary": review.read_json(ANALYSIS / "runs/20261104-220541-723385-visual-review/review.accepted.json")["summary"],
        "primary_document_facts": {
            "CloudPaint": "Creator documentation: arbitrary mesh to cloud via Geometry Nodes modifier; Blender4.5+; Eevee only; game-engine export not supported.",
            "RealCloud": "Creator product page: mesh conversion, 200 VDB library, Cycles only; do not infer shader sharing from shape workflow.",
        },
        "question": """1차 분석에서 요청한 고해상도 상세 증거를 제공한다. Cloud Paint 6~8.25s,12~15.25s,19~25s,26~28.25s와 RealCloud23.75~26s를 보라. UI에서 실제 읽히는 항목/수치와 해당 이미지의 형상/음영 반응을 연결하되 프레임 사이에서 안 보이는 행위를 추측해 확정하지 말라. 원본은0.25초 간격으로 보관했고 제공한4장씩은 사건 전후 대표프레임이다. 특히 Apply Transforms를 실제 형태편집과 구분하고, RealCloud의 조밀한 구체 패킹이 Cloud Paint의 공통 형태생성 기반 가능성을 얼마나 지지하는지 설명하라. 표면이 메시인지 볼륨인지 알 수 없으면 그 한계를 명시하라. temporal_segments에 정확한 관측/가설/추가필요를 작성하고, 1차분석의 잘못된 읽기가 있으면 수정하라. 원본 소스를 보유하지 않았으며GPT가 독립구현한다. 코드작성이나GPT구현계획확정은 하지말고 재현해야할 시각적 반응을 제안하라. 3,600삼각형은 V3 기준 수치이지 이번 Blender시각연구의 고정예산이 아니다. 관측 가능한 사실 중심으로 findings 4~7개와 시간대별 상세분석을 한국어로 반환하라.""",
        "images": detail_images,
    }
    review.write_json(ANALYSIS / "reference-request-02.json", request)
    prototype_images = []
    for name in ["R1_Front", "R1_Close"]:
        prototype_images.append({"id": name, "path": str(ROOT / f"04_Renders/{name}.png"), "role": "candidate", "view": name})
    for name in ["Cards_PartialFacing", "Closeup_Surface"]:
        prototype_images.append({"id": "V3-" + name, "path": f"D:/AI/Codex/CloudLobe_03_2026-10-31/05_Review/{name}.png", "role": "baseline", "view": name})
    request = {
        "revision": "Blender-R1-continuous-hull", "project": "Blender CPStudy_Review",
        "shared_reference_ids": ["reference-gif-0", "reference-gif-46"],
        "capture_conditions": {"resolution": "1280x1024", "view": "same V3 front and close camera directions/targets/scales",
                               "renderer": "Eevee; Standard; exposure0; no transparency cards"},
        "implementation_facts": {"source": "68 overlapping ellipsoid lobes; live GN MeshToVolume/VolumeToMesh union;139344 output triangles",
                                 "finish": "shallow two-scale noise displacement; opaque world/object-space procedural paint; normal halfLambert+AO+cream/blue ramp",
                                 "editing": "source mesh and Tower_Growth/Wind_Lean/Spread keys; no original vendor nodes"},
        "question": """GPT가 첫 후보R1을 구현했다. 1차 조언에 따라 큰평면카드600개를 없애고 다중로브를 일체형표면으로 합쳤다. V3보다 수풀·종이교차 문제가 줄었는지, 반대로 점토/눈사람/바위/꽃양배추로 보이는지 평가하라. GIF/Cloud Paint 대비 큰형태 위계, 골짜기청보라, 크림빛면적, 붓터치 방향/크기/밀착, 미세 실루엣을 따로 보라. shader는물리SSS가아니며 AO가실제먹는지는 이미지밖에서확정하지말라. 다음GPT수정에 도움이 되게 가장중요한3~5가지를 우선순위화하고 구체적인 시각목표와 ablation을 제안하라. 카드를다시많이세우는해법은사용자문제를재발시킬수있다. 외곽경계가너무딱딱한지도판단하라. 코드는쓰지말라. 전체/근접필수이미지를모두열고6장이내의실제근거로간결히평가하라.""",
        "images": prototype_images,
    }
    review.write_json(ANALYSIS / "prototype-request-01.json", request)


if __name__ == "__main__":
    accept_initial()
    prepare_requests()
    print("Prepared reference detail and R1 evaluation requests.")
