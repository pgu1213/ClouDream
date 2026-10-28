"""Measure physical cloud transmission contours from offline Unity captures.

Uses the already bundled NumPy/Pillow; installs no packages. Native transmission
is bilinearly reconstructed to the recorded camera size before thresholding.
This is a rendered Reference comparison, distinct from implicit edge probes.
"""

import argparse
import json
import shutil
from pathlib import Path

import numpy as np
from PIL import Image


def contour(mask):
    """Return four-connected boundary pixels, excluding artificial ROI borders."""
    interior = np.zeros_like(mask)
    interior[1:-1, 1:-1] = (
        mask[1:-1, 1:-1]
        & mask[:-2, 1:-1]
        & mask[2:, 1:-1]
        & mask[1:-1, :-2]
        & mask[1:-1, 2:]
    )
    edge = mask & ~interior
    edge[[0, -1], :] = False
    edge[:, [0, -1]] = False
    return np.column_stack(np.nonzero(edge)).astype(np.float32)


def distances(first, second):
    """Compute exact nearest contour distances in bounded NumPy batches."""
    if len(first) == 0 or len(second) == 0:
        return np.array([], dtype=np.float32)
    result = np.empty(len(first), dtype=np.float32)
    for start in range(0, len(first), 128):
        delta = first[start : start + 128, None, :] - second[None, :, :]
        squared = np.sum(delta * delta, axis=2)
        result[start : start + 128] = np.sqrt(np.min(squared, axis=1))
    return result


def read_transmission(path, size, flip):
    """Load linear 8-bit T and reconstruct the recorded output dimensions."""
    with Image.open(path) as native:
        image = native.convert("L").resize(size, Image.Resampling.BILINEAR)
        array = np.asarray(image, dtype=np.float32) / 255.0
    if flip:
        array = array[::-1]
    return array


def main():
    """Write reproducible per-pose contour metrics and a synchronized comparison page."""
    parser = argparse.ArgumentParser()
    parser.add_argument("directory", type=Path)
    parser.add_argument("--flip-reference", action="store_true")
    parser.add_argument("--flip-hybrid", action="store_true")
    args = parser.parse_args()
    root = args.directory.resolve()
    report = json.loads((root / "Report.json").read_text(encoding="utf-8-sig"))
    width, height = report["width"], report["height"]
    results = []
    poses = list(dict.fromkeys(s["mode"].split("-", 1)[0] for s in report["shots"]))
    for pose in poses:
        shots = [s for s in report["shots"] if s["mode"].startswith(pose + "-")]
        reference = next(s for s in shots if s["mode"] == pose + "-Reference")
        reference_t = read_transmission(root / reference["transmission"], (width, height), args.flip_reference)
        for shot in shots:
            if shot == reference:
                continue
            current_t = read_transmission(root / shot["transmission"], (width, height), args.flip_hybrid)
            for threshold in (0.25, 0.5, 0.75):
                # Upper-half ROI excludes the continuous ocean/horizon from the cloud outline metric.
                roi_height = height // 2
                if pose in ("Hero", "Ocean"):
                    roi_height = height
                reference_mask = reference_t[:roi_height] < threshold
                current_mask = current_t[:roi_height] < threshold
                reference_edge, current_edge = contour(reference_mask), contour(current_mask)
                values = np.concatenate((distances(current_edge, reference_edge), distances(reference_edge, current_edge)))
                item = {
                    "mode": shot["mode"],
                    "thresholdT": threshold,
                    "roi": [0, 0, width, roi_height],
                    "referenceContourPixels": len(reference_edge),
                    "currentContourPixels": len(current_edge),
                    "measured": bool(len(values)),
                    "meanPixels": None,
                    "p95Pixels": None,
                    "maximumPixels": None,
                    "maskIoU": float(np.sum(current_mask & reference_mask) / max(1, np.sum(current_mask | reference_mask))),
                }
                if len(values):
                    item.update(
                        meanPixels=float(np.mean(values)),
                        p95Pixels=float(np.percentile(values, 95, method="higher")),
                        maximumPixels=float(np.max(values)),
                    )
                results.append(item)
    output = {
        "meaning": "Hero/Ocean are independently rendered full-frame masks; other poses use the upper half of the full scene. Bidirectional nearest contour distances of physical T are pooled by contour pixels within each recorded ROI. Artificial ROI edges are excluded. Reference half resolution and 8-bit T limit subpixel claims. No image registration or shape alignment.",
        "completed": report["completed"],
        "flipReference": args.flip_reference,
        "flipHybrid": args.flip_hybrid,
        "reconstruction": "Bilinear T at recorded camera resolution, then threshold",
        "results": results,
    }
    (root / "Contours.json").write_text(json.dumps(output, indent=2), encoding="utf-8")
    template = """<!doctype html><meta charset="utf-8"><title>ClouDream geometry comparison</title>
<style>body{background:#15212b;color:#eef4f7;font:16px system-ui;margin:22px}select,button{font:inherit}main{display:flex;gap:12px}section{width:50%}img{width:100%}pre{white-space:pre-wrap;font-size:13px}</style>
<h1>구름 곡면 비교</h1><p>실제 Unity 렌더 · 같은 카메라/시드/시간/바람. 왼쪽 Smooth75 / 오른쪽 화면 LOD+간접 Dispatch가 기본입니다. 메뉴에서 분할/필터 후보를 선택할 수 있습니다. Reference는 형태·깊이 비교용이며 조명 모델이 다릅니다.</p>
<select id="pose"><option>Near</option><option>Wide</option></select> <button id="ref">Reference와 비교</button> <a href="Report.json">전체 촬영 기록</a> · <a href="Contours.json">투과율 윤곽 측정</a>
<main><section><select id="left"></select><img id="a"><pre id="ra"></pre></section><section><select id="right"></select><img id="b"><pre id="rb"></pre></section></main>
<p>윤곽 지표는 화면 상반부 T=0.5 경계의 양방향 픽셀 거리입니다. 1회 분할이 설정한 0.5~2px 오차를 보장하지 않습니다. 기준선 대비 변화와 Reference의 실제 윤곽을 함께 검토하세요.</p>
<script>const data=DATA,metrics=METRICS;const modes=['Smooth75','ScreenLod','Indirect','Adaptive2px','Adaptive1px','Filtered1px','FilteredHalfPx','Reference'];
for(const id of ['left','right']){for(const mode of modes){const option=document.createElement('option');option.textContent=mode;document.querySelector('#'+id).append(option)}}document.querySelector('#left').value='Smooth75';document.querySelector('#right').value='Indirect';
function update(){for(const [select,picture,result] of [['left','a','ra'],['right','b','rb']]){const mode=document.querySelector('#pose').value+'-'+document.querySelector('#'+select).value;const shot=data.shots.find(x=>x.mode===mode);document.querySelector('#'+picture).src=shot.image;document.querySelector('#'+result).textContent=JSON.stringify({pending:shot.pending,missing:shot.missing,finite:shot.finite,MiB:shot.bytes/1048576,contour:metrics.results.find(x=>x.mode===mode&&x.thresholdT===0.5),probe:shot.probe},null,2)}}for(const id of ['left','right','pose'])document.querySelector('#'+id).onchange=update;document.querySelector('#ref').onclick=()=>{document.querySelector('#left').value='Reference';update()};update();</script>"""
    if "Hero" in poses:
        template = template.replace('<option>Near</option><option>Wide</option>', ''.join('<option>' + pose + '</option>' for pose in poses))
        template = template.replace("['Smooth75','ScreenLod','Indirect','Adaptive2px','Adaptive1px','Filtered1px','FilteredHalfPx','Reference']", json.dumps([s["mode"].split("-", 1)[1] for s in report["shots"] if s["mode"].startswith("Hero-")]))
        template = template.replace("value='Smooth75'", "value='A-Baseline'").replace("value='Indirect'", "value='C-Corrected'")
        template = template.replace('왼쪽 Smooth75 / 오른쪽 화면 LOD+간접 Dispatch가 기본입니다.', '왼쪽 A 기준선 / 오른쪽 C 변위 보정입니다.')
        template = template.replace('윤곽 지표는 화면 상반부 T=0.5 경계의 양방향 픽셀 거리입니다.', 'Hero와 Ocean은 다른 구름을 제외한 전체 화면 T=0.5 경계입니다. All은 상반부 검사입니다.')
    concepts = Path(__file__).resolve().parents[2] / "Docs/ArtReferences/FinalConcept"
    if "Hero" in poses and concepts.is_dir():
        (root / "ConceptArt").mkdir(exist_ok=True)
        for name in ("Day.png", "Sunset.png", "Night.png"):
            shutil.copyfile(concepts / name, root / "ConceptArt" / name)
        gallery = '<h2>최종 스타일 기준</h2><p>사용자가 제공한 컨셉 아트 원본입니다. 구도가 달라 픽셀 일치 점수를 계산하지 않습니다. Reference는 형태 비교용입니다.</p><main>'
        for name, label in (("Day.png", "낮"), ("Sunset.png", "석양"), ("Night.png", "밤")):
            gallery += '<section style="width:33%">' + label + '<a href="ConceptArt/' + name + '"><img src="ConceptArt/' + name + '"></a></section>'
        gallery += '</main>'
        template = template.replace('<script>const data=', gallery + '<script>const data=')
        encoding = report.get("imageEncoding", "Legacy capture: display transfer was not explicitly recorded")
        template = template.replace('<h1>구름 곡면 비교</h1>', '<h1>구름 곡면 비교</h1><p>' + encoding + '</p>')
    template = template.replace("DATA", json.dumps(report)).replace("METRICS", json.dumps(output))
    (root / "Review.html").write_text(template, encoding="utf-8")
    print(root / "Review.html")
    for result in results:
        if result["thresholdT"] == 0.5:
            print(result["mode"], result["meanPixels"], result["p95Pixels"], result["maximumPixels"])


if __name__ == "__main__":
    main()
