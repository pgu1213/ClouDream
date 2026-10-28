"""Compare actual forward/reverse render pairs at identical frozen-world poses."""
import argparse
import json
from pathlib import Path
import numpy as np
from PIL import Image


def load(path, size=None):
    """Read stored display RGB or physical T without alignment or color retouching."""
    with Image.open(path) as image:
        if size:
            image = image.resize(size, Image.Resampling.BILINEAR)
        return np.asarray(image.convert("RGB"), dtype=np.float32) / 255


def main():
    """Write path-dependence metrics; adjacent-view reprojection remains a separate test."""
    parser = argparse.ArgumentParser()
    parser.add_argument("directory", type=Path)
    args = parser.parse_args()
    root = args.directory.resolve()
    report = json.loads((root / "Report.json").read_text(encoding="utf-8-sig"))
    width, height = report["width"], report["height"]
    rows = []
    for mode in ("A", "G"):
        pairs = []
        shots = [s for s in report["shots"] if s["mode"] == mode]
        for pose in range(report["poses"]):
            pair = [s for s in shots if s["pose"] == pose]
            if len(pair) != 2:
                continue
            first, second = pair
            a = load(root / first["transmission"], (width, height))[:, :, 0]
            b = load(root / second["transmission"], (width, height))[:, :, 0]
            mask_a, mask_b = a < 0.5, b < 0.5
            rgb_a, rgb_b = load(root / first["image"]), load(root / second["image"])
            opaque = (a < 0.05) & (b < 0.05)
            rgb_error = np.mean(np.abs(rgb_a - rgb_b), axis=2)
            pairs.append({"pose": pose, "maskDifferenceFraction": float(np.mean(mask_a != mask_b)),
                          "meanTransmissionDifference": float(np.mean(np.abs(a - b))),
                          "meanOpaqueDisplayRgbDifference": float(np.mean(rgb_error[opaque])) if np.any(opaque) else None,
                          "p95OpaqueDisplayRgbDifference": float(np.percentile(rgb_error[opaque], 95)) if np.any(opaque) else None})
        rows.append({"mode": mode, "pairs": pairs, "allPairsCaptured": len(pairs) == report["poses"],
                     "maximumMissing": max((s["missing"] for s in shots), default=0),
                     "maximumPending": max((s["pending"] for s in shots), default=0),
                     "allOutputsFinite": all(s["finite"] for s in shots),
                     "maximumBytes": max((s["bytes"] for s in shots), default=0),
                     "meanMaskDifferenceFraction": float(np.mean([p["maskDifferenceFraction"] for p in pairs])) if pairs else None,
                     "maximumMaskDifferenceFraction": max((p["maskDifferenceFraction"] for p in pairs), default=None)})
    output = {"meaning": report["meaning"], "runtimeSourceSha256": report["runtimeSourceSha256"],
              "completed": report["completed"], "results": rows,
              "acceptance": "Not an artistic pass or subpixel guarantee. Display RGB is sRGB; T remains linear. Inspect the continuous sequence and paired results."}
    (root / "Metrics.json").write_text(json.dumps(output, indent=2), encoding="utf-8")
    html = '''<!doctype html><meta charset="utf-8"><title>ClouDream A/G orbit</title>
<style>body{background:#17232f;color:#edf4fa;font:16px system-ui;margin:22px}main{display:flex;gap:12px}section{width:50%}img{width:100%}input{width:60%}pre{white-space:pre-wrap}</style>
<h1>A / G 실제 왕복 회전 비교</h1><p>시간·바람·태양 고정 · 800×450 · 동일 120도 경로 · sRGB 실제 렌더. 4도 간격 프레임을 12도/초로 재생합니다. 동일 포즈의 왕복 차이는 별도 지표이며 인접 프레임 재투영 검사가 아닙니다.</p>
<button id="play">재생/정지</button><input id="frame" type="range" min="0" max="61" value="0"><span id="label"></span>
<main><section><h2>A 기준선</h2><img id="a"></section><section><h2>G 보정+곡면+조명+컨셉 색</h2><img id="g"></section></main>
<a href="Metrics.json">동일 포즈 차이</a> · <a href="Report.json">촬영 상태</a><pre id="stats"></pre>
<script>const data=DATA,metrics=METRICS;let playing=false,last=0;const slider=document.querySelector('#frame');function show(){let n=+slider.value;for(const m of ['A','G']){const s=data.shots.find(x=>x.mode===m&&x.frame===n);document.querySelector('#'+m.toLowerCase()).src=s.image}document.querySelector('#label').textContent=n+' / 61';document.querySelector('#stats').textContent=JSON.stringify(metrics.results.map(x=>({mode:x.mode,maskDifference:x.meanMaskDifferenceFraction,missing:x.maximumMissing,pending:x.maximumPending,finite:x.allOutputsFinite})),null,2)}slider.oninput=show;document.querySelector('#play').onclick=()=>playing=!playing;function tick(t){if(playing&&t-last>333){last=t;slider.value=(+slider.value+1)%62;show()}requestAnimationFrame(tick)}show();requestAnimationFrame(tick);</script>'''
    html = html.replace("DATA", json.dumps(report)).replace("METRICS", json.dumps(output))
    (root / "Review.html").write_text(html, encoding="utf-8")
    for row in rows:
        print(row["mode"], row["meanMaskDifferenceFraction"], row["maximumMaskDifferenceFraction"], row["maximumMissing"])


if __name__ == "__main__":
    main()
