"""Verify paired Development/Release geometry runs without hiding missing data."""

import argparse
import json
from pathlib import Path


def read(path):
    """Read Unity/PowerShell JSON, including files with a UTF-8 BOM."""
    return json.loads(path.read_text(encoding="utf-8-sig"))


def main():
    """Check source/quality provenance and selected budgets; visual acceptance stays separate."""
    parser = argparse.ArgumentParser()
    parser.add_argument("directory", type=Path)
    args = parser.parse_args()
    root = args.directory.resolve()
    development = {x["mode"]: x for x in read(root / "Development/Summary.json")}
    release = {x["mode"]: x for x in read(root / "Release/Summary.json")}
    manifests = [read(root / kind / "build-manifest.json") for kind in ("Development", "Release")]
    qualities = {}
    run_count = {}
    raw_complete = True
    for kind in ("Development", "Release"):
        reports = [read(path) for path in (root / kind).glob("20*.json")]
        run_count[kind] = len(reports)
        for report in reports:
            quality = json.loads(report["quality"])
            previous = qualities.setdefault(report["mode"], quality)
            raw_complete &= quality == previous
            raw_complete &= report["completed"] and not report["failure"]
            raw_complete &= report["warmupPending"] == 0 and report["warmupResidencyMissing"] == 0
    mode = "Geometry-Indirect"
    gpu = development[mode]
    frame = release[mode]
    all_summaries = list(development.values()) + list(release.values())
    complete = len(development) == 7 and set(development) == set(release)
    complete &= all(x["runs"] == 3 and x["completedRuns"] == 3 for x in all_summaries)
    complete &= raw_complete and run_count == {"Development": 21, "Release": 21}
    same_source = manifests[0]["runtimeSourceSha256"] == manifests[1]["runtimeSourceSha256"]
    gpu_verified = gpu["cloudGpuMissing"] == 0 and gpu["cloudGpu"]["samples"] > 0
    maximum_bytes = max(x["maximumBytes"] for x in all_summaries)
    maximum_warmup_bytes = max(x["warmupMaximumBytes"] for x in all_summaries)
    memory_passed = max(maximum_bytes, maximum_warmup_bytes) <= 128 * 1048576
    no_fallback = all(x["fallbackFrames"] == 0 and x["proxyFrames"] == 0 for x in all_summaries)
    telemetry = all(x["geometryTelemetryAvailable"] for x in all_summaries)
    no_overflow = telemetry and all(x["adaptiveOverflowFrames"] == 0 for x in all_summaries)
    fhd = all(x["nonFhdFrames"] == 0 and x["resolutionTelemetryAvailable"] for x in all_summaries)
    official = gpu_verified and gpu["cloudGpu"]["mean"] <= 2 and gpu["cloudGpu"]["p95"] <= 3
    official &= frame["wall"]["p95"] <= 6.944444 and memory_passed
    experiment = gpu_verified and gpu["cloudGpu"]["mean"] <= 1.4 and gpu["cloudGpu"]["p95"] <= 2.2
    result = {
        "meaning": "Paired raw-run provenance and performance verification. This does not establish subpixel silhouette quality, artistic acceptance, or all flight conditions.",
        "selectedMode": mode,
        "runCounts": run_count,
        "completedAndSamePerModeQuality": complete,
        "sameRuntimeSource": same_source,
        "runtimeSourceSha256": manifests[0]["runtimeSourceSha256"],
        "allFramesFhd": fhd,
        "noReferenceOrProxyFrames": no_fallback,
        "noObservedVisibleAdaptiveOverflow": no_overflow,
        "logicalOwnedMemoryPassed": memory_passed,
        "maximumMeasuredOwnedBytes": maximum_bytes,
        "maximumWarmupCompletionOwnedBytes": maximum_warmup_bytes,
        "selectedCloudGpuVerified": gpu_verified,
        "selectedCloudGpu": gpu["cloudGpu"],
        "selectedReleaseWall": frame["wall"],
        "officialBudgetPassed": bool(official),
        "experimentGpuBudgetPassed": bool(experiment),
        "releaseStretch417Passed": frame["wall"]["p95"] <= 4.17,
        "performanceVerificationPassed": bool(complete and same_source and fhd and no_fallback and no_overflow and official and experiment),
        "subpixelSilhouetteAcceptance": "Not achieved; consult Contours.json and actual images.",
    }
    path = root / "Verification.json"
    path.write_text(json.dumps(result, indent=2), encoding="utf-8")
    print(json.dumps(result, indent=2))


if __name__ == "__main__":
    main()
