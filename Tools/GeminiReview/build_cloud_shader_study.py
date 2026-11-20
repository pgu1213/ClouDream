"""Compare rendering layers on a frozen R5 shape through Blender MCP.

All authoring is new work. The volume materials are hypotheses, not RealCloud/Cloud Paint
source. Cases A-D use byte-identical mesh geometry; E derives density/gradient grids from it.
"""

import bpy
import hashlib
import json
from pathlib import Path
import struct
from mathutils import Vector

ROOT = Path("D:/AI/Codex/CloudPaint_ShaderStudy_2026-11-04")
PREFIX = "CF_"
LIGHT = Vector((-.72, -.05, .69)).normalized()


def write_json(relative, value):
    """Save numerical conditions independently of visual judgement."""
    path = ROOT / relative
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(json.dumps(value, ensure_ascii=False, indent=2), encoding="utf-8")


def node(tree, kind, label, position):
    """Create nodes by RNA type and describe the hypothesis with readable labels."""
    result = tree.nodes.new(kind)
    result.label = label
    result.location = position
    return result


def scalar(tree, operation, a, b, label, position):
    """Build scalar operations without hiding numerical constants in compressed expressions."""
    result = node(tree, "ShaderNodeMath", label, position)
    result.operation = operation
    for index, value in enumerate([a, b]):
        if isinstance(value, (float, int)):
            result.inputs[index].default_value = value
        else:
            tree.links.new(value, result.inputs[index])
    return result.outputs[0]


def geometry_hash(mesh):
    """Hash positions and polygon indices; material substitution must not change this value."""
    digest = hashlib.sha256()
    for vertex in mesh.vertices:
        digest.update(struct.pack("<3f", *vertex.co))
    for face in mesh.polygons:
        digest.update(struct.pack("<I", len(face.vertices)))
        for index in face.vertices:
            digest.update(struct.pack("<I", index))
    return digest.hexdigest()


def new_material(name):
    """Create an isolated node material so the R5 baseline remains untouched."""
    material = bpy.data.materials.new(PREFIX + name)
    material.use_fake_user = True
    material.use_nodes = True
    material.node_tree.nodes.clear()
    return material


def gray_material():
    """Show actual mesh curvature using a conventional gray diffuse surface."""
    material = new_material("A_Gray")
    tree = material.node_tree
    diffuse = node(tree, "ShaderNodeBsdfDiffuse", "Geometry inspection only", (0, 0))
    diffuse.inputs["Color"].default_value = (.42, .42, .42, 1)
    output = node(tree, "ShaderNodeOutputMaterial", "Gray surface", (240, 0))
    tree.links.new(diffuse.outputs[0], output.inputs["Surface"])
    return material


def enhanced_surface():
    """Perturb shading normals with clustered dabs while preserving the frozen silhouette exactly."""
    material = bpy.data.materials["CPStudy_ContinuousPaint"].copy()
    material.name = PREFIX + "D_PaintedSurface"
    material.use_fake_user = True
    tree = material.node_tree
    geometry = next(item for item in tree.nodes if item.type == "NEW_GEOMETRY")
    coordinates = next(item for item in tree.nodes if item.type == "TEX_COORD")
    mix = next(item for item in tree.nodes if item.label == "Local / macro volume normal")
    warp = node(tree, "ShaderNodeTexNoise", "Coherent tuft warp", (-1600, -1100))
    warp.inputs["Scale"].default_value = 4
    warp.inputs["Detail"].default_value = 2
    tree.links.new(coordinates.outputs["Object"], warp.inputs["Vector"])
    brush = node(tree, "ShaderNodeTexVoronoi", "Clustered light-catching paint dabs", (-1300, -1100))
    brush.feature = "SMOOTH_F1"
    brush.inputs["Scale"].default_value = 15
    brush.inputs["Smoothness"].default_value = .65
    vector = node(tree, "ShaderNodeVectorMath", "Gently warped surface coordinates", (-1500, -850))
    vector.operation = "ADD"
    tree.links.new(coordinates.outputs["Object"], vector.inputs[0])
    warping = node(tree, "ShaderNodeVectorMath", "Small warp amplitude", (-1700, -850))
    warping.operation = "SCALE"
    warping.inputs["Scale"].default_value = .12
    tree.links.new(warp.outputs["Color"], warping.inputs[0])
    tree.links.new(warping.outputs[0], vector.inputs[1])
    tree.links.new(vector.outputs[0], brush.inputs["Vector"])
    bump = node(tree, "ShaderNodeBump", "Normal-only paint; no added cards or displaced vertices", (-1050, -1100))
    bump.inputs["Strength"].default_value = .38
    bump.inputs["Distance"].default_value = .045
    tree.links.new(brush.outputs["Distance"], bump.inputs["Height"])
    tree.links.new(geometry.outputs["Normal"], bump.inputs["Normal"])
    tree.links.new(bump.outputs["Normal"], mix.inputs[4])
    material["scope"] = "Normal-only shading change. Geometry and opacity identical to R5."
    return material


def volume_material(name, grid=False, painted=False):
    """Separate physically lit density from an optional gradient-based art-lighting hypothesis."""
    material = new_material(name)
    tree = material.node_tree
    output = node(tree, "ShaderNodeOutputMaterial", "Volume only; no hard surface shader", (1100, 300))
    volume = node(tree, "ShaderNodeVolumePrincipled", "Density / scattering rendering layer", (820, 300))
    volume.inputs["Color"].default_value = (.86, .90, .98, 1)
    volume.inputs["Density Attribute"].default_value = ""
    volume.inputs["Anisotropy"].default_value = .20
    tree.links.new(volume.outputs[0], output.inputs["Volume"])
    coordinates = node(tree, "ShaderNodeTexCoord", "Stable object-space density", (-1100, 0))
    noise = node(tree, "ShaderNodeTexNoise", "Continuous density modulation", (-900, 0))
    noise.inputs["Scale"].default_value = 7
    noise.inputs["Detail"].default_value = 3
    noise.inputs["Roughness"].default_value = .65
    tree.links.new(coordinates.outputs["Object"], noise.inputs["Vector"])
    modulate = scalar(tree, "MULTIPLY_ADD", noise.outputs["Fac"], 1.8, "Density detail, not geometry detail", (-650, 0))
    modulate.node.inputs[2].default_value = .25
    if grid:
        density = node(tree, "ShaderNodeAttribute", "Same-shape feathered density grid", (-900, 300))
        density.attribute_name = "density"
        final_density = scalar(tree, "MULTIPLY", density.outputs["Fac"], modulate, "Feathered optical density", (-400, 200))
    else:
        final_density = scalar(tree, "MULTIPLY", modulate, 1.4, "Mesh-container optical density", (-400, 200))
    tree.links.new(final_density, volume.inputs["Density"])
    if painted:
        gradient = node(tree, "ShaderNodeAttribute", "SDF gradient; not an original vendor normal", (-1100, 750))
        gradient.attribute_name = "paint_gradient"
        normal = node(tree, "ShaderNodeVectorMath", "Normalize density-boundary normal", (-880, 750))
        normal.operation = "NORMALIZE"
        tree.links.new(gradient.outputs["Vector"], normal.inputs[0])
        dot = node(tree, "ShaderNodeVectorMath", "Art light direction agrees with scene sun", (-660, 750))
        dot.operation = "DOT_PRODUCT"
        dot.inputs[1].default_value = LIGHT
        tree.links.new(normal.outputs[0], dot.inputs[0])
        lit = scalar(tree, "MULTIPLY_ADD", dot.outputs["Value"], .5, "Soft volume art-light ramp", (-430, 750))
        lit.node.inputs[2].default_value = .5
        grain = scalar(tree, "SUBTRACT", noise.outputs["Fac"], .5, "Centered density dabs", (-420, -100))
        grain = scalar(tree, "MULTIPLY", grain, .18, "Paint boundary breakup", (-200, -100))
        lit = scalar(tree, "ADD", lit, grain, "Dabs affect volume color, not card geometry", (-160, 750))
        ramp = node(tree, "ShaderNodeValToRGB", "Cream crowns / violet density interior", (80, 750))
        ramp.color_ramp.interpolation = "EASE"
        ramp.color_ramp.elements[0].position = .06
        ramp.color_ramp.elements[0].color = (.09, .16, .37, 1)
        ramp.color_ramp.elements[1].position = .86
        ramp.color_ramp.elements[1].color = (1, .82, .56, 1)
        middle = ramp.color_ramp.elements.new(.53)
        middle.color = (.24, .37, .67, 1)
        tree.links.new(lit, ramp.inputs["Fac"])
        tree.links.new(ramp.outputs["Color"], volume.inputs["Emission Color"])
        emission = scalar(tree, "MULTIPLY", final_density, .045, "Density-limited art fill", (340, 400))
        emission.node.name = PREFIX + "ArtVolumeFill"
        tree.links.new(emission, volume.inputs["Emission Strength"])
    return material


def make_field_volume(body, material, scene):
    """Derive density and gradient grids from the frozen mesh without editing the source shape."""
    carrier = bpy.data.objects.new(PREFIX + "DensityField", bpy.data.meshes.new(PREFIX + "EmptyFieldCarrier"))
    scene.collection.objects.link(carrier)
    tree = bpy.data.node_groups.new(PREFIX + "FrozenShapeToDensity", "GeometryNodeTree")
    tree.interface.new_socket(name="Geometry", in_out="OUTPUT", socket_type="NodeSocketGeometry")
    source = node(tree, "GeometryNodeObjectInfo", "Exact frozen R5 input", (-900, 300))
    source.inputs["Object"].default_value = body
    source.transform_space = "RELATIVE"
    density = node(tree, "GeometryNodeMeshToDensityGrid", "Same shape, feathered optical boundary", (-640, 400))
    density.inputs["Density"].default_value = 2
    density.inputs["Voxel Size"].default_value = .065
    density.inputs["Gradient Width"].default_value = .22
    tree.links.new(source.outputs["Geometry"], density.inputs["Mesh"])
    store = node(tree, "GeometryNodeStoreNamedGrid", "Native density grid", (-390, 400))
    store.inputs["Name"].default_value = "density"
    tree.links.new(density.outputs[0], store.inputs["Grid"])
    sdf = node(tree, "GeometryNodeMeshToSDFGrid", "Shape-derived normal reference", (-640, -80))
    sdf.inputs["Voxel Size"].default_value = .065
    sdf.inputs["Band Width"].default_value = 8
    tree.links.new(source.outputs["Geometry"], sdf.inputs["Mesh"])
    gradient = node(tree, "GeometryNodeGridGradient", "Boundary gradient, not extra lobes", (-390, -80))
    tree.links.new(sdf.outputs[0], gradient.inputs[0])
    vector_grid = node(tree, "GeometryNodeStoreNamedGrid", "Painterly gradient grid", (-140, 400))
    choices = [item.identifier for item in vector_grid.bl_rna.properties["data_type"].enum_items]
    for candidate in ["VECTOR", "FLOAT_VECTOR"]:
        if candidate in choices:
            vector_grid.data_type = candidate
            break
    vector_grid.inputs["Name"].default_value = "paint_gradient"
    tree.links.new(store.outputs[0], vector_grid.inputs["Volume"])
    tree.links.new(gradient.outputs[0], vector_grid.inputs["Grid"])
    assign = node(tree, "GeometryNodeSetMaterial", "Independent painted density material", (100, 400))
    assign.inputs["Material"].default_value = material
    tree.links.new(vector_grid.outputs[0], assign.inputs["Geometry"])
    output = node(tree, "NodeGroupOutput", "Volume component only", (350, 400))
    tree.links.new(assign.outputs[0], output.inputs["Geometry"])
    modifier = carrier.modifiers.new("Frozen shape → density representation", "NODES")
    modifier.node_group = tree
    return carrier


def make_sun(scene, name, direction, energy, color):
    """Keep real scene lights fixed across all material comparisons."""
    data = bpy.data.lights.new(PREFIX + name, "SUN")
    data.energy = energy
    data.color = color
    data.angle = .14
    obj = bpy.data.objects.new(PREFIX + name, data)
    scene.collection.objects.link(obj)
    obj.rotation_euler = Vector(direction).to_track_quat("Z", "Y").to_euler()
    return obj


def build():
    """Freeze the evaluated R5 body and construct a separate controlled rendering scene."""
    if bpy.data.scenes.get(PREFIX + "ShaderComparison"):
        raise RuntimeError("Study exists; preserve its evidence instead of overwriting.")
    for name in ["01_Blender", "02_Renders", "03_Evaluation", "04_Validation", "05_Source"]:
        (ROOT / name).mkdir(parents=True, exist_ok=True)
    original = bpy.data.scenes["CPStudy_Review"]
    bpy.context.window.scene = original
    original.frame_set(1)
    source = bpy.data.objects["CPStudy_Cloud"]
    graph = bpy.context.evaluated_depsgraph_get()
    frozen = bpy.data.meshes.new_from_object(source.evaluated_get(graph), preserve_all_data_layers=True, depsgraph=graph)
    frozen.name = PREFIX + "FrozenR5Mesh"
    scene = bpy.data.scenes.new(PREFIX + "ShaderComparison")
    bpy.context.window.scene = scene
    scene.render.engine = original.render.engine
    scene.render.resolution_x = 1280
    scene.render.resolution_y = 1024
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = "PNG"
    scene.view_settings.view_transform = original.view_settings.view_transform
    scene.view_settings.exposure = 0
    scene.view_settings.gamma = 1
    scene.world = original.world.copy()
    scene.eevee.taa_render_samples = 128
    modes = [item.identifier for item in scene.eevee.bl_rna.properties["volumetric_tile_size"].enum_items]
    if "2" in modes:
        scene.eevee.volumetric_tile_size = "2"
    scene.eevee.volumetric_samples = 128
    scene.eevee.use_volumetric_shadows = True
    scene.eevee.volumetric_shadow_samples = 32
    scene.eevee.use_volume_custom_range = True
    scene.eevee.volumetric_start = 13
    scene.eevee.volumetric_end = 38
    body = bpy.data.objects.new(PREFIX + "FrozenBody", frozen)
    scene.collection.objects.link(body)
    camera = bpy.data.objects.new(PREFIX + "Camera", original.camera.data.copy())
    scene.collection.objects.link(camera)
    scene.camera = camera
    make_sun(scene, "KeySun", LIGHT, 3, (1, .87, .72))
    make_sun(scene, "SkyFill", (.2, -.9, .5), .45, (.40, .57, 1))
    gray_material()
    baseline = bpy.data.materials["CPStudy_ContinuousPaint"].copy()
    baseline.name = PREFIX + "B_R5Surface"
    baseline.use_fake_user = True
    volume_material("C_PhysicalVolume")
    enhanced_surface()
    painted_volume = volume_material("E_PaintedVolume", grid=True, painted=True)
    field = make_field_volume(body, painted_volume, scene)
    field.hide_render = True
    field.hide_set(True)
    scene["frozen_mesh_hash"] = geometry_hash(frozen)
    scene["frozen_input_triangles"] = sum(len(face.vertices) - 2 for face in frozen.polygons)
    write_json("04_Validation/frozen_input.json", {"geometry_sha256": scene["frozen_mesh_hash"],
               "vertices": len(frozen.vertices), "triangles": scene["frozen_input_triangles"],
               "strict_controls": ["A_Gray", "B_R5Surface", "C_PhysicalVolume", "D_PaintedSurface"],
               "derived_representation": "E_PaintedVolume uses same frozen shape as density/gradient grid input; not identical render geometry"})
    view()
    print("FROZEN STUDY BUILT", scene["frozen_mesh_hash"])


def view(direction=(0, -1, .18), target=(0, 0, 4.2), scale=14.2):
    """Use R5's exact evaluation cameras and retain a common clipping range."""
    scene = bpy.data.scenes[PREFIX + "ShaderComparison"]
    camera = scene.camera
    target = Vector(target)
    camera.location = target + Vector(direction).normalized() * 26
    camera.rotation_euler = (target - camera.location).to_track_quat("-Z", "Y").to_euler()
    camera.data.type = "ORTHO"
    camera.data.ortho_scale = scale
    camera.data.clip_start = .1
    camera.data.clip_end = 100


def render(case, suffix="Front", direction=(0, -1, .18), target=(0, 0, 4.2), scale=14.2):
    """Switch rendering layers, assert the mesh hash, and record the actual comparison conditions."""
    scene = bpy.data.scenes[PREFIX + "ShaderComparison"]
    bpy.context.window.scene = scene
    body = bpy.data.objects[PREFIX + "FrozenBody"]
    field = bpy.data.objects[PREFIX + "DensityField"]
    view(direction, target, scale)
    derived = case.startswith("E_")
    body.hide_render = derived
    # Object Info dependencies must remain evaluated even when the source is hidden from rendering.
    body.hide_set(False)
    field.hide_render = not derived
    field.hide_set(not derived)
    if not derived:
        body.data.materials.clear()
        body.data.materials.append(bpy.data.materials[PREFIX + case])
    actual = geometry_hash(body.data)
    if actual != scene["frozen_mesh_hash"]:
        raise RuntimeError("Geometry changed during a material-only comparison.")
    name = case + "_" + suffix
    scene.render.filepath = str(ROOT / "02_Renders" / (name + ".png"))
    bpy.ops.render.render(write_still=True)
    write_json("02_Renders/" + name + ".json", {"case": case, "geometry_sha256": actual,
               "derived_density_grid": derived, "direction": direction, "target": target, "ortho_scale": scale,
               "engine": scene.render.engine, "samples": scene.eevee.taa_render_samples,
               "volume_tile_size": scene.eevee.volumetric_tile_size,
               "volume_steps": scene.eevee.volumetric_samples,
               "key_sun_energy": bpy.data.lights[PREFIX + "KeySun"].energy,
               "sky_fill_energy": bpy.data.lights[PREFIX + "SkyFill"].energy})
    print("RENDERED", name)


def save():
    """Save a new native study without changing the original R5 file."""
    bpy.context.window.scene = bpy.data.scenes[PREFIX + "ShaderComparison"]
    bpy.ops.wm.save_as_mainfile(filepath=str(ROOT / "01_Blender/Cloud_ShaderStudy.blend"))
    print("SAVED", bpy.data.filepath)
