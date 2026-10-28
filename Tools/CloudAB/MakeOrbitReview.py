"""Package an offline Unity Orbit capture as a local synchronized image player.

Uses only the standard Python library. No network, encoding tool, or new package
is needed. Frames remain lossless PNGs; the page plays them at 12 degrees/second.
"""

import argparse
import json
from pathlib import Path


def main():
    """Create a portable review page beside the recorder's PNG folders."""
    parser = argparse.ArgumentParser()
    parser.add_argument("directory", type=Path)
    args = parser.parse_args()
    root = args.directory.resolve()
    report = json.loads((root / "Report.json").read_text(encoding="utf-8"))
    modes = [result["mode"] for result in report["results"]]
    data = json.dumps({"modes": modes, "count": min(r["frames"] for r in report["results"]),
                       "degrees": report["degrees"], "results": report["results"]})
    template = """<!doctype html><meta charset="utf-8"><title>ClouDream Orbit</title>
<style>body{background:#15212b;color:#ecf3f6;font:16px system-ui;margin:24px}button,select,input{font:inherit}main{display:flex;gap:12px}section{width:50%}img{width:100%;background:#000}input{width:70%}pre{white-space:pre-wrap;font-size:13px}</style>
<h1>ClouDream rendered Orbit</h1><p id="description">Frozen time / wind / sun. Same camera path. PNG sequence (12 degrees/sec). A Current is the 6-tap experiment, not the adopted default. Initial comparison: adopted A 4-tap versus B overlap blend.</p>
<button id="play">Play / pause</button> <input id="seek" type="range" min="0" value="0"> <span id="frame"></span>
<main><section><select id="left"></select><img id="a"><pre id="ra"></pre></section><section><select id="right"></select><img id="b"><pre id="rb"></pre></section></main>
<p>Base metrics disable rim and aerial perspective only. Final metrics use the normal L/T output. Reprojection rejects different surfaces; rejection alone is not an artifact verdict. Strict metrics require world positions within 2m. Measurement validity is not visual acceptance. <a href="Report.json">Full measured report</a></p>
<script>const data=DATA; let playing=false, previous=0, step=0; const seek=document.querySelector('#seek');seek.max=data.count-1;
for(const id of ['left','right']) {for(const mode of data.modes){const o=document.createElement('option');o.textContent=mode;document.querySelector('#'+id).append(o)}}
document.querySelector('#left').value=data.modes.find(x=>x.includes('HybridA-Full-Baseline9cc'))||data.modes[0];
document.querySelector('#right').value=data.modes.find(x=>x.includes('SurfaceB-Full-Current'))||data.modes[1];
if(data.modes.includes('A-Exterior75-Full')){document.querySelector('#left').value='A-Resolution75-Full';document.querySelector('#right').value='A-Exterior75-Full';document.querySelector('#description').textContent='A cloud shape / fixed time, wind and sun. Left: resolution-only 0.75 surface / 0.5 volume. Right: preserve exterior surface at the same resolution. All stages use the existing 4-tap normals.'}
if(data.modes.includes('A-Smooth75-Full')){document.querySelector('#left').value='A-Optimized75-Full';document.querySelector('#right').value='A-Smooth75-Full';document.querySelector('#description').textContent='같은 A 형태 · 시간/바람/태양 고정 · Surface 75% / Volume 50%. 왼쪽: 압축/정점 차폐/LOD hysteresis. 오른쪽: 같은 최적화 + 원래 필드 교차점 2회 보정 + 미세 법선 0.5. 메뉴에서 교차점만/법선만 보정한 결과도 비교할 수 있습니다. 원본은 PNG 연속 프레임이며 완성 화질 판정은 별도입니다.'}
if(data.modes.includes('A-GeometrySmooth75-Full')){document.querySelector('#left').value='A-GeometrySmooth75-Full';document.querySelector('#right').value='A-Filtered1px-Full';document.querySelector('#description').textContent='같은 A 형태 · 시간/바람/태양 고정 · 실제 120도 회전 촬영. 왼쪽: 기존 Smooth75. 오른쪽: 화면 LOD + 원본 필드 구속 분할 + 법선 필터. 1px은 1회 분할 판단 기준이며 최종 실루엣 오차 보장은 아닙니다. 화면 LOD와 분할만 적용한 결과도 메뉴에서 비교할 수 있습니다.'}
if(data.modes.some(x=>x.includes('Displacement'))){document.querySelector('#left').value=data.modes[0];document.querySelector('#right').value=data.modes[1];document.querySelector('#description').textContent='시간·바람·태양 고정 · A 기준선 / C 변위 등가면 보정 / E 공유 두께 조명 / F 컨셉 색의 실제 120도 회전입니다. 재투영 수치는 선형 L/T로 계산하며 PNG만 sRGB로 저장합니다. 엄격한 2m 앵커 검사와 재투영 거부율을 함께 확인해야 하며 수치만으로 아트 채택을 판정하지 않습니다.'}
function update(){for(const [select,image,result] of [['left','a','ra'],['right','b','rb']]){const mode=document.querySelector('#'+select).value;document.querySelector('#'+image).src=mode+'/'+String(seek.value).padStart(4,'0')+'.png';const r=data.results.find(x=>x.mode===mode);document.querySelector('#'+result).textContent=JSON.stringify({measurementValid:r.measurementValid,frames:r.frames,baseMean:r.baseMean,baseP95:r.baseP95,strictBaseMean:r.strictBaseMean,strictBaseP95:r.strictBaseP95,maskChange:r.warpedMaskChangeFraction,missingMaximum:r.missingMaximum},null,2)}document.querySelector('#frame').textContent=seek.value+' / '+(data.count-1)+' | '+(Number(seek.value)*data.degrees/(data.count-1)).toFixed(1)+' degrees'}
document.querySelector('#play').onclick=()=>{playing=!playing}; for(const id of ['left','right','seek'])document.querySelector('#'+id).oninput=update;
function tick(now){if(playing&&now-previous>1000*data.degrees/(Math.max(1,data.count-1)*12)){seek.value=(Number(seek.value)+1)%data.count;previous=now;update()}requestAnimationFrame(tick)}update();requestAnimationFrame(tick);</script>"""
    (root / "Review.html").write_text(template.replace("DATA", data), encoding="utf-8")
    print(root / "Review.html")


if __name__ == "__main__":
    main()
