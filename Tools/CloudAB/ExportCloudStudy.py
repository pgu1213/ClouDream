"""Export lossless Unity evidence and reviewed source without a localhost dependency."""
import argparse
import csv
import gzip
import hashlib
import json
import shutil
import subprocess
import zipfile
from pathlib import Path


def read(path):
    """Read Unity JSON with or without a BOM."""
    return json.loads(path.read_text(encoding="utf-8-sig"))


def source_hash(repo):
    """Match CloudHybridTools.RuntimeHash byte-for-byte, including source BOMs."""
    digest = hashlib.sha256()
    for path in sorted((repo / "Assets/LostSkiesClouds/Runtime").iterdir(), key=lambda p: p.name):
        if path.suffix.lower() in (".cs", ".hlsl", ".shader", ".compute"):
            digest.update(path.name.encode("utf-8"))
            digest.update(path.read_bytes())
    return digest.hexdigest()


def copy(source, target):
    """Preserve exact file bytes; never resize or retouch captured images."""
    target.parent.mkdir(parents=True, exist_ok=True)
    shutil.copyfile(source, target)


def benchmark(raw, target):
    """Preserve metadata and every raw frame/GPU sample as small compressed tables."""
    target.mkdir(parents=True, exist_ok=True)
    metadata = []
    frame_count = 0
    gpu_count = 0
    with gzip.open(target / "Frames.csv.gz", "wt", encoding="utf-8", newline="") as ff, gzip.open(target / "CloudGpu.csv.gz", "wt", encoding="utf-8", newline="") as gf:
        frames_writer = None
        gpu_writer = csv.writer(gf)
        gpu_writer.writerow(["report", "mode", "sample", "milliseconds"])
        for path in sorted(raw.glob("20*.json")):
            report = read(path)
            item = {k: v for k, v in report.items() if k not in ("frames", "cloudGpuSamples")}
            item["rawReport"] = path.name
            item["rawSha256"] = hashlib.sha256(path.read_bytes()).hexdigest()
            metadata.append(item)
            for frame in report["frames"]:
                row = {"report": path.name, "mode": report["mode"], **frame}
                row = {k: json.dumps(v) if isinstance(v, (dict, list)) else v for k, v in row.items()}
                if frames_writer is None:
                    frames_writer = csv.DictWriter(ff, fieldnames=list(row))
                    frames_writer.writeheader()
                frames_writer.writerow(row)
                frame_count += 1
            for index, value in enumerate(report.get("cloudGpuSamples", [])):
                gpu_writer.writerow([path.name, report["mode"], index, value])
                gpu_count += 1
    (target / "RunIndex.json").write_text(json.dumps(metadata, ensure_ascii=False, indent=2), encoding="utf-8")
    for name in ("Summary.json", "build-manifest.json", "Shutdown.json"):
        if (raw / name).exists():
            copy(raw / name, target / name)
    return {"reports": len(metadata), "frames": frame_count, "gpuSamples": gpu_count}


def main():
    """Reject mixed source revisions before exporting a self-contained review kit."""
    parser = argparse.ArgumentParser()
    parser.add_argument("--static", type=Path, required=True)
    parser.add_argument("--sunset", type=Path, required=True)
    parser.add_argument("--night", type=Path, required=True)
    parser.add_argument("--roundtrip", type=Path, required=True)
    parser.add_argument("--orbit", type=Path, required=True)
    parser.add_argument("--evidence", type=Path, required=True)
    parser.add_argument("--output", type=Path, required=True)
    args = parser.parse_args()
    repo = Path.cwd().resolve()
    runtime = source_hash(repo)
    for folder in (args.static, args.sunset, args.night, args.roundtrip):
        report = read(folder / "Report.json")
        expected = 124 if folder == args.roundtrip else 24
        if len(report["shots"]) != expected or not report["completed"] or report["runtimeSourceSha256"] != runtime:
            raise RuntimeError("Incomplete or mixed-source capture: " + str(folder))
    for kind in ("Development", "Release"):
        if read(args.evidence / kind / "build-manifest.json")["runtimeSourceSha256"] != runtime:
            raise RuntimeError("Build source does not match current code")
    orbit = read(args.orbit / "Report.json")
    if len(orbit["results"]) != 4 or any(r["frames"] != 61 or not r["measurementValid"] for r in orbit["results"]):
        raise RuntimeError("Incomplete rendered reprojection study")
    if read(args.orbit / "SourceManifest.json")["runtimeSourceSha256"] != runtime:
        raise RuntimeError("Orbit source association does not match current code")
    for name in ("Play", "Play-Repeat"):
        if not read(repo / "Docs/Validation/CloudDisplacement" / name / "Play-Validation.json")["passed"]:
            raise RuntimeError("Play validation did not pass: " + name)
    out = args.output.resolve()
    out.mkdir(parents=True, exist_ok=True)
    for source, destination in ((args.static, "Static"), (args.roundtrip, "Roundtrip"), (args.orbit, "Orbit")):
        for path in source.rglob("*"):
            if path.is_file() and path.suffix.lower() in (".png", ".html", ".json", ".csv"):
                copy(path, out / destination / path.relative_to(source))
    for label, folder in (("Day", args.static), ("Sunset", args.sunset), ("Night", args.night)):
        copy(folder / "Report.json", out / "Styles" / label / "Report.json")
        for name in ("All-A-Baseline.png", "All-F-ConceptArt.png", "All-G-Combined.png"):
            copy(folder / name, out / "Styles" / label / name)
        copy(repo / "Docs/ArtReferences/FinalConcept" / (label + ".png"), out / "ConceptArt" / (label + ".png"))
    counts = {kind: benchmark(args.evidence / kind, out / "Evidence" / kind) for kind in ("Development", "Release")}
    copy(args.evidence / "Verification.json", out / "Evidence/Verification.json")
    for path in (repo / "Docs/Validation/CloudDisplacement").rglob("*"):
        if path.is_file() and path.suffix in (".json", ".png", ".md"):
            copy(path, out / "Validation" / path.relative_to(repo / "Docs/Validation/CloudDisplacement"))
    validation_index = out / "Validation/README.md"
    validation_index.write_text(validation_index.read_text(encoding="utf-8").replace(
        "(../../CloudDisplacement-", "(../CloudDisplacement-"), encoding="utf-8")
    for path in (repo / "Assets/LostSkiesClouds/Runtime").iterdir():
        if path.is_file():
            copy(path, out / "Source" / path.relative_to(repo))
    for name in ("CloudGeometryReview.cs", "CloudRoundtripReview.cs", "CloudHybridValidation.cs", "CloudHybridTools.cs"):
        path = repo / "Assets/LostSkiesClouds/Editor" / name
        copy(path, out / "Source" / path.relative_to(repo))
    for path in (repo / "Tools/CloudAB").iterdir():
        if path.is_file() and path.suffix in (".py", ".ps1"):
            copy(path, out / "Source" / path.relative_to(repo))
    for path in (repo / "Docs/ArtReferences/FinalConcept").iterdir():
        if path.is_file():
            copy(path, out / "ArtReferences/FinalConcept" / path.name)
    for name in ("CloudDisplacement-Implementation-2026-10-19.md",):
        document = (repo / "Docs" / name).read_text(encoding="utf-8")
        (out / name).write_text(document.replace("(Validation/CloudDisplacement/", "(Validation/"), encoding="utf-8")
    patch = subprocess.run(["git", "diff", "--no-ext-diff"], cwd=repo, capture_output=True, check=True).stdout
    (out / "WorkingTree.patch").write_bytes(patch)
    (out / "README_KO.md").write_text("""# ClouDream 실제 렌더 검토 자료

압축 해제 후 index.html을 열면 됩니다. localhost 서버가 필요 없습니다.

- Static: 동일 카메라에서 대표 구름/운해/전체 A~G와 Reference 비교.
- Roundtrip: A/G의 실제 120도 왕복 PNG 시퀀스와 동일 포즈 차이.
- Orbit: A/C/E/F의 실제 120도 회전과 선형 L/T 재투영 검사. 원래 기록기는 소스 해시를 포함하지 않아 SourceManifest에 동일 소스 연결 근거를 따로 남겼습니다.
- Styles: 낮·석양·밤의 실제 렌더. ConceptArt는 사용자가 제공한 원본 PNG의 바이트 동일 복사본.
- Evidence: 동일 소스 Development/Release 3회 교차 측정. 원본 모든 프레임/GPU 표본을 CSV.GZ로 보존.
- Source: 미커밋 작업 트리의 검토용 코드. 전체 Unity 프로젝트 배포본은 아닙니다. 새 파일은 Source에 포함하고 기존 파일 변경은 WorkingTree.patch로도 제공.

색은 sRGB로 저장한 실제 렌더, T는 선형 물리 투과율입니다. 이미지를 재생성하거나 보정하지 않았습니다. Reference는 형태 비교용이며 최종 스타일은 ConceptArt가 기준입니다. 성능 통과와 아트 채택은 별도 판정입니다. 운해 전용 보조 곡면과 경계 coverage 보정은 구현 완료로 표시하지 않습니다.
""", encoding="utf-8")
    verification = read(args.evidence / "Verification.json")
    styles = '<h2>동일 빌드 3회 교차 측정</h2><table><tr><th>모드</th><th>구름 GPU 평균/P95(ms)</th><th>Release 프레임 P95(ms)</th></tr>'
    for row in verification["results"]:
        gpu, wall = row["cloudGpu"], row["releaseWall"]
        styles += '<tr><td>' + row["mode"] + '</td><td>' + format(gpu["mean"], '.3f') + ' / ' + format(gpu["p95"], '.3f') + '</td><td>' + format(wall["p95"], '.3f') + '</td></tr>'
    styles += '</table><p>성능 통과는 최종 아트 채택을 의미하지 않습니다.</p><h2>낮·석양·밤</h2>' 
    for label in ("Day", "Sunset", "Night"):
        styles += '<h3>' + label + '</h3><div class="row"><section>A 기준선<img src="Styles/' + label + '/All-A-Baseline.png"></section><section>G 후보<img src="Styles/' + label + '/All-G-Combined.png"></section><section>원본 컨셉<img src="ConceptArt/' + label + '.png"></section></div>'
    (out / "index.html").write_text('<!doctype html><meta charset="utf-8"><title>ClouDream Cloud Study</title><style>body{font:16px system-ui;background:#17232f;color:#edf4fa;margin:24px}a{color:#8bd7ff}.row{display:flex;gap:12px}section{flex:1;width:0}img{width:100%}</style><h1>ClouDream 구름 비교</h1><p>실제 Unity 렌더 · PNG 원본 보존 · 미커밋 후보</p><p><a href="Static/Review.html">A~G 형태·조명 비교</a> · <a href="Roundtrip/Review.html">A/G 실제 왕복 회전</a> · <a href="Orbit/Review.html">A/C/E/F 회전·재투영</a> · <a href="Evidence/Verification.json">동일 소스 성능 검증</a></p>' + styles, encoding="utf-8")
    files = {}
    for path in sorted(out.rglob("*")):
        if path.is_file() and path.name != "ExportManifest.json":
            files[path.relative_to(out).as_posix()] = hashlib.sha256(path.read_bytes()).hexdigest()
    manifest = {"runtimeSourceSha256": runtime, "benchmarks": counts, "files": files}
    (out / "ExportManifest.json").write_text(json.dumps(manifest, indent=2), encoding="utf-8")
    archive = out.parent / (out.name + ".zip")
    with zipfile.ZipFile(archive, "w", compression=zipfile.ZIP_DEFLATED, compresslevel=6) as zipped:
        for path in sorted(out.rglob("*")):
            if path.is_file():
                zipped.write(path, path.relative_to(out))
    with zipfile.ZipFile(archive) as zipped:
        if zipped.testzip() is not None:
            raise RuntimeError("Archive CRC verification failed")
    print(json.dumps({"archive": str(archive), "bytes": archive.stat().st_size, "files": len(files), "runtimeSourceSha256": runtime, "benchmarks": counts}, indent=2))


if __name__ == "__main__":
    main()
