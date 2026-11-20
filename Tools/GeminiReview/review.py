"""Prepare immutable cloud evidence and request read-only, subscription Argon High reviews."""

import argparse
import hashlib
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import sys
from datetime import datetime, timedelta, timezone


HERE = Path(__file__).resolve().parent
WORKSPACE = HERE.parent.parent
MODEL = "gemini-4-argon-high"
DEFAULT_ROOT = Path("D:/AI/Codex/CloudVisualReview_2026-11-04")
SOURCE_BLENDER = Path("D:/AI/Codex/CloudLobe_03_2026-10-31")
SOURCE_UNITY = Path("D:/AI/Codex/CloudLobe03_Unity_2026-11-01")
API_VARIABLES = {
    "GEMINI_API_KEY", "GOOGLE_API_KEY", "GOOGLE_APPLICATION_CREDENTIALS",
    "GOOGLE_GENAI_USE_VERTEXAI", "GOOGLE_GENAI_USE_GCA", "GOOGLE_CLOUD_PROJECT",
    "GOOGLE_CLOUD_LOCATION", "ANTHROPIC_API_KEY", "OPENAI_API_KEY",
}


def read_json(path):
    """Read UTF-8 JSON, including PowerShell-authored files with a BOM."""
    return json.loads(Path(path).read_text(encoding="utf-8-sig"))


def write_json(path, value):
    """Write readable UTF-8 audit data without losing Korean text."""
    path = Path(path)
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(json.dumps(value, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")


def stamp():
    """Use the user's Korean timezone for human-facing run identifiers."""
    return datetime.now(timezone(timedelta(hours=9), "KST")).strftime("%Y%m%d-%H%M%S-%f")


def digest(path, algorithm="sha256"):
    """Hash the exact bytes submitted for review."""
    hasher = hashlib.new(algorithm)
    with Path(path).open("rb") as stream:
        for block in iter_read(stream):
            hasher.update(block)
    return hasher.hexdigest()


def iter_read(stream):
    """Yield bounded chunks so texture or GIF inputs do not require one large buffer."""
    while True:
        block = stream.read(1024 * 1024)
        if not block:
            return
        yield block


def subscription_environment():
    """Remove API credentials and API-provider selectors only in the child process."""
    environment = os.environ.copy()
    for name in API_VARIABLES:
        environment.pop(name, None)
    # The official CLI self-updater must not replace the checksum-pinned executable mid-review.
    environment['AGY_CLI_DISABLE_AUTO_UPDATE'] = 'true'
    return environment


def session_settings():
    """Keep the reviewer on account login and prohibit all editor/shell/MCP mutations."""
    return {
        "modelProvider": "",
        "useG1Credits": False,
        "customModelsConfig": {},
        "gcp": {},
        "agentMode": "",
        "toolPermission": "request-review",
        "allowNonWorkspaceAccess": False,
        "permissions": {
            "allow": [],
            "ask": [],
            "deny": [
                "write_file(*)", "command(*)", "mcp(*)", "read_url(*)", "execute_url(*)",
            ],
        },
    }


def executable(override=None):
    """Accept only the pinned official binary; never silently switch CLI or model."""
    path = Path(override or WORKSPACE / ".utmp/GeminiReview/agy.exe").resolve()
    lock = read_json(HERE / "cli-lock.json")
    if lock["model"] != MODEL or lock["provider"] != "google-account-subscription":
        raise ValueError("The model/provider lock has been changed; review it explicitly.")
    if not path.is_file():
        raise ValueError("CLI missing. Run Install-ReviewCLI.ps1 first.")
    if digest(path, "sha512") != lock["sha512"]:
        raise ValueError("CLI SHA-512 differs from the pinned release. No fallback allowed.")
    return path


def cli_call(binary, arguments, cwd, timeout=45, stdin=None):
    """Invoke without a shell, preserve Unicode and separate diagnostic output."""
    return subprocess.run(
        [str(binary), *arguments], cwd=cwd, input=stdin, capture_output=True,
        encoding="utf-8", errors="replace", timeout=timeout,
        env=subscription_environment(), shell=False,
    )


def logged_cli_call(binary, arguments, cwd, run, stdin, timeout):
    """Write live review events to disk so long video analyses remain observable."""
    stdout_path = run / "events.ndjson"
    stderr_path = run / "stderr.txt"
    with stdout_path.open("w", encoding="utf-8") as output, stderr_path.open("w", encoding="utf-8") as errors:
        process = subprocess.Popen(
            [str(binary), *arguments], cwd=cwd, stdin=subprocess.PIPE,
            stdout=output, stderr=errors, encoding="utf-8", errors="replace",
            env=subscription_environment(), shell=False,
        )
        try:
            process.communicate(input=stdin, timeout=timeout)
        except subprocess.TimeoutExpired:
            process.kill()
            process.communicate()
            raise ValueError(f"Review timed out; live partial logs retained in {run}. No fallback.")
    return subprocess.CompletedProcess(
        process.args, process.returncode,
        stdout_path.read_text(encoding="utf-8"), stderr_path.read_text(encoding="utf-8"),
    )


def safe_file(packet, relative):
    """Reject path traversal and symlink escapes from the selected evidence packet."""
    path = (packet / relative).resolve()
    if not path.is_relative_to(packet.resolve()) or not path.is_file():
        raise ValueError(f"Invalid packet file: {relative}")
    return path


def verify_packet(packet):
    """Fail if any frozen reference, goal, capture, or audit file changed."""
    manifest = read_json(packet / "manifest.json")
    for item in manifest["files"]:
        path = safe_file(packet, item["path"])
        if digest(path) != item["sha256"]:
            raise ValueError(f"Evidence changed: {item['path']}")
    ids = [image["id"] for image in manifest["images"]]
    if len(ids) != len(set(ids)):
        raise ValueError("Duplicate image IDs.")
    listed = {item["path"] for item in manifest["files"]}
    for image in manifest["images"]:
        if image["path"] not in listed:
            raise ValueError("Image is not covered by the evidence hashes.")
    return manifest


def copy_input(source, target, records, role):
    """Copy a selected source verbatim and retain provenance independently of its role."""
    source = Path(source)
    target.parent.mkdir(parents=True, exist_ok=True)
    shutil.copyfile(source, target)
    records.append({"target": target, "source": str(source), "role": role})


def prepare(output_root, request_path=None):
    """Freeze shared references plus either the known V3 baseline or new GPT-selected captures."""
    from PIL import Image

    packet = output_root / "packets" / (stamp() + "-prepared")
    packet.mkdir(parents=True, exist_ok=False)
    records = []
    images = []
    for name in ["SHARED_GOALS_KO.md", "REVIEW_PROTOCOL_KO.md"]:
        copy_input(WORKSPACE / "Docs/GeminiVisualReview" / name,
                   packet / "context" / name, records, "shared-contract")
    sources = [
        (Path("C:/Users/pgu51/Downloads/gemini-conversation-2026-10-31-18-52-42.md"),
         "context/original_discussion.md", "historical-analysis"),
        (SOURCE_BLENDER / "README_KO.md", "context/blender_v3_facts.md", "baseline-facts"),
        (SOURCE_UNITY / "GEMINI_EVALUATION.md", "context/unity_v3_facts.md", "baseline-facts"),
        (SOURCE_UNITY / "Validation/Environment.json", "validation/Environment.json", "baseline-audit"),
        (SOURCE_UNITY / "Validation/LiveCaptureSet.json", "validation/LiveCaptureSet.json", "baseline-audit"),
        (SOURCE_UNITY / "Validation/ImportValidation.json", "validation/ImportValidation.json", "baseline-audit"),
        (SOURCE_UNITY / "01_Input/Gemini_HDRP_Guidance.txt", "context/historical_gemini_guidance.txt", "historical-analysis"),
        (SOURCE_BLENDER / "01_Source/1000010534.gif", "references/1000010534.gif", "primary-reference-original"),
    ]
    for source, relative, role in sources:
        copy_input(source, packet / relative, records, role)
    gif_path = packet / "references/1000010534.gif"
    with Image.open(gif_path) as gif:
        frame_indices = sorted({0, gif.n_frames // 3, (2 * gif.n_frames) // 3})
        for index in frame_indices:
            gif.seek(index)
            target = packet / f"references/gif-frame-{index:04d}.png"
            gif.convert("RGB").save(target)
            records.append({"target": target, "source": str(sources[-1][0]),
                            "role": "primary-reference-frame", "gif_frame_index": index})
            images.append({"id": f"reference-gif-{index}", "path": target.relative_to(packet).as_posix(),
                           "role": "primary-reference", "view": f"GIF frame {index}"})
    for period in ["Day", "Sunset", "Night"]:
        target = packet / f"references/concept-{period}.png"
        copy_input(WORKSPACE / f"Docs/ArtReferences/FinalConcept/{period}.png",
                   target, records, "supplementary-concept")
        images.append({"id": f"concept-{period.lower()}", "path": target.relative_to(packet).as_posix(),
                       "role": "supplementary-reference", "view": period})
    if request_path:
        request = read_json(request_path)
        if not request.get("revision") or not request.get("project") or not request.get("capture_conditions"):
            raise ValueError("Request must declare revision, project and capture_conditions.")
        for item in request["images"]:
            source = Path(item["path"])
            image_id = item["id"]
            if not re.fullmatch(r"[a-zA-Z0-9_-]+", image_id):
                raise ValueError("Use simple unique image IDs, not paths.")
            target = packet / "captures" / (image_id + source.suffix.lower())
            if target.exists():
                raise ValueError("Duplicate capture target.")
            copy_input(source, target, records, "candidate-capture")
            images.append({"id": image_id, "path": target.relative_to(packet).as_posix(),
                           "role": item["role"], "view": item.get("view", "unknown")})
    else:
        request = {
            "revision": "CloudLobe03-existing-baseline",
            "project": "D:/Dev/testCloud",
            "scene": "Assets/CloudLobe03/Scenes/CloudLobe03Review.unity",
            "capture_conditions": {
                "camera": "orthographic; see preserved V3 evidence for exact per-view camera",
                "lighting_and_exposure": "fixed art-lighting; Exposure 0; Tonemapping None",
                "anti_aliasing": "None", "resolution": "1280x1024 individual Unity renders",
                "render_scale": "unknown", "brush": "D_ReferenceDab except named variants",
                "depth_offset_meters": "0 except Play_Close_Depth015=0.15",
                "capture_mode": "Normal HDRP player-loop targetTexture",
                "frame_evidence": "validation/LiveCaptureSet.json",
            },
            "question": "준비 점검 기준 자료이며 이번 단계에서 구름 코드 수정을 시작하지 않는다.",
        }
        names = ["Blender_V3_Reference.png", "Play_Front.png", "Play_close.png", "Play_back.png",
                 "Play_left.png", "Play_right.png", "Play_top.png", "Play_Close_Depth015.png",
                 "Variant_A_Cotton.png", "Variant_B_Sponge.png", "Variant_C_Filament.png",
                 "Variant_D_ReferenceDab.png", "Unity_Brush_Comparison.jpg", "Unity_Review_Board.jpg"]
        for name in names:
            target = packet / "captures" / name
            copy_input(SOURCE_UNITY / "Renders" / name, target, records, "existing-baseline-capture")
            images.append({"id": Path(name).stem, "path": target.relative_to(packet).as_posix(),
                           "role": "baseline", "view": Path(name).stem})
    write_json(packet / "request.json", request)
    if "shared_reference_ids" in request:
        shared_ids = set(request["shared_reference_ids"])
        images = [item for item in images if item["role"] not in {"primary-reference", "supplementary-reference"} or item["id"] in shared_ids]
    records.append({"target": packet / "request.json", "source": "GPT-prepared request", "role": "request"})
    files = []
    for record in records:
        target = record["target"]
        entry = {key: value for key, value in record.items() if key != "target"}
        entry.update({"path": target.relative_to(packet).as_posix(), "sha256": digest(target),
                      "bytes": target.stat().st_size})
        files.append(entry)
    for item in images:
        with Image.open(packet / item["path"]) as image:
            item["width"], item["height"] = image.size
    write_json(packet / "manifest.json", {"schema_version": 1, "prepared_at_kst": stamp(),
               "model_required": MODEL, "provider_required": "google-account-subscription",
               "files": files, "images": images})
    verify_packet(packet)
    return packet


def preflight(binary, directory):
    """Verify exact active model and account quota without sending an inference prompt."""
    directory.mkdir(parents=True, exist_ok=True)
    settings = directory / "session.settings.json"
    write_json(settings, session_settings())
    common = ["--model", MODEL, "--settings", str(settings.resolve()),
              "--output-format", "json", "--print-timeout", "30s"]
    outcomes = {}
    for command in ["model", "usage"]:
        result = cli_call(binary, ["-p", "/" + command, *common], directory)
        (directory / f"{command}.stderr.txt").write_text(result.stderr, encoding="utf-8")
        (directory / f"{command}.raw.json").write_text(result.stdout, encoding="utf-8")
        if result.returncode != 0:
            raise ValueError(f"CLI /{command} failed; check saved diagnostics. No fallback.")
        envelope = json.loads(result.stdout)
        if envelope.get("status") != "SUCCESS":
            raise ValueError(f"CLI /{command} did not succeed.")
        outcomes[command] = envelope
    selected = outcomes["model"].get("command", {}).get("data", {})
    if selected.get("id") != MODEL or selected.get("effort") != "high":
        raise ValueError("CLI did not select Argon High. No fallback.")
    quota = outcomes["usage"].get("command", {}).get("data", {}).get("groups", [])
    if not any("Argon" in group.get("name", "") for group in quota):
        raise ValueError("Subscription Argon quota not confirmed. API path will not be used.")
    write_json(directory / "preflight.json", {
        "model": selected, "subscription_argon_quota_confirmed": True,
        "use_additional_ai_credits": False, "api_credentials_removed_from_child": sorted(API_VARIABLES),
        "binary_sha512": digest(binary, "sha512"), "checked_at_kst": stamp(),
    })
    return settings


def validate_review(value, expected_ids, purpose):
    """Reject incomplete reviews, fabricated image IDs, invalid regions or wrong-purpose output."""
    if value.get("purpose") != purpose:
        raise ValueError("Review purpose mismatch.")
    if value.get("verdict") not in {"preflight_only", "needs_revision", "ready_for_gpt_review", "insufficient_evidence"}:
        raise ValueError("Invalid review verdict.")
    if purpose == "preparation-smoke" and value["verdict"] != "preflight_only":
        raise ValueError("A preparation smoke test cannot approve an asset.")
    if purpose == "visual-review" and value["verdict"] == "preflight_only":
        raise ValueError("Full review returned a smoke-test verdict.")
    seen = value.get("seen_images", [])
    seen_ids = [item["image_id"] for item in seen]
    missing = value.get("missing_image_ids", [])
    if len(seen_ids) != len(set(seen_ids)) or len(missing) != len(set(missing)):
        raise ValueError("Duplicate image report.")
    if set(seen_ids) & set(missing) or set(seen_ids) | set(missing) != set(expected_ids):
        raise ValueError("Every submitted image must be seen or explicitly missing.")
    if missing:
        raise ValueError("Images were not read. Save the response but do not accept the review.")
    if not all(item.get("visual_description", "").strip() for item in seen):
        raise ValueError("Image descriptions are required.")
    for finding in value.get("findings", []):
        if finding["image_id"] not in seen_ids:
            raise ValueError("Finding references an unseen image.")
        region = finding["region_xywh"]
        if len(region) != 4 or not all(isinstance(number, (int, float)) and 0 <= number <= 1 for number in region):
            raise ValueError("Finding region must use normalized xywh.")
        x, y, width, height = region
        if width <= 0 or height <= 0 or x + width > 1.00001 or y + height > 1.00001:
            raise ValueError("Finding region extends outside the image.")
        if finding["priority"] not in {"P0", "P1", "P2", "P3"}:
            raise ValueError("Invalid priority.")
        if finding["confidence"] not in {"low", "medium", "high"}:
            raise ValueError("Invalid confidence.")
        for field in ["observation", "hypothesis", "suggestion", "verification"]:
            if not finding.get(field, "").strip():
                raise ValueError(f"Finding lacks {field}.")
    if not value.get("shared_goal_understanding") or not isinstance(value.get("not_assessable"), list):
        raise ValueError("Review lacks common goal understanding or limits.")
    for segment in value.get("temporal_segments", []):
        if segment["end_seconds"] < segment["start_seconds"]:
            raise ValueError("Temporal evidence has reversed timestamps.")
        if segment["evidence_image_id"] not in seen_ids:
            raise ValueError("Temporal evidence refers to an unseen image.")


def audit_events(events, selected, packet):
    """Require runtime model metadata and actual completed image reads, not self-reported vision."""
    initial = [event.get("init", {}) for event in events if event.get("event") == "init"]
    if not initial or any(item.get("model") != MODEL for item in initial):
        raise ValueError("Runtime event metadata does not confirm Argon High.")
    opened = set()
    completed_reads = []
    for event in events:
        step = event.get("step_update", {})
        if step.get("step_type") != "tool":
            continue
        tool = step.get("tool_name")
        if tool == "finish":
            # CLI 1.5 can serialize schema responses as its native completion tool.
            continue
        if tool not in {"read_file", "view_file"}:
            raise ValueError(f"Reviewer used a non-read tool: {tool}. Do not accept the run.")
        parameters = step.get("tool_info", {}).get("parameters", {})
        path_text = parameters.get("Path") or parameters.get("file_path") or parameters.get("AbsolutePath")
        if not path_text:
            raise ValueError("Image read path is absent from CLI events.")
        path = Path(path_text).resolve()
        if not path.is_relative_to(packet.resolve()):
            raise ValueError("Reviewer accessed a file outside the evidence packet.")
        if step.get("state") == "DONE" and not step.get("error"):
            opened.add(path)
            completed_reads.append(str(path))
    for item in selected:
        if safe_file(packet, item["path"]) not in opened:
            raise ValueError(f"No completed image read recorded for {item['id']}.")
    return {"runtime_model": initial[0]["model"], "completed_reads": completed_reads,
            "all_selected_images_read": True, "only_read_or_completion_tools_observed": True}


def review(binary, packet, purpose, resume_from=None):
    """Run a single image-only review, archive raw events, and never apply returned instructions."""
    manifest = verify_packet(packet)
    run = packet.parent.parent / "runs" / (stamp() + "-" + purpose)
    settings = preflight(binary, run)
    selected = manifest["images"]
    if purpose == "preparation-smoke":
        selected = [selected[0], next(item for item in selected if item["id"] == "Play_Front")]
    prior_events = []
    prior_conversation = None
    if resume_from:
        prior_submission = read_json(resume_from / "submitted.json")
        if prior_submission["manifest_sha256"] != digest(packet / "manifest.json") or prior_submission["images"] != selected:
            raise ValueError("Continuation must use the identical frozen packet and image selection.")
        prior_events = [json.loads(line) for line in (resume_from / "events.ndjson").read_text(encoding="utf-8").splitlines() if line.strip()]
        # A partial result may already have read every image; retain that evidence explicitly.
        prior_initial = next(event for event in prior_events if event.get("event") == "init")
        prior_conversation = prior_initial["conversation_id"]
        shutil.copyfile(resume_from / "events.ndjson", run / "prior.events.ndjson")
        write_json(run / "continued_from.json", {"run": str(resume_from),
                   "events_sha256": digest(resume_from / "events.ndjson"), "conversation_id": prior_conversation})
    request = read_json(packet / "request.json")
    contract = []
    for name in ["SHARED_GOALS_KO.md", "REVIEW_PROTOCOL_KO.md"]:
        contract.append((packet / "context" / name).read_text(encoding="utf-8"))
    prompt = "\n\n".join(contract)
    prompt += "\n\n평가 목적: " + purpose + "\n요청 메타데이터:\n" + json.dumps(request, ensure_ascii=False)
    prompt += "\n\n다음 이미지를 이미지 읽기 도구로 각각 실제로 열어 보라. 텍스트 경로만으로 평가하지 말라.\n"
    for item in selected:
        prompt += json.dumps({**item, "absolute_path": str(safe_file(packet, item["path"]))}, ensure_ascii=False) + "\n"
    prompt += "\n이번 실행에서는 위 이미지 목록만 필수다. 다른 이미지가 열렸다고 주장하지 말라. "
    prompt += "도구는 이미지 읽기(read_file/view_file)만 사용하라. 코드 파일이나 원본 프로젝트를 읽거나 수정하지 말라. 셸/MCP/웹/하위 에이전트를 사용하지 말라. "
    prompt += "응답은 한국어로 작성하라. preparation-smoke면 시각적으로 본 이미지 설명과 공통 목표 이해만 기록하고 findings는 비워라. "
    prompt += "구름 수정이나 상세 평가를 시작하지 말라. 시각 품질 통과 판정을 하지 말라.\n" if purpose == "preparation-smoke" else "\n"
    if prior_conversation:
        prompt += "\n동일한 고정 패킷의 이전 실행에서 이미지 읽기를 완료한 직후 출력 시간제한에 도달했다. 이미 읽은 이미지를 반복해서 열 필요는 없다. 같은 대화에서 위 요청의 최종 구조화 분석 응답을 완성하라.\n"
    (run / "prompt.txt").write_text(prompt, encoding="utf-8")
    write_json(run / "submitted.json", {"packet": str(packet), "manifest_sha256": digest(packet / "manifest.json"),
               "purpose": purpose, "model_required": MODEL, "images": selected})
    schema_path = HERE / "review.schema.json"
    shutil.copyfile(schema_path, run / "review.schema.json")
    shutil.copyfile(HERE / "cli-lock.json", run / "cli-lock.json")
    # Streaming input avoids Windows command-line limits and preserves long Korean prompts.
    arguments = ["--model", MODEL, "--settings", str(settings.resolve()),
                 "--input-format", "stream-json", "--output-format", "stream-json",
                 "--json-schema", str(schema_path), "--print-timeout", "10m", "--disable-slash-commands"]
    if prior_conversation:
        arguments.extend(["--conversation", prior_conversation])
    input_line = json.dumps({"event": "user", "message": {"content": prompt}}, ensure_ascii=False) + "\n"
    write_json(run / "invocation.json", {"binary": str(binary), "arguments": arguments,
               "cwd": str(packet), "runner_sha256": digest(Path(__file__))})
    try:
        result = logged_cli_call(binary, arguments, packet, run, input_line, timeout=630)
    except subprocess.TimeoutExpired as error:
        # Preserve partial evidence even when a server or authentication flow times out.
        for name, content in [("events.ndjson", error.stdout), ("stderr.txt", error.stderr)]:
            if isinstance(content, bytes):
                content = content.decode("utf-8", errors="replace")
            (run / name).write_text(content or "", encoding="utf-8")
        raise ValueError(f"Gemini timed out; partial logs saved in {run}. No fallback.") from error
    (run / "events.ndjson").write_text(result.stdout, encoding="utf-8")
    (run / "stderr.txt").write_text(result.stderr, encoding="utf-8")
    if result.returncode != 0:
        raise ValueError(f"Gemini execution failed ({result.returncode}); see {run}. No fallback.")
    events = [json.loads(line) for line in result.stdout.splitlines() if line.strip()]
    finals = [event["result"] for event in events if event.get("event") == "result"]
    if len(finals) != 1 or finals[0].get("status") != "SUCCESS":
        raise ValueError(f"No single successful review result; see {run}.")
    envelope = finals[0]
    write_json(run / "result.raw.json", envelope)
    if envelope.get("finished_reason") == "print_timeout" or not (envelope.get("structured_output") or envelope.get("response")):
        raise ValueError(f"Incomplete response; image-read events saved in {run}. Explicit same-packet continuation is available.")
    value = envelope.get("structured_output")
    if value is None:
        value = json.loads(envelope["response"])
    write_json(run / "review.returned.json", value)
    verify_packet(packet)
    event_audit = audit_events(prior_events + events, selected, packet)
    write_json(run / "event_audit.json", event_audit)
    validate_review(value, [item["id"] for item in selected], purpose)
    write_json(run / "review.accepted.json", value)
    write_json(run / "acceptance.json", {"accepted": True, "purpose": purpose,
               "packet_hashes_unchanged": True, "image_descriptions_complete": True,
               "model_pin_verified_by_cli_and_runtime": True, "image_read_events_verified": True,
               "code_changes_applied": False,
               "note": "Completed read events and descriptions confirm image delivery, not accuracy of every visual judgement."})
    return run


def main():
    """Expose preparation and explicit review as separate actions."""
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("action", choices=["prepare", "verify", "preflight", "smoke", "review"])
    parser.add_argument("--output-root", type=Path, default=DEFAULT_ROOT)
    parser.add_argument("--packet", type=Path)
    parser.add_argument("--request", type=Path)
    parser.add_argument("--cli")
    parser.add_argument("--resume-from", type=Path, help="Explicit failed run from the identical frozen packet; never resumes unrelated context")
    arguments = parser.parse_args()
    if arguments.action == "prepare":
        print(prepare(arguments.output_root.resolve(), arguments.request))
        return
    if arguments.action == "preflight":
        target = arguments.output_root.resolve() / "checks" / stamp()
        preflight(executable(arguments.cli), target)
        print(target)
        return
    if not arguments.packet:
        parser.error("--packet is required; never choose a stale capture implicitly.")
    packet = arguments.packet.resolve()
    if arguments.action == "verify":
        verify_packet(packet)
        print("Packet hashes and image IDs verified.")
        return
    purpose = "visual-review"
    if arguments.action == "smoke":
        purpose = "preparation-smoke"
    print(review(executable(arguments.cli), packet, purpose, arguments.resume_from))


if __name__ == "__main__":
    try:
        main()
    except (ValueError, OSError, KeyError, StopIteration, subprocess.TimeoutExpired) as error:
        print(f"Review pipeline stopped: {error}", file=sys.stderr)
        sys.exit(1)
