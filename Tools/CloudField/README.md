# Cloud field explorer

Current target: **D:/Dev/testCloud**. New scene: `Assets/CloudVolumeField/Scenes/CloudFieldExplore.unity`.

60 translated, uniformly scaled instances share the three existing S02/M01/L02 density/normal/visibility assets. There are no duplicate dense 3D textures per placement and no runtime cloud cards. The previous single-cloud transfer renderer is unchanged.

Controls: WASD free flight; hold RMB to look; Q/E or Space for vertical movement; Shift boost; Ctrl precision; wheel speed; R reset; F1/F2/F3 overview/near/side; 1/2/3 Fast/Balanced/Quality; H help; Escape release pointer. Defaults: **35m/s, 140m/s boost, 7m/s precision**.

The field renderer clips compute dispatches to projected boxes, culls outside the camera frustum, and alpha-composites independent clouds back to front. Moving views have fresh moments every frame. Stationary views progressively average raw moments before palette conversion. It is still a reference-sky rendering path without opaque-scene depth or inter-cloud shadows. Independent-object composition is not a general overlapping-volume union solver; the authored field's boxes are disjoint.

Balanced defaults to .75 internal screen resolution,128 moving steps,256 stationary steps,32 stationary samples. Fast uses .55/80/160/24; Quality uses1.0/256/480/64. Temporal reprojection is not implemented. The user can trade traversal cost against inspection detail.

`Unity/` holds staged source. Deploy source/import assets/create/save scenes/Play checks through Unity MCP, targeting the authorized testCloud instance. Do not hand-edit scene YAML. Editor `CloudFieldEditor.OpenScene` opens saved placement; `BuildScene` explicitly regenerates the deterministic seed11011 layout. Unsaved previous scene content is copied before switching.

`CloudFieldPlayProbe` temporarily overrides both background and Editor/GameView input focus routing to test queued device input in normal Play updates. It releases keys through actual Game frames before restoring both policies. It is an editor-only verification tool, not the player's input handler. The final output evidence includes the original settings and release check. Early unsuccessful focus-routed results are retained as diagnostics and are not valid moving-camera tests.

Review/artifacts root: `D:/AI/Codex/CloudFieldExplore_2026-11-11`. Read `Docs/GeminiVisualReview` before visual changes. Only subscription `gemini-4-argon-high` may visually review; GPT performs implementation. The field adds placement/inspection behavior to the isolated testCloud study and does not replace ClouDream's CloudFormationProfile/CloudEnvironmentSource or its ocean/weather systems.
