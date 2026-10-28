"""Bundle actual footage, source and validation evidence without Editor logs or external uploads."""
import argparse
import hashlib
import json
import shutil
import zipfile
from pathlib import Path


def main():
    """Keep an offline package equivalent to the local comparison page."""
    parser = argparse.ArgumentParser()
    parser.add_argument("directory", type=Path)
    parser.add_argument("--performance", type=Path, required=True)
    parser.add_argument("--stress-a", type=Path)
    parser.add_argument("--stress-g", type=Path)
    args = parser.parse_args()
    out = args.directory
    report = Path("Docs/CloudOceanStability-Implementation-2026-10-20.md")
    shutil.copyfile(report, out / "Report.md")
    shutil.copytree("Docs/Validation/CloudOceanStability", out / "Evidence", dirs_exist_ok=True)
    for label, path in (("A", args.stress_a), ("G", args.stress_g)):
        if path is not None:
            shutil.copyfile(path, out / "Evidence" / ("Stress-" + label + "-Frames.json"))
    for build in ("Development", "Release"):
        destination = out / "Performance" / build
        destination.mkdir(parents=True, exist_ok=True)
        # Timing JSON and manifest only. Player/Editor logs are not part of this export.
        for path in (args.performance / build).glob("*.json"):
            shutil.copyfile(path, destination / path.name)
    source = out / "Source"
    source.mkdir(exist_ok=True)
    names = ("CloudHybridMeshCache.cs", "CloudOceanMorph.hlsl", "CloudHybridMesh.compute",
             "CloudHybridSurface.shader", "CloudHybridShape.hlsl", "CloudHybridSurfaceMaterial.hlsl",
             "CloudHybridQualityProfile.cs", "CloudHybridFrame.cs", "CloudMeshDiagnostic.cs",
             "CloudHybridRenderer.cs", "CloudABBenchmark.cs", "CloudLobeGpuValidation.cs",
             "CloudComparisonPanel.cs", "CloudComparisonRenderer.cs", "CloudHybridPass.cs", "CloudCellView.cs",
             "CloudOceanMorphProbe.cs")
    for name in names:
        shutil.copyfile(Path("Assets/LostSkiesClouds/Runtime") / name, source / name)
    shutil.copyfile("Assets/LostSkiesClouds/Editor/CloudOceanMotionReview.cs", source / "CloudOceanMotionReview.cs")
    for name in ("CompareOceanStability.py", "AnalyzeOceanTemporalFrames.py", "FinalizeOceanReview.py", "Summarize.ps1"):
        shutil.copyfile(Path("Tools/CloudAB") / name, source / name)
    page = (out / "index.html").read_text(encoding="utf-8")
    if 'id="long-review"' not in page:
        extra = '''<section id="long-review"><h2>60초 왕복 비행</h2><p>8초 주기로 같은 영역을 전진/후진합니다. A/G 각각 1801개의 연속 포즈이며 원본 프레임을 30fps로 인코딩했습니다.</p>
<div class="row"><div>A · 수정 후<video src="Stress-A-60s.mp4" controls muted preload="metadata"></video></div><div>G · 조명/컨셉 색 통합, 수정 후<video src="Stress-G-60s.mp4" controls muted preload="metadata"></video></div></div>
<p><a href="Report.md">구현·검증·남은 한계</a> · <a href="Evidence/Temporal-Pairs.json">모든 인접 프레임의 변화량</a> · <a href="Evidence/Provenance.json">소스 해시 대조</a> · <a href="Performance/Development/Summary.json">Development GPU 측정</a> · <a href="Performance/Release/Summary.json">Release 프레임 측정</a></p></section>'''
        page = page.replace("<canvas id=\"chart\"", extra + "<canvas id=\"chart\"")
    baseline_note = "‘수정 전’은 같은 소스에서 안정화 두 옵션을 끈 대조군입니다. 경계 좌표 보정은 공통입니다.<br>"
    if baseline_note not in page:
        page = page.replace("수정 전후의 초기 LOD", baseline_note + "수정 전후의 초기 LOD")
    (out / "index.html").write_text(page, encoding="utf-8")
    (out / "README.txt").write_text(
        "운해 형태 안정화 실제 렌더 비교\n\nindex.html을 브라우저로 열어 기존 A / 수정 A / 수정 G를 선택합니다.\n"
        "재생 속도 1 또는 0.25와 프레임 슬라이더로 연속 프레임 및 LOD 로그를 비교합니다.\n"
        "아래에는 A/G 각각 60초 왕복 영상이 있습니다. 모든 영상은 실제 렌더 PNG를 인코딩했습니다.\n"
        "Report.md에 변경 내용, 성능, 검증 범위와 남은 정밀도 한계를 기록했습니다.\n"
        "화면 차이 수치는 정상 시차/가림도 포함하므로 예술적 합격 점수가 아닙니다.\n"
        "수정 전은 같은 소스의 안정화 두 옵션 OFF 대조군이며 경계 좌표 보정은 공통입니다.\n"
        "Source는 관련 현재 코드, Evidence는 검증 결과, Performance는 원본 타이밍 JSON입니다.\n"
        "60초 연속 프레임 로그는 Evidence/Stress-A-Frames.json 및 Stress-G-Frames.json입니다.\n"
        "외부 CDN이나 서버 없이 압축을 푼 폴더에서도 재생할 수 있습니다.\n", encoding="utf-8")
    manifest = {}
    for path in sorted(out.rglob("*")):
        if path.is_file() and path.name != "ExportManifest.json":
            manifest[path.relative_to(out).as_posix()] = hashlib.sha256(path.read_bytes()).hexdigest()
    (out / "ExportManifest.json").write_text(json.dumps(manifest, indent=2), encoding="utf-8")
    archive = out.with_suffix(".zip")
    with zipfile.ZipFile(archive, "w", zipfile.ZIP_DEFLATED) as zipped:
        for path in sorted(out.rglob("*")):
            if path.is_file():
                zipped.write(path, path.relative_to(out))
    with zipfile.ZipFile(archive) as zipped:
        assert zipped.testzip() is None
    print(json.dumps({"files": len(manifest), "zip": str(archive), "bytes": archive.stat().st_size}))


if __name__ == "__main__":
    main()
