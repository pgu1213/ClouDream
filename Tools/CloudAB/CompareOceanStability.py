"""Export continuous before/after ocean footage with the actual residency timeline."""
import argparse
import json
import subprocess
from pathlib import Path


def read(path):
    """Read Unity JSON irrespective of the Windows BOM."""
    return json.loads(path.read_text(encoding="utf-8-sig"))


def summarize(report):
    """Keep intentional morphs distinct from abrupt display changes and include all samples."""
    rows = []
    for case in report["cases"]:
        frames = case["frames"]
        assert case["completed"] and case["warmReady"]
        assert len(frames) == report["framesPerCase"]
        assert all(b["engineFrame"] > a["engineFrame"] for a, b in zip(frames, frames[1:]))
        previous = {}
        events = []
        histories = {}
        rapid_returns = 0
        for frame in frames:
            for mesh in frame["meshes"]:
                key = tuple(mesh["cell"][axis] for axis in "xyz")
                if key in previous and previous[key] != mesh["displayed"]:
                    history = histories.setdefault(key, [])
                    if history and history[-1][1] == mesh["displayed"] and frame["index"] - history[-1][0] <= 6:
                        rapid_returns += 1
                    history.append((frame["index"], previous[key]))
                    events.append({"frame": frame["index"], "cell": key, "before": previous[key],
                                   "after": mesh["displayed"], "planned": mesh["planned"],
                                   "morph": mesh.get("transitioning", False), "fineWeight": mesh.get("fineWeight"),
                                   "displayDifferentFromPlan": mesh["displayed"] != mesh["planned"]})
                previous[key] = mesh["displayed"]
        rows.append({"name": case["name"], "frames": len(frames), "warmFrames": case["warmFrames"],
                     "gridChanges": len(events), "events": events, "rapidReturnsWithin200ms": rapid_returns,
                     "displayChangesDifferentFromPlan": sum(e["displayDifferentFromPlan"] for e in events),
                     "morphFrames": sum(any(m.get("transitioning", False) for m in f["meshes"]) for f in frames),
                     "maximumMissing": max(f["missing"] for f in frames),
                     "maximumVolumeObjects": max(f["volumeObjects"] for f in frames),
                     "discardedJobs": max(f.get("discardedJobs", 0) for f in frames),
                     "emergencyReleases": max(f.get("emergencyReleases", 0) for f in frames),
                     "maximumBytes": max(f.get("bytes", 0) for f in frames),
                     "maximumScreenDifference": max(f["screenLightMean"] for f in frames)})
    return {"runtimeSourceSha256": report["runtimeSourceSha256"], "cases": rows}


def main():
    """Encode actual frames; do not interpolate frames or alter cloud appearance."""
    parser = argparse.ArgumentParser()
    parser.add_argument("before", type=Path)
    parser.add_argument("after", type=Path)
    parser.add_argument("--output", type=Path, required=True)
    parser.add_argument("--ffmpeg", type=Path, required=True)
    parser.add_argument("--combined", type=Path)
    args = parser.parse_args()
    args.output.mkdir(parents=True, exist_ok=True)
    reports = {"Before": read(args.before / "Report.json"), "Stable": read(args.after / "Report.json")}
    directories = {"Before": args.before, "Stable": args.after}
    if args.combined:
        reports["Combined"] = read(args.combined / "Report.json")
        directories["Combined"] = args.combined
    summaries = {}
    options = []
    for label, report in reports.items():
        assert report["completed"] and not report["worldDiagnostics"]
        summaries[label] = summarize(report)
        (args.output / (label + ".json")).write_text(json.dumps(report), encoding="utf-8")
        for case in report["cases"]:
            name = label + "-" + case["name"]
            options.append(name)
            directory = directories[label]
            subprocess.run([str(args.ffmpeg), "-v", "error", "-y", "-framerate", "30", "-i",
                            str(directory / case["name"] / "%04d.png"), "-an", "-c:v", "libx264",
                            "-crf", "17", "-pix_fmt", "yuv420p", "-movflags", "+faststart",
                            str(args.output / (name + ".mp4"))], check=True)
    (args.output / "Summary.json").write_text(json.dumps(summaries, indent=2), encoding="utf-8")
    page = '''<!doctype html><meta charset="utf-8"><title>운해 형태 안정화 · 수정 전후</title>
<style>body{background:#15232f;color:#edf3fa;font:16px system-ui;margin:24px}a{color:#8bd7ff}.row{display:flex;gap:16px}.row>div{width:50%}video{width:100%}button,select,input{font:inherit}input{width:50%}pre{white-space:pre-wrap}canvas{width:100%;background:#0a1620}</style>
<h1>운해 형태 안정화 · 연속 30Hz 비교</h1><p>182m/s 전진 + 5.7m/s 상승 · 1920×1080 렌더 / 960×540 저장 · 운해만 표시 · 추가 깊이 진단 버퍼 OFF.<br>‘수정 전’은 같은 소스에서 안정화 두 옵션을 끈 대조군입니다. 경계 좌표 보정은 공통입니다.<br>수정 전후의 초기 LOD 배정은 다를 수 있습니다. 화면 차이는 정상 시차도 포함하며 자동 화질 합격 점수가 아닙니다. 30Hz 포즈와 전환 시계를 사용했고 파일 저장 시간은 성능 측정에서 제외했습니다.</p>
<p><a href="Summary.json">사건 요약</a> · <a href="Before.json">수정 전 프레임 로그</a> · <a href="Stable.json">수정 후 프레임 로그</a></p>
<button id="play">재생 / 정지</button> <select id="rate"><option>1</option><option>0.25</option></select><input id="seek" type="range" min="0" max="180" value="0"><span id="time"></span>
<div class="row"><div><select id="left"></select><video id="a" muted playsinline></video></div><div><select id="right"></select><video id="b" muted playsinline></video></div></div>
<canvas id="chart" width="1200" height="130"></canvas><p>주황선: 수정 전 표시 격자 교체, 청록선: 수정 후. 영상과 실제 곡면 전환 로그를 함께 확인합니다.</p><pre id="stats"></pre>
<script>const data=REPORTS,summary=SUMMARIES,names=OPTIONS;let playing=false;const $=x=>document.querySelector(x),videos=[$('#a'),$('#b')];
for(const id of ['#left','#right'])for(const name of names){let o=document.createElement('option');o.value=o.textContent=name;$(id).append(o)}
$('#left').value='Before-Moving-Frozen';$('#right').value='Stable-Moving-Frozen';
function selection(side){let name=$(side?'#right':'#left').value;let label=name.split('-')[0],mode=name.slice(label.length+1);return{label,mode,name,c:data[label].cases.find(x=>x.name===mode)}}
function show(){let n=+$('#seek').value;$('#time').textContent=n+' / 180 · '+(n/30).toFixed(3)+'s';$('#stats').textContent=JSON.stringify(videos.map((v,i)=>{let s=selection(i),f=s.c.frames[n],r=summary[s.label].cases.find(x=>x.name===s.mode);return {case:s.name,allGridChanges:r.gridChanges,morphFrames:r.morphFrames,frame:n,missing:f.missing,pending:f.pending,transitions:f.meshes.filter(x=>x.transitioning).map(x=>({cell:x.cell,displayed:x.displayed,target:x.transitionTarget,weight:x.fineWeight})),nearEvents:r.events.filter(x=>Math.abs(x.frame-n)<3)}}),null,2);let c=$('#chart'),ctx=c.getContext('2d');ctx.clearRect(0,0,c.width,c.height);videos.forEach((v,i)=>{let s=selection(i),r=summary[s.label].cases.find(x=>x.name===s.mode);ctx.strokeStyle=i?'#69e9ce':'#ffa34d';for(const e of r.events){let x=e.frame/180*c.width;ctx.beginPath();ctx.moveTo(x,i*65);ctx.lineTo(x,(i+1)*65);ctx.stroke()}});ctx.strokeStyle='white';let x=n/180*c.width;ctx.beginPath();ctx.moveTo(x,0);ctx.lineTo(x,c.height);ctx.stroke()}
function jump(n){playing=false;$('#seek').value=n;videos.forEach(v=>{v.pause();v.currentTime=n/30});show()}
function sources(){videos.forEach((v,i)=>{v.src=selection(i).name+'.mp4';v.playbackRate=+$('#rate').value});jump(+$('#seek').value)}
$('#play').onclick=()=>{playing=!playing;videos.forEach(v=>{v.playbackRate=+$('#rate').value;if(playing){if(v.ended)v.currentTime=0;v.play()}else v.pause()})};$('#seek').oninput=()=>jump(+$('#seek').value);$('#rate').onchange=()=>videos.forEach(v=>v.playbackRate=+$('#rate').value);$('#left').onchange=sources;$('#right').onchange=sources;$('#chart').onclick=e=>jump(Math.round(e.offsetX/e.currentTarget.clientWidth*180));
function tick(){if(playing){let a=videos[0],b=videos[1];$('#seek').value=Math.min(180,Math.round(a.currentTime*30));if(Math.abs(a.currentTime-b.currentTime)>0.08)b.currentTime=a.currentTime;show();if(a.ended)playing=false}requestAnimationFrame(tick)}sources();requestAnimationFrame(tick);</script>'''
    page = page.replace("REPORTS", json.dumps(reports)).replace("SUMMARIES", json.dumps(summaries)).replace("OPTIONS", json.dumps(options))
    (args.output / "index.html").write_text(page, encoding="utf-8")
    print(json.dumps(summaries, indent=2))


if __name__ == "__main__":
    main()
