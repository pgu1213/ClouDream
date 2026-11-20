# Unity transfer proof

The user-authorized target is the currently open `D:/Dev/testCloud`, not the ClouDream world scene. Read `Docs/GeminiVisualReview` before extending the visual work.

`REPORT_KO.md` describes the successful static visual transfer and the explicitly unimplemented game-world integration. The complete artifacts are in `D:/AI/Codex/CloudUnityTransfer_2026-11-11`.

`Unity/` contains staged C#/HLSL source. `operate.py deploy` deploys through the real Unity MCP Editor tool; it does not hand-edit scene/asset YAML. `mcp_client.py` is a standard HTTP MCP client for the user's already-running localhost MCP server. The instance is explicitly pinned to testCloud. Do not retarget another Editor silently.

Field export/comparison require the existing NumPy/Pillow environment `.utmp/cloud-trial/Scripts/python.exe`. MCP-only operations can use ordinary Python. Scripts have explicit task/source paths, not a production asset-distribution API.

Re-running `compare_and_review.py` creates a new immutable review packet. Do not replace the historical evaluated packet or auto-switch Gemini model/provider. Actual review submission is performed separately with `Tools/GeminiReview/review.py review --packet <exact path>`.

The renderer is an isolated transfer study. It uses static baked sunlight, 640 ray steps and 128 progressive samples, writes the reference background across the camera, and has no scene-depth composition, temporal reprojection or game-ready performance claim.
