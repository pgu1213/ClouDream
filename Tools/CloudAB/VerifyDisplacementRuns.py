"""Verify matched A/B/C/D and lighting experiments from raw Player reports."""
import argparse
import json
from pathlib import Path


def read(path):
    """Read Unity JSON including a possible BOM."""
    return json.loads(path.read_text(encoding="utf-8-sig"))


def main():
    """Keep frame/GPU evidence and art acceptance separate for every mode."""
    parser = argparse.ArgumentParser()
    parser.add_argument("directory", type=Path)
    args = parser.parse_args()
    root = args.directory.resolve()
    manifests = [read(root / kind / "build-manifest.json") for kind in ("Development", "Release")]
    same_source = manifests[0]["runtimeSourceSha256"] == manifests[1]["runtimeSourceSha256"]
    summaries = {kind: {s["mode"]: s for s in read(root / kind / "Summary.json")} for kind in ("Development", "Release")}
    results = []
    expected = {"Displacement-A", "Displacement-B", "Displacement-C", "Displacement-D", "Displacement-E-Light", "Displacement-F-Art", "Displacement-G-Combined"}
    for name in sorted(expected):
        gpu = summaries["Development"].get(name)
        wall = summaries["Release"].get(name)
        qualities = []
        completed = same_source and gpu is not None and wall is not None
        for kind in ("Development", "Release"):
            reports = [read(p) for p in (root / kind).glob("20*.json")]
            selected = [r for r in reports if r["mode"] == name]
            completed &= len(selected) == 3
            for report in selected:
                completed &= report["completed"] and not report["failure"]
                completed &= report["warmupPending"] == 0 and report["warmupResidencyMissing"] == 0
                qualities.append(json.loads(report["quality"]))
        completed &= bool(qualities) and all(q == qualities[0] for q in qualities)
        valid_gpu = gpu is not None and gpu["cloudGpu"] is not None and gpu["cloudGpuMissing"] == 0
        budget = valid_gpu and wall is not None
        if budget:
            budget &= gpu["cloudGpu"]["mean"] <= 2 and gpu["cloudGpu"]["p95"] <= 3 and wall["wall"]["p95"] <= 6.944444
            for summary in (gpu, wall):
                budget &= max(summary["maximumBytes"], summary["warmupMaximumBytes"]) <= 128 * 1048576
                budget &= summary["nonFhdFrames"] == 0 and summary["fallbackFrames"] == 0 and summary["proxyFrames"] == 0
                budget &= summary["geometryTelemetryAvailable"] and summary["adaptiveOverflowFrames"] == 0
        results.append({"mode": name, "threePairedRunsSameQuality": bool(completed), "gpuVerified": valid_gpu,
                        "performanceBudgetPassed": bool(completed and budget),
                        "cloudGpu": gpu["cloudGpu"] if gpu else None, "releaseWall": wall["wall"] if wall else None,
                        "quality": qualities[0] if qualities else None})
    result = {"meaning": "Performance evidence only. Isolated contours, actual images and orbit are independent acceptance gates.",
              "allModesPresent": all(set(values) == expected for values in summaries.values()), "sameRuntimeSource": same_source, "runtimeSourceSha256": manifests[0]["runtimeSourceSha256"], "results": results}
    (root / "Verification.json").write_text(json.dumps(result, indent=2), encoding="utf-8")
    for row in results:
        print(row["mode"], "verified", row["threePairedRunsSameQuality"], "budget", row["performanceBudgetPassed"])


if __name__ == "__main__":
    main()
