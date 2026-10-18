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
<p>Base metrics disable rim and aerial perspective only. Final metrics use the normal L/T output. Reprojection rejects different surfaces; rejection alone is not an artifact verdict. Strict metrics require world positions within 2m. Measurement validity is not visual acceptance.</p>
<script>const data=DATA; let playing=false, previous=0, step=0; const seek=document.querySelector('#seek');seek.max=data.count-1;
for(const id of ['left','right']) {for(const mode of data.modes){const o=document.createElement('option');o.textContent=mode;document.querySelector('#'+id).append(o)}}
document.querySelector('#left').value=data.modes.find(x=>x.includes('HybridA-Full-Baseline9cc'))||data.modes[0];
document.querySelector('#right').value=data.modes.find(x=>x.includes('SurfaceB-Full-Current'))||data.modes[1];
if(data.modes.includes('A-Exterior75-Full')){document.querySelector('#left').value='A-Resolution75-Full';document.querySelector('#right').value='A-Exterior75-Full';document.querySelector('#description').textContent='A cloud shape / fixed time, wind and sun. Left: resolution-only 0.75 surface / 0.5 volume. Right: preserve exterior surface at the same resolution. All stages use the existing 4-tap normals.'}
function update(){for(const [select,image,result] of [['left','a','ra'],['right','b','rb']]){const mode=document.querySelector('#'+select).value;document.querySelector('#'+image).src=mode+'/'+String(seek.value).padStart(4,'0')+'.png';document.querySelector('#'+result).textContent=JSON.stringify(data.results.find(x=>x.mode===mode),null,2)}document.querySelector('#frame').textContent=seek.value+' / '+(data.count-1)+' | '+(Number(seek.value)*data.degrees/(data.count-1)).toFixed(1)+' degrees'}
document.querySelector('#play').onclick=()=>{playing=!playing}; for(const id of ['left','right','seek'])document.querySelector('#'+id).oninput=update;
function tick(now){if(playing&&now-previous>1000*data.degrees/(Math.max(1,data.count-1)*12)){seek.value=(Number(seek.value)+1)%data.count;previous=now;update()}requestAnimationFrame(tick)}update();requestAnimationFrame(tick);</script>"""
    (root / "Review.html").write_text(template.replace("DATA", data), encoding="utf-8")
    print(root / "Review.html")


if __name__ == "__main__":
    main()
