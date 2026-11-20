"""Resume the refinement study from the preserved selected asset with Blender MCP enabled."""

import bpy
import addon_utils

addon_utils.enable('blender_mcp',default_set=False)
bpy.ops.wm.open_mainfile(filepath='D:/AI/Codex/CloudMethodTournament_2026-11-07/06_Final/Cloud_Selected.blend')
bpy.ops.blendermcp.start_server()
print('REFINEMENT_SOURCE_READY',flush=True)
