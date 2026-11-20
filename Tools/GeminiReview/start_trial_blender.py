"""Open the preserved P10 source and enable its installed Blender MCP server."""

import bpy
import addon_utils

addon_utils.enable('blender_mcp', default_set=False)
bpy.ops.wm.open_mainfile(filepath='D:/AI/Codex/CloudCottonBoundary_2026-11-05/01_Blender/CottonCloud_Final.blend')
bpy.ops.blendermcp.start_server()
print('TRIAL_SOURCE_READY', bpy.data.filepath, flush=True)
