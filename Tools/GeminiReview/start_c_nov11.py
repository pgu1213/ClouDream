"""Open the preserved final asset in a new Blender process and enable its MCP server."""
import bpy
import addon_utils

addon_utils.enable('blender_mcp', default_set=False)
bpy.ops.wm.open_mainfile(filepath='D:/AI/Codex/CloudC_DeferredPaint_2026-11-07/06_Final/C_PaintedVolume.blend')
bpy.ops.blendermcp.start_server()
print('NOV11_BLENDER_READY', flush=True)
