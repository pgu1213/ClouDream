"""Check the boundaries that prevent wrong-model, missing-evidence or code-execution acceptance."""

import copy
import os
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch

import review


class ReviewContractTests(unittest.TestCase):
    """Exercise rejection paths rather than testing Gemini's visual taste."""

    def good_result(self):
        """Build a minimal successful preparation response."""
        return {"purpose": "preparation-smoke", "verdict": "preflight_only",
                "shared_goal_understanding": "Painted cloud, GPT implements.",
                "seen_images": [{"image_id": "front", "visual_description": "Cloud silhouette."}],
                "missing_image_ids": [], "findings": [], "not_assessable": [], "summary": "Ready."}

    def test_api_credentials_not_in_child(self):
        """Preserve the host environment while removing every API selector from child processes."""
        with patch.dict(os.environ, {"GEMINI_API_KEY": "test-only-secret", "GOOGLE_GENAI_USE_VERTEXAI": "true"}):
            child = review.subscription_environment()
            self.assertNotIn("GEMINI_API_KEY", child)
            self.assertNotIn("GOOGLE_GENAI_USE_VERTEXAI", child)
            self.assertEqual(os.environ["GEMINI_API_KEY"], "test-only-secret")

    def test_reviewer_has_no_write_shell_or_mcp(self):
        """Verify the intended role is enforced through CLI permissions."""
        settings = review.session_settings()
        self.assertEqual(settings["modelProvider"], "")
        self.assertIs(settings["useG1Credits"], False)
        for permission in ["write_file(*)", "command(*)", "mcp(*)"]:
            self.assertIn(permission, settings["permissions"]["deny"])

    def test_smoke_cannot_approve_cloud(self):
        """Prevent image transport tests from becoming accidental quality approvals."""
        value = self.good_result()
        value["verdict"] = "ready_for_gpt_review"
        with self.assertRaises(ValueError):
            review.validate_review(value, ["front"], "preparation-smoke")

    def test_missing_or_fabricated_image_rejected(self):
        """Require every selected image and reject reports about other images."""
        for image_id in ["unsubmitted", "front"]:
            value = self.good_result()
            value["seen_images"][0]["image_id"] = image_id
            with self.assertRaises(ValueError):
                review.validate_review(value, ["front", "close"], "preparation-smoke")
        value = self.good_result()
        value["missing_image_ids"] = ["close"]
        with self.assertRaises(ValueError):
            review.validate_review(value, ["front", "close"], "preparation-smoke")

    def test_region_outside_image_rejected(self):
        """Make location evidence usable by rejecting invalid normalized rectangles."""
        value = self.good_result()
        value["purpose"] = "visual-review"
        value["verdict"] = "needs_revision"
        value["findings"] = [{"image_id": "front", "region_xywh": [.8, .2, .5, .2]}]
        with self.assertRaises(ValueError):
            review.validate_review(value, ["front"], "visual-review")

    def test_tampered_packet_rejected(self):
        """Reject a changed image before sending evidence for review."""
        with tempfile.TemporaryDirectory() as temporary:
            packet = Path(temporary)
            evidence = packet / "front.png"
            evidence.write_bytes(b"original")
            review.write_json(packet / "manifest.json", {
                "files": [{"path": "front.png", "sha256": review.digest(evidence)}],
                "images": [{"id": "front", "path": "front.png"}],
            })
            review.verify_packet(packet)
            evidence.write_bytes(b"changed")
            with self.assertRaises(ValueError):
                review.verify_packet(packet)

    def test_paths_cannot_escape_packet(self):
        """Do not let a manifest expose the parent project or unrelated local files."""
        with tempfile.TemporaryDirectory() as temporary:
            parent = Path(temporary)
            packet = parent / "packet"
            packet.mkdir()
            (parent / "outside.txt").write_text("outside", encoding="utf-8")
            with self.assertRaises(ValueError):
                review.safe_file(packet, "../outside.txt")

    def test_valid_smoke_contract(self):
        """Accept the intentionally limited valid preparation result."""
        review.validate_review(copy.deepcopy(self.good_result()), ["front"], "preparation-smoke")

    def test_wrong_runtime_model_rejected(self):
        """Even valid JSON from another model cannot pass the runtime audit."""
        events = [{"event": "init", "init": {"model": "gemini-4-argon-medium"}}]
        with self.assertRaises(ValueError):
            review.audit_events(events, [], Path.cwd())

    def test_image_self_report_without_read_event_rejected(self):
        """A model claiming to see an image must also have a completed tool record."""
        with tempfile.TemporaryDirectory() as temporary:
            packet = Path(temporary)
            (packet / "front.png").write_bytes(b"test")
            selected = [{"id": "front", "path": "front.png"}]
            events = [{"event": "init", "init": {"model": review.MODEL}}]
            with self.assertRaises(ValueError):
                review.audit_events(events, selected, packet)

    def test_non_read_tool_rejected(self):
        """A shell or mutator attempt disqualifies the reviewer trace."""
        events = [{"event": "init", "init": {"model": review.MODEL}},
                  {"event": "step_update", "step_update": {
                      "step_type": "tool", "state": "ACTIVE", "tool_name": "run_command"}}]
        with self.assertRaises(ValueError):
            review.audit_events(events, [], Path.cwd())

    def test_native_finish_is_not_a_mutator(self):
        """Accept the CLI's schema-completion event without allowing unrelated tool execution."""
        events = [{"event": "init", "init": {"model": review.MODEL}},
                  {"event": "step_update", "step_update": {
                      "step_type": "tool", "state": "DONE", "tool_name": "finish"}}]
        result = review.audit_events(events, [], Path.cwd())
        self.assertTrue(result["only_read_or_completion_tools_observed"])

    def test_reversed_temporal_interval_rejected(self):
        """Keep time-indexed video evidence usable by rejecting reversed ranges."""
        value = self.good_result()
        value["temporal_segments"] = [{"start_seconds": 12, "end_seconds": 8, "evidence_image_id": "front"}]
        with self.assertRaises(ValueError):
            review.validate_review(value, ["front"], "preparation-smoke")


if __name__ == "__main__":
    unittest.main()
