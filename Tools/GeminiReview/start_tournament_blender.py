"""Start Blender MCP on the preserved source without writing any original asset."""

import bpy
import addon_utils

addon_utils.enable('blender_mcp',default_set=False)
bpy.ops.wm.open_mainfile(filepath='D:/AI/Codex/CloudCottonBoundary_2026-11-05/01_Blender/CottonCloud_Final.blend')
bpy.ops.blendermcp.start_server()
print('TOURNAMENT_SOURCE_READY',flush=True)
