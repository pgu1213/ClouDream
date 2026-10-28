"""Package actual 30Hz ocean motion and correlate mesh swaps with rendered frames."""
import argparse
import hashlib
import json
import shutil
import subprocess
import zipfile
from pathlib import Path


def read(path):
    """Read Unity JSON without assuming the Windows locale encoding."""
    return json.loads(path.read_text(encoding="utf-8-sig"))


def main():
    """Export measured interventions; never label the metrics as artistic acceptance."""
    parser = argparse.ArgumentParser()
    parser.add_argument("directory", type=Path)
    parser.add_argument("--output", type=Path, required=True)
    parser.add_argument("--ffmpeg", type=Path, required=True)
    parser.add_argument("--source-video", type=Path, required=True)
    args = parser.parse_args()
    report = read(args.directory / "Report.json")
    assert report["completed"] and len(report["cases"]) == 7
    assert not report["worldDiagnostics"], "Extra world buffers change the residency budget"
    out = args.output
    out.mkdir(parents=True, exist_ok=True)
    rows = []
    for case in report["cases"]:
        frames = case["frames"]
        assert case["completed"] and case["warmReady"] and len(frames) == 181
        assert all(b["engineFrame"] > a["engineFrame"] for a, b in zip(frames, frames[1:]))
        events = []
        for before, after in zip(frames, frames[1:]):
            old = {tuple(m["cell"][axis] for axis in ("x", "y", "z")): m for m in before["meshes"]}
            for mesh in after["meshes"]:
                key = tuple(mesh["cell"][axis] for axis in ("x", "y", "z"))
                if key in old and old[key]["displayed"] != mesh["displayed"]:
                    events.append({"frame": after["index"], "seconds": after["seconds"], "cell": key,
                                   "before": old[key]["displayed"], "after": mesh["displayed"],
                                   "planned": mesh["planned"], "requested": mesh["requested"],
                                   "completedDifferentFromCurrentPlan": mesh["displayed"] != mesh["planned"]})
        rows.append({"name": case["name"], "warmFrames": case["warmFrames"],
                     "gridSwaps": len(events), "events": events,
                     "orderInversions": sum(f["orderInversions"] for f in frames),
                     "maximumVolumeObjects": max(f["volumeObjects"] for f in frames),
                     "maximumMissing": max(f["missing"] for f in frames),
                     "maximumScreenLightDifference": max(f["screenLightMean"] for f in frames)})
        subprocess.run([str(args.ffmpeg), "-v", "error", "-y", "-framerate", "30", "-i",
                        str(args.directory / case["name"] / "%04d.png"), "-an", "-c:v", "libx264",
                        "-crf", "17", "-pix_fmt", "yuv420p", "-movflags", "+faststart",
                        str(out / (case["name"] + ".mp4"))], check=True)
    summary = {"runtimeSourceSha256": report["runtimeSourceSha256"],
               "sourceVideoSha256": hashlib.sha256(args.source_video.read_bytes()).hexdigest(),
               "meaning": report["meaning"], "worldGeometryMetricsAvailable": False,
               "warning": "These paths approximate the reported altitude and speed. The original camera's exact input/pose was not recorded. Screen brightness differences include normal motion and are not an automatic instability score.",
               "cases": rows}
    (out / "Summary.json").write_text(json.dumps(summary, indent=2), encoding="utf-8")
    shutil.copyfile(args.directory / "Report.json", out / "Report.json")
    shutil.copyfile(args.source_video, out / "Original.mp4")
    event_frames = {0, 180}
    for event in rows[0]["events"]:
        event_frames.update((event["frame"] - 1, event["frame"]))
    for name in ("Moving-Frozen", "Moving-SurfaceLocked", "Moving-Fixed16"):
        destination = out / "Events" / name
        destination.mkdir(parents=True, exist_ok=True)
        for number in sorted(event_frames):
            shutil.copyfile(args.directory / name / (format(number, "04d") + ".png"),
                            destination / (format(number, "04d") + ".png"))
    for name in ("Detail-RealTime.mp4", "Detail-QuarterSpeed.mp4"):
        shutil.copyfile(Path("Builds/CloudMotionAnalysis/UserVideo") / name, out / name)
    shutil.copyfile("Builds/CloudMotionAnalysis/Reproduced-LOD.png", out / "Reproduced-LOD.png")
    shutil.copyfile("Docs/CloudOceanMotion-Analysis-2026-10-19.md", out / "Analysis.md")
    source = out / "Source"
    source.mkdir(exist_ok=True)
    for path in (Path("Assets/LostSkiesClouds/Editor/CloudOceanMotionReview.cs"),
                 Path("Assets/LostSkiesClouds/Runtime/CloudHybridMeshCache.cs"),
                 Path("Assets/LostSkiesClouds/Runtime/CloudHybridMesh.compute"),
                 Path("Assets/LostSkiesClouds/Runtime/CloudCellView.cs"),
                 Path("Assets/LostSkiesClouds/Runtime/CloudOrbitValidation.cs"), Path(__file__)):
        shutil.copyfile(path, source / path.name)
    page = '''<!doctype html><meta charset="utf-8"><title>운해 동적 불안정 분석</title>
<style>body{background:#17232f;color:#eef4fa;font:16px system-ui;margin:24px}a{color:#8bd7ff}.row{display:flex;gap:12px}section{width:50%}video,img{width:100%}select,button,input{font:inherit}pre{white-space:pre-wrap}canvas{width:100%;background:#0d1822}input{width:65%}</style>
<h1>운해 동적 불안정 분석</h1><p>원본 3초 전후의 빠른 형태 교체와 독립 재현입니다. 정지 사진 점수로 안정성을 판정하지 않습니다.</p>
<div class="row"><section><h2>사용자 원본 확대 · 실시간</h2><video src="Detail-RealTime.mp4" controls loop muted></video></section><section><h2>같은 프레임 · 0.25배</h2><video src="Detail-QuarterSpeed.mp4" controls loop muted></video></section></div>
<p><a href="Original.mp4">6.17초 원본 전체</a> · <a href="Summary.json">LOD 사건 목록</a> · <a href="Report.json">프레임별 실제 상태</a> · <a href="Analysis.md">분석과 수정 우선순위</a></p>
<h2>태양·바람 고정 · 동일 이동 경로</h2><p>운해만 격리합니다. 렌더 1920×1080 / 저장 960×540 / 30Hz 포즈 / 182m/s 전진+5.7m/s 상승입니다. 정확한 원본 카메라 입력을 복원한 것은 아닙니다. 추가 깊이 버퍼를 끈 원래 128MiB 예산이며 오프라인 기록 비용은 성능 자료가 아닙니다.</p>
<button id="play">재생 / 정지</button> <select id="rate"><option value="1">실시간</option><option value="0.25">0.25배</option></select><input id="seek" type="range" min="0" max="180" value="0"><span id="frame"></span>
<div class="row"><section><select id="left"></select><video id="a" muted playsinline></video></section><section><select id="right"></select><video id="b" muted playsinline></video></section></div>
<canvas id="chart" width="1200" height="150"></canvas><p>흰 선: 화면의 인접 프레임 RGB 차이(정상 이동 포함). 주황 선: 실제 표시 LOD 교체. 그래프를 클릭하면 해당 프레임으로 이동합니다.</p><pre id="stats"></pre>
<img src="Reproduced-LOD.png"><p>위 네 프레임은 태양·바람 고정에서 재현된 기하 교체입니다. 높이장 자체를 애니메이션한 결과가 아닙니다.</p>
<script>const data=DATA,summary=SUMMARY;const ids=['a','b'],seek=document.querySelector('#seek');let playing=false;
for(const id of ['left','right']){for(const row of summary.cases){const option=document.createElement('option');option.textContent=row.name;document.querySelector('#'+id).append(option)}}
document.querySelector('#left').value='Moving-Frozen';document.querySelector('#right').value='Moving-SurfaceLocked';
function selected(id){return document.querySelector(id==='a'?'#left':'#right').value}
function updateSources(){for(const id of ids){const v=document.querySelector('#'+id);v.src=selected(id)+'.mp4';v.playbackRate=+document.querySelector('#rate').value}show()}
function show(){let n=+seek.value;document.querySelector('#frame').textContent=n+' / 180 · '+(n/30).toFixed(3)+'s';document.querySelector('#stats').textContent=JSON.stringify(ids.map(id=>{const c=data.cases.find(x=>x.name===selected(id)),f=c.frames[n],s=summary.cases.find(x=>x.name===c.name);return {mode:c.name,frame:n,gridChanges:f.gridChanges,pending:f.pending,missing:f.missing,volumeObjects:f.volumeObjects,allGridSwaps:s.gridSwaps,events:s.events.filter(x=>Math.abs(x.frame-n)<4)}}),null,2);chart()}
function jump(n){playing=false;seek.value=n;for(const id of ids){const v=document.querySelector('#'+id);v.pause();v.currentTime=n/30}show()}
function chart(){const c=document.querySelector('#chart'),ctx=c.getContext('2d');ctx.clearRect(0,0,c.width,c.height);const row=data.cases.find(x=>x.name===selected('a')),max=Math.max(...row.frames.map(x=>x.screenLightMean),0.001);ctx.strokeStyle='#eff6ff';ctx.beginPath();row.frames.forEach((f,i)=>{const x=i/180*c.width,y=140-f.screenLightMean/max*125;if(i===0)ctx.moveTo(x,y);else ctx.lineTo(x,y)});ctx.stroke();ctx.strokeStyle='#ffab50';for(const f of row.frames){if(f.gridChanges){let x=f.index/180*c.width;ctx.beginPath();ctx.moveTo(x,0);ctx.lineTo(x,150);ctx.stroke()}}ctx.strokeStyle='#60e5d0';let x=+seek.value/180*c.width;ctx.beginPath();ctx.moveTo(x,0);ctx.lineTo(x,150);ctx.stroke()}
document.querySelector('#play').onclick=()=>{playing=!playing;for(const id of ids){const v=document.querySelector('#'+id);v.playbackRate=+document.querySelector('#rate').value;if(playing){if(v.ended)v.currentTime=0;v.play()}else v.pause()}};
seek.oninput=()=>jump(+seek.value);document.querySelector('#chart').onclick=e=>jump(Math.round(e.offsetX/e.currentTarget.clientWidth*180));for(const id of ['left','right'])document.querySelector('#'+id).onchange=updateSources;document.querySelector('#rate').onchange=()=>ids.forEach(id=>document.querySelector('#'+id).playbackRate=+document.querySelector('#rate').value);
function tick(){if(playing){const a=document.querySelector('#a'),b=document.querySelector('#b');seek.value=Math.min(180,Math.round(a.currentTime*30));if(Math.abs(a.currentTime-b.currentTime)>0.1)b.currentTime=a.currentTime;if(a.ended)playing=false;show()}requestAnimationFrame(tick)}updateSources();requestAnimationFrame(tick);</script>'''
    page = page.replace("DATA", json.dumps(report)).replace("SUMMARY", json.dumps(summary))
    (out / "index.html").write_text(page, encoding="utf-8")
    manifest = {"runtimeSourceSha256": report["runtimeSourceSha256"], "files": {}}
    for path in sorted(out.rglob("*")):
        if path.is_file() and path.name != "ExportManifest.json":
            manifest["files"][path.relative_to(out).as_posix()] = hashlib.sha256(path.read_bytes()).hexdigest()
    (out / "ExportManifest.json").write_text(json.dumps(manifest, indent=2), encoding="utf-8")
    for row in rows:
        print(row["name"], "swaps", row["gridSwaps"], "volume", row["maximumVolumeObjects"])
    archive = out.with_suffix(".zip")
    with zipfile.ZipFile(archive, "w", zipfile.ZIP_DEFLATED) as zipped:
        for path in sorted(out.rglob("*")):
            if path.is_file():
                zipped.write(path, path.relative_to(out))
    with zipfile.ZipFile(archive) as zipped:
        assert zipped.testzip() is None, "Archive CRC validation failed"
    print(archive)


if __name__ == "__main__":
    main()
