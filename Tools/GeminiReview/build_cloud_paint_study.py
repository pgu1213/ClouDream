"""Independently authored Blender study; execute construction and renders through Blender MCP.

This does not contain or recover Cloud Paint / RealCloud source. A live volume-union hull
separates editable input shape from the painterly surface and removes the V3 card layer.
"""

import bpy
import bmesh
import json
import math
from pathlib import Path
from mathutils import Vector
from mathutils import Matrix
from mathutils.noise import noise_vector

ROOT = Path("D:/AI/Codex/CloudPaint_Rebuild_2026-11-04")
PREFIX = "CPStudy_"
LOBE_SPECS = [
    ((1.30, .20, 5.05), (2.35, 2.10, 2.85)),
    ((-1.95, .10, 2.95), (2.05, 1.95, 2.20)),
    ((-.10, .20, 1.40), (3.10, 2.15, 1.65)),
    ((3.05, .10, 1.15), (1.90, 1.60, 1.40)),
    ((-3.25, -.05, 1.10), (1.45, 1.35, 1.30)),
    ((2.60, -.20, 6.55), (1.40, 1.45, 1.45)),
    ((.15, -1.20, 3.65), (1.85, 1.55, 1.65)),
    ((-2.90, -1.00, 3.80), (1.00, .90, 1.10)),
    ((-1.20, -1.35, 4.40), (.85, .90, .95)),
    ((-.60, -1.80, 2.60), (.90, .80, .95)),
    ((.60, -1.40, 5.60), (1.05, .95, 1.10)),
    ((2.30, -1.30, 6.60), (.95, .90, 1.05)),
    ((1.00, -.40, 7.65), (.92, .90, .90)),
    ((3.15, .60, 5.35), (.95, .90, 1.00)),
    ((2.50, 1.35, 4.80), (.90, .90, 1.05)),
    ((-2.40, 1.50, 2.90), (.95, .90, 1.00)),
    ((-.50, 1.80, 1.75), (.90, .80, .85)),
    ((3.50, -.60, 1.50), (.90, .80, .90)),
    ((-3.70, -.40, 1.50), (.75, .75, .85)),
]


def write_json(relative, data):
    """Save reproducibility and evaluation data beside the native Blender study."""
    target = ROOT / relative
    target.parent.mkdir(parents=True, exist_ok=True)
    target.write_text(json.dumps(data, ensure_ascii=False, indent=2), encoding="utf-8")


def make_node(tree, kind, label, position):
    """Create readable nodes by RNA type; labels explain their independently designed role."""
    node = tree.nodes.new(kind)
    node.label = label
    node.location = position
    return node


def math_node(tree, operation, a, b, label, position):
    """Connect a scalar operation accepting either values or sockets."""
    node = make_node(tree, "ShaderNodeMath", label, position)
    node.operation = operation
    for index, value in enumerate([a, b]):
        if isinstance(value, (int, float)):
            node.inputs[index].default_value = value
        else:
            tree.links.new(value, node.inputs[index])
    return node.outputs[0]


def create_paint_material():
    """Use continuous hull normals and spatially warped paint modulation without alpha planes."""
    material = bpy.data.materials.new(PREFIX + "ContinuousPaint")
    material.use_nodes = True
    tree = material.node_tree
    tree.nodes.clear()
    output = make_node(tree, "ShaderNodeOutputMaterial", "Opaque continuous surface", (1300, 200))
    emission = make_node(tree, "ShaderNodeEmission", "Art-directed lighting, not physical SSS", (1080, 200))
    tree.links.new(emission.outputs[0], output.inputs["Surface"])
    geometry = make_node(tree, "ShaderNodeNewGeometry", "Continuous shading normal", (-1200, 450))
    dot = make_node(tree, "ShaderNodeVectorMath", "Broad light direction", (-980, 450))
    dot.operation = "DOT_PRODUCT"
    dot.inputs[1].default_value = Vector((-.65, -.65, .55)).normalized()
    # Blend local shape with a broad mass normal so each small lobe is not lit as a separate bead.
    coordinates = make_node(tree, "ShaderNodeTexCoord", "Object-space continuous field", (-1500, -150))
    recenter = make_node(tree, "ShaderNodeVectorMath", "Mass center", (-1250, 50))
    recenter.operation = "SUBTRACT"
    recenter.inputs[1].default_value = (0, 0, 4.2)
    tree.links.new(coordinates.outputs["Object"], recenter.inputs[0])
    ellipsoid = make_node(tree, "ShaderNodeVectorMath", "Broad ellipsoid gradient", (-1050, 50))
    ellipsoid.operation = "MULTIPLY"
    ellipsoid.inputs[1].default_value = (.045, .12, .055)
    tree.links.new(recenter.outputs[0], ellipsoid.inputs[0])
    macro = make_node(tree, "ShaderNodeVectorMath", "Macro normal", (-850, 50))
    macro.operation = "NORMALIZE"
    tree.links.new(ellipsoid.outputs[0], macro.inputs[0])
    normal_mix = make_node(tree, "ShaderNodeMix", "Local / macro volume normal", (-630, 70))
    normal_mix.data_type = "VECTOR"
    normal_mix.inputs[0].default_value = .18
    tree.links.new(geometry.outputs["Normal"], normal_mix.inputs[4])
    tree.links.new(macro.outputs[0], normal_mix.inputs[5])
    normalize = make_node(tree, "ShaderNodeVectorMath", "Normalize shared lighting", (-380, 70))
    normalize.operation = "NORMALIZE"
    tree.links.new(normal_mix.outputs[1], normalize.inputs[0])
    tree.links.new(normalize.outputs[0], dot.inputs[0])
    dot.inputs[1].default_value = Vector((-.72, -.05, .69)).normalized()
    half = math_node(tree, "MULTIPLY_ADD", dot.outputs["Value"], .5, "Half Lambert", (-750, 450))
    half_node = half.node
    half_node.inputs[2].default_value = .5
    normal_components = make_node(tree, "ShaderNodeSeparateXYZ", "Upward crown response", (-360, 850))
    tree.links.new(normalize.outputs[0], normal_components.inputs[0])
    up = math_node(tree, "MULTIPLY_ADD", normal_components.outputs["Z"], .5, "Wrapped sky contribution", (-100, 850))
    up.node.inputs[2].default_value = .5
    directed = math_node(tree, "MULTIPLY", half, .72, "Directional contribution", (100, 850))
    skylight = math_node(tree, "MULTIPLY", up, .28, "Upward wrap contribution", (100, 1030))
    half = math_node(tree, "ADD", directed, skylight, "Cream crowns in every view", (320, 850))
    noise = make_node(tree, "ShaderNodeTexNoise", "Low-frequency warp", (-980, -180))
    noise.inputs["Scale"].default_value = 2.5
    noise.inputs["Detail"].default_value = 3
    noise.inputs["Roughness"].default_value = .65
    tree.links.new(coordinates.outputs["Object"], noise.inputs["Vector"])
    warp = make_node(tree, "ShaderNodeVectorMath", "Warp paint cells", (-750, -150))
    warp.operation = "SCALE"
    warp.inputs["Scale"].default_value = .17
    tree.links.new(noise.outputs["Color"], warp.inputs[0])
    add = make_node(tree, "ShaderNodeVectorMath", "Coherent warped sampling", (-540, -150))
    add.operation = "ADD"
    tree.links.new(coordinates.outputs["Object"], add.inputs[0])
    tree.links.new(warp.outputs["Vector"], add.inputs[1])
    stretch = make_node(tree, "ShaderNodeVectorMath", "Stretched clustered dabs", (-330, -220))
    stretch.operation = "MULTIPLY"
    stretch.inputs[1].default_value = (1.0, 1.0, 1.1)
    tree.links.new(add.outputs["Vector"], stretch.inputs[0])
    brush = make_node(tree, "ShaderNodeTexVoronoi", "Smooth cellular paint clusters", (-100, -220))
    brush.feature = "SMOOTH_F1"
    brush.inputs["Scale"].default_value = 8
    brush.inputs["Smoothness"].default_value = .7
    tree.links.new(stretch.outputs[0], brush.inputs["Vector"])
    centered = math_node(tree, "SUBTRACT", brush.outputs["Distance"], .4, "Centered clustered tone", (120, -150))
    grain = math_node(tree, "MULTIPLY", centered, .10, "Paint tone amplitude", (310, -150))
    grain.node.name = PREFIX + "PaintAmplitude"
    lit = math_node(tree, "ADD", half, grain, "Shape first, paint second", (280, 350))
    ao = make_node(tree, "ShaderNodeAmbientOcclusion", "Real surface cavities", (-300, 650))
    ao.inputs["Distance"].default_value = 1.6
    ao.inputs["Color"].default_value = (1, 1, 1, 1)
    cavity = make_node(tree, "ShaderNodeAttribute", "Live geometry cavity, not baked AO", (-100, 1250))
    cavity.attribute_name = "CloudCavity"
    combined_ao = math_node(tree, "MULTIPLY", cavity.outputs["Fac"], ao.outputs["AO"], "Geometry cavities and optional ray AO", (100, 1250))
    ao_factor = math_node(tree, "MULTIPLY_ADD", combined_ao, .70, "Bound valley contrast", (350, 1150))
    ao_factor.node.inputs[2].default_value = .30
    broken_cavity = math_node(tree, "ADD", ao_factor, grain, "Dabs soften cavity boundary", (460, 1250))
    shaded = math_node(tree, "MULTIPLY", lit, broken_cavity, "Shared hull self-occlusion", (480, 350))
    ramp = make_node(tree, "ShaderNodeValToRGB", "Cream light / blue-violet valleys", (700, 300))
    ramp.color_ramp.interpolation = "EASE"
    elements = ramp.color_ramp.elements
    elements[0].position = .08
    elements[0].color = (.065, .105, .25, 1)
    elements[1].position = .86
    elements[1].color = (.96, .83, .64, 1)
    middle = elements.new(.55)
    middle.color = (.16, .235, .47, 1)
    tree.links.new(ramp.outputs["Color"], emission.inputs["Color"])
    transparent = make_node(tree, "ShaderNodeBsdfTransparent", "Only grazing rim becomes soft", (1080, -200))
    fresnel = make_node(tree, "ShaderNodeFresnel", "Grazing-angle rim band", (600, -250))
    fresnel.inputs["IOR"].default_value = 1.12
    broad_edge = math_node(tree, "POWER", fresnel.outputs[0], .38, "Broader grazing softness", (650, -450))
    edge = math_node(tree, "MULTIPLY", broad_edge, 0, "Rim opacity disabled after side-view artifact", (800, -200))
    edge.node.name = PREFIX + "RimSoftness"
    rim_band = math_node(tree, "SUBTRACT", broad_edge, .42, "Outer grazing band", (650, -650))
    rim_positive = math_node(tree, "MAXIMUM", rim_band, 0, "Rim only, no body transparency", (850, -650))
    rim_light = math_node(tree, "MULTIPLY", rim_positive, .20, "Painted scattering-like rim", (1030, -650))
    rim_light.node.name = PREFIX + "RimLightAmount"
    finished_light = math_node(tree, "ADD", shaded, rim_light, "Opaque body with painted rim light", (650, 100))
    tree.links.new(finished_light, ramp.inputs["Fac"])
    mix = make_node(tree, "ShaderNodeMixShader", "Continuous hull with a dithered rim", (1320, 100))
    tree.links.new(edge, mix.inputs[0])
    tree.links.new(emission.outputs[0], mix.inputs[1])
    tree.links.new(transparent.outputs[0], mix.inputs[2])
    tree.links.new(mix.outputs[0], output.inputs["Surface"])
    material.use_backface_culling = True
    modes = [item.identifier for item in material.bl_rna.properties["surface_render_method"].enum_items]
    if "DITHERED" in modes:
        material.surface_render_method = "DITHERED"
    material["interpretation"] = "New opaque continuous-paint study; no proprietary shader source; no physical SSS."
    return material


def add_sphere(bm, center, radius, subdivisions=3):
    """Append a closed ellipsoid to the source mesh and retain source-space centers."""
    result = bmesh.ops.create_icosphere(bm, subdivisions=subdivisions, radius=1)
    center = Vector(center)
    radius = Vector(radius)
    for vertex in result["verts"]:
        position = center + Vector((vertex.co.x * radius.x, vertex.co.y * radius.y, vertex.co.z * radius.z))
        # The same spatial warp deforms touching lobes coherently, avoiding spherical bead borders.
        position += noise_vector(position * .72) * .085
        vertex.co = position


def create_source(scene):
    """Construct editable overlapping low-resolution lobes with three repeatable deformations."""
    bm = bmesh.new()
    for index, (center, radius) in enumerate(LOBE_SPECS):
        if index >= 7:
            nearest = nearest_primary_lobe(center)
            center = Vector(center).lerp(Vector(nearest[0]), .22)
        add_sphere(bm, center, radius)
    mesh = bpy.data.meshes.new(PREFIX + "EditableControlMesh")
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(PREFIX + "Cloud", mesh)
    scene.collection.objects.link(obj)
    obj.shape_key_add(name="Basis")
    for key_name in ["Tower_Growth", "Wind_Lean", "Spread"]:
        key = obj.shape_key_add(name=key_name)
        key.value = 0
        for vertex in key.data:
            point = vertex.co.copy()
            if key_name == "Tower_Growth":
                weight = max(0, min(1, (point.z - 3.5) / 4))
                point.z += weight * 2.2
                point.x += weight * .4
            elif key_name == "Wind_Lean":
                point.x += 2.1 * (max(point.z, 0) / 9) ** 2
            else:
                point.x *= 1.20
                point.z *= .77
            vertex.co = point
    obj["editing_help"] = "Edit the source mesh or use Tower_Growth / Wind_Lean / Spread shape keys; the live GN union regenerates the cloud."
    obj["source_lobe_count"] = len(LOBE_SPECS)
    obj["surface_cards"] = 0
    return obj


def nearest_primary_lobe(center):
    """Find the nearby primary mass so secondary bulges can be embedded instead of isolated."""
    best = LOBE_SPECS[0]
    best_distance = float("inf")
    for entry in LOBE_SPECS[:7]:
        distance = (Vector(center) - Vector(entry[0])).length
        if distance < best_distance:
            best = entry
            best_distance = distance
    return best


def create_generator(obj, material):
    """Keep editable source geometry upstream of volume union and coherent surface displacement."""
    group = bpy.data.node_groups.new(PREFIX + "ShapeToCloud", "GeometryNodeTree")
    group.interface.new_socket(name="Geometry", in_out="INPUT", socket_type="NodeSocketGeometry")
    group.interface.new_socket(name="Geometry", in_out="OUTPUT", socket_type="NodeSocketGeometry")
    for name, default, minimum, maximum in [
        ("Voxel Size", .065, .035, .2),
        ("Surface Relief", .06, 0, .3),
        ("Micro Relief", .014, 0, .08),
        ("Puff Density", 2.90, 0, 8),
        ("Puff Min", .20, .03, 1),
        ("Puff Max", .78, .04, 1.5),
    ]:
        socket = group.interface.new_socket(name=name, in_out="INPUT", socket_type="NodeSocketFloat")
        socket.default_value = default
        socket.min_value = minimum
        socket.max_value = maximum
    seed = group.interface.new_socket(name="Cloud Seed", in_out="INPUT", socket_type="NodeSocketInt")
    seed.default_value = 7
    nodes = group.nodes
    links = group.links
    source = make_node(group, "NodeGroupInput", "Editable mesh / deformation keys", (-900, 300))
    volume = make_node(group, "GeometryNodeMeshToVolume", "Unify overlap into one density field", (-650, 300))
    # These menu identifiers were queried from this Blender version before authoring.
    volume.inputs["Resolution Mode"].default_value = "Size"
    volume.inputs["Density"].default_value = 1
    volume.inputs["Interior Band Width"].default_value = .3
    points = make_node(group, "GeometryNodeDistributePointsOnFaces", "Auto-fill surface puff seeds", (-1650, 650))
    links.new(source.outputs["Geometry"], points.inputs["Mesh"])
    links.new(source.outputs["Puff Density"], points.inputs["Density"])
    links.new(source.outputs["Cloud Seed"], points.inputs["Seed"])
    source_normal = make_node(group, "GeometryNodeInputNormal", "Keep underbelly free of hanging warts", (-2100, 950))
    separate = make_node(group, "ShaderNodeSeparateXYZ", "Upward / side selection", (-1900, 950))
    links.new(source_normal.outputs[0], separate.inputs[0])
    selection = math_node(group, "GREATER_THAN", separate.outputs["Z"], -.35, "Upper-side billow packing", (-1700, 1250))
    links.new(selection, points.inputs["Selection"])
    crown = make_node(group, "ShaderNodeMapRange", "Expose crowns, embed broad body puffs", (-1650, 1600))
    crown.inputs["From Min"].default_value = -.05
    crown.inputs["From Max"].default_value = .75
    crown.inputs["To Min"].default_value = -.23
    crown.inputs["To Max"].default_value = -.03
    links.new(separate.outputs["Z"], crown.inputs["Value"])
    inward = make_node(group, "ShaderNodeVectorMath", "Puff embedding follows source normal", (-1400, 1500))
    inward.operation = "SCALE"
    links.new(source_normal.outputs[0], inward.inputs[0])
    links.new(crown.outputs["Result"], inward.inputs["Scale"])
    embedded_points = make_node(group, "GeometryNodeSetPosition", "Buried body / exposed upper billows", (-1400, 1250))
    links.new(points.outputs["Points"], embedded_points.inputs["Geometry"])
    links.new(inward.outputs[0], embedded_points.inputs["Offset"])
    sphere = make_node(group, "GeometryNodeMeshIcoSphere", "Short closed puffs, never planes", (-1650, 1000))
    sphere.inputs["Subdivisions"].default_value = 2
    sphere.inputs["Radius"].default_value = 1
    random_size = make_node(group, "FunctionNodeRandomValue", "Stable min/max puff distribution", (-1650, 400))
    links.new(source.outputs["Puff Min"], random_size.inputs["Min"])
    links.new(source.outputs["Puff Max"], random_size.inputs["Max"])
    links.new(source.outputs["Cloud Seed"], random_size.inputs["Seed"])
    instances = make_node(group, "GeometryNodeInstanceOnPoints", "Volume-attached small puff layer", (-1400, 650))
    links.new(embedded_points.outputs["Geometry"], instances.inputs["Points"])
    links.new(sphere.outputs["Mesh"], instances.inputs["Instance"])
    links.new(random_size.outputs["Value"], instances.inputs["Scale"])
    realize = make_node(group, "GeometryNodeRealizeInstances", "Combine puff solids", (-1180, 650))
    links.new(instances.outputs[0], realize.inputs[0])
    join = make_node(group, "GeometryNodeJoinGeometry", "Base mass plus small scale", (-940, 650))
    links.new(realize.outputs[0], join.inputs[0])
    links.new(source.outputs["Geometry"], join.inputs[0])
    links.new(join.outputs[0], volume.inputs["Mesh"])
    links.new(source.outputs["Voxel Size"], volume.inputs["Voxel Size"])
    surface = make_node(group, "GeometryNodeVolumeToMesh", "One closed cloud surface", (-400, 300))
    surface.inputs["Threshold"].default_value = .12
    surface.inputs["Adaptivity"].default_value = 0
    links.new(volume.outputs["Volume"], surface.inputs["Volume"])
    position = make_node(group, "GeometryNodeInputPosition", "Deterministic local coordinates", (-900, -80))
    normal = make_node(group, "GeometryNodeInputNormal", "Displace across the shared hull", (-180, -300))
    relief = None
    for index, (scale, socket_name) in enumerate([(2.4, "Surface Relief"), (13.0, "Micro Relief")]):
        noise = make_node(group, "ShaderNodeTexNoise", socket_name, (-650, -100 - index * 280))
        noise.inputs["Scale"].default_value = scale
        noise.inputs["Detail"].default_value = 2.5
        noise.inputs["Roughness"].default_value = .65
        links.new(position.outputs[0], noise.inputs["Vector"])
        centered = math_node(group, "SUBTRACT", noise.outputs["Fac"], .5, "Centered relief", (-400, -100 - index * 280))
        amount = math_node(group, "MULTIPLY", centered, source.outputs[socket_name], "Bounded relief amplitude", (-180, -100 - index * 280))
        if relief is None:
            relief = amount
        else:
            relief = math_node(group, "ADD", relief, amount, "Two relief scales", (10, -100))
    offset = make_node(group, "ShaderNodeVectorMath", "Shallow normal relief, no outward cards", (200, -100))
    offset.operation = "SCALE"
    links.new(normal.outputs[0], offset.inputs[0])
    links.new(relief, offset.inputs["Scale"])
    move = make_node(group, "GeometryNodeSetPosition", "Continuous surface microstructure", (420, 300))
    links.new(surface.outputs["Mesh"], move.inputs["Geometry"])
    links.new(offset.outputs["Vector"], move.inputs["Offset"])
    smooth = make_node(group, "GeometryNodeSetShadeSmooth", "Smooth adjacent geometry normals", (650, 300))
    links.new(move.outputs["Geometry"], smooth.inputs["Mesh"])
    store = add_cavity_field(group, smooth.outputs[0])
    assign = make_node(group, "GeometryNodeSetMaterial", "Common volume-following paint", (880, 300))
    assign.inputs["Material"].default_value = material
    links.new(store.outputs["Geometry"], assign.inputs["Geometry"])
    output = make_node(group, "NodeGroupOutput", "Evaluated Blender hull", (1110, 300))
    links.new(assign.outputs["Geometry"], output.inputs["Geometry"])
    modifier = obj.modifiers.new("Shape → continuous cloud", "NODES")
    modifier.node_group = group
    install_island_cleanup(group)
    return group


def install_island_cleanup(group):
    """Remove isolated sub-voxel closed remnants before relaxation can collapse them into pinches."""
    if any(node.label == "Remove sub-voxel islands" for node in group.nodes):
        return
    surface = next(node for node in group.nodes if node.bl_idname == "GeometryNodeVolumeToMesh")
    move = next(node for node in group.nodes if node.label == "Continuous surface microstructure")
    island = make_node(group, "GeometryNodeInputMeshIsland", "Disconnected voxel islands", (-350, 1100))
    count = make_node(group, "GeometryNodeAccumulateField", "Vertices per connected island", (-100, 1100))
    count.inputs["Value"].default_value = 1
    group.links.new(island.outputs["Island Index"], count.inputs["Group Index"])
    small = math_node(group, "LESS_THAN", count.outputs["Total"], 32, "Ignore tiny closed remnants", (120, 1100))
    delete = make_node(group, "GeometryNodeDeleteGeometry", "Remove sub-voxel islands", (180, 600))
    group.links.new(surface.outputs["Mesh"], delete.inputs["Geometry"])
    group.links.new(small, delete.inputs["Selection"])
    group.links.new(delete.outputs["Geometry"], move.inputs["Geometry"])


def add_cavity_field(group, geometry):
    """Compute a live local concavity proxy; this is explicitly not physical or baked ray AO."""
    position = make_node(group, "GeometryNodeInputPosition", "Cavity point position", (400, -800))
    normal = make_node(group, "GeometryNodeInputNormal", "Cavity surface normal", (400, -1000))
    blur = make_node(group, "GeometryNodeBlurAttribute", "Local neighborhood centroid", (600, -800))
    blur.data_type = "FLOAT_VECTOR"
    blur.inputs["Iterations"].default_value = 6
    group.links.new(position.outputs[0], blur.inputs["Value"])
    difference = make_node(group, "ShaderNodeVectorMath", "Signed surface concavity", (820, -800))
    difference.operation = "SUBTRACT"
    group.links.new(blur.outputs["Value"], difference.inputs[0])
    group.links.new(position.outputs[0], difference.inputs[1])
    dot = make_node(group, "ShaderNodeVectorMath", "Concave positive / convex negative", (1020, -800))
    dot.operation = "DOT_PRODUCT"
    group.links.new(difference.outputs[0], dot.inputs[0])
    group.links.new(normal.outputs[0], dot.inputs[1])
    mapping = make_node(group, "ShaderNodeMapRange", "Broad crowns stay bright; valleys shade", (1240, -800))
    mapping.inputs["From Min"].default_value = -.008
    mapping.inputs["From Max"].default_value = .025
    mapping.inputs["To Min"].default_value = 1
    mapping.inputs["To Max"].default_value = .42
    group.links.new(dot.outputs["Value"], mapping.inputs["Value"])
    store = make_node(group, "GeometryNodeStoreNamedAttribute", "Live CloudCavity for future baking", (1450, 350))
    store.inputs["Name"].default_value = "CloudCavity"
    store.data_type = "FLOAT"
    positive = math_node(group, "MAXIMUM", dot.outputs["Value"], 0, "Only fill concave grooves", (1240, -1100))
    amount = math_node(group, "MINIMUM", positive, .03, "Bounded concave fillet", (1450, -1100))
    offset = make_node(group, "ShaderNodeVectorMath", "Fill toward neighboring surface", (1650, -900))
    offset.operation = "SCALE"
    group.links.new(normal.outputs[0], offset.inputs[0])
    group.links.new(amount, offset.inputs["Scale"])
    fillet = make_node(group, "GeometryNodeSetPosition", "Concave-only gentle fillet", (1250, 600))
    group.links.new(geometry, fillet.inputs["Geometry"])
    group.links.new(offset.outputs[0], fillet.inputs["Offset"])
    group.links.new(fillet.outputs["Geometry"], store.inputs["Geometry"])
    group.links.new(mapping.outputs["Result"], store.inputs["Value"])
    return store


def upgrade_r5():
    """Adopt the reviewed single-body architecture and remove rejected coat geometry from the final scene."""
    scene = bpy.data.scenes[PREFIX + "Review"]
    bpy.context.window.scene = scene
    scene.frame_set(1)
    set_shape()
    bpy.ops.wm.save_as_mainfile(filepath=str(ROOT / "03_Blender/CloudPaintStudy_R3_R4_Experiments.blend"), copy=True)
    for name in [PREFIX + "PaintCoat", PREFIX + "DabTemplate"]:
        obj = bpy.data.objects.get(name)
        if obj:
            bpy.data.objects.remove(obj, do_unlink=True)
    obj = bpy.data.objects[PREFIX + "Cloud"]
    for modifier in list(obj.modifiers):
        if modifier.type == "NODES":
            modifier.node_group.use_fake_user = True
            modifier.node_group.name += "_R3"
        obj.modifiers.remove(modifier)
    old_material = bpy.data.materials[PREFIX + "ContinuousPaint"]
    old_material.name += "_R3"
    old_material.use_fake_user = True
    material = create_paint_material()
    create_generator(obj, material)
    smooth = obj.modifiers.new("Relax voxel pinches", "SMOOTH")
    smooth.factor = .65
    smooth.iterations = 3
    scene["revision"] = "R5: reviewed single hull; crown-weighted embedded wide-scale billows; concave fillet; opaque body; painted rim."
    print("UPGRADED R5; REJECTED COAT EXCLUDED")


def upgrade_r3():
    """Use dense overlapping medium billows and wrap lighting in response to Gemini's R2 critique."""
    scene = bpy.data.scenes[PREFIX + "Review"]
    bpy.context.window.scene = scene
    bpy.ops.wm.save_as_mainfile(filepath=str(ROOT / "03_Blender/CloudPaintStudy_R2.blend"), copy=True)
    old = bpy.data.objects[PREFIX + "Cloud"]
    old.data.use_fake_user = True
    for modifier in old.modifiers:
        if modifier.type == "NODES":
            modifier.node_group.use_fake_user = True
            modifier.node_group.name += "_R2"
    old_material = bpy.data.materials[PREFIX + "ContinuousPaint"]
    old_material.name += "_R2"
    old_material.use_fake_user = True
    material = create_paint_material()
    bpy.data.objects.remove(old, do_unlink=True)
    obj = create_source(scene)
    create_generator(obj, material)
    smooth = obj.modifiers.new("Relax voxel pinches", "SMOOTH")
    smooth.factor = .65
    smooth.iterations = 3
    bpy.context.view_layer.objects.active = obj
    obj.select_set(True)
    scene["revision"] = "R3: dense overlapping medium crowns; smoother guide; upward wrap lighting; live cavity; isotropic round dabs."
    print("UPGRADED R3")


def upgrade_r2():
    """Apply the first Gemini review as an explicit revision while preserving an R1 native copy."""
    scene = bpy.data.scenes[PREFIX + "Review"]
    bpy.context.window.scene = scene
    bpy.ops.wm.save_as_mainfile(filepath=str(ROOT / "03_Blender/CloudPaintStudy_R1.blend"), copy=True)
    old = bpy.data.objects[PREFIX + "Cloud"]
    old.data.use_fake_user = True
    for modifier in old.modifiers:
        if modifier.type == "NODES":
            modifier.node_group.use_fake_user = True
            modifier.node_group.name += "_R1"
    old_material = bpy.data.materials.get(PREFIX + "ContinuousPaint")
    if old_material:
        old_material.name += "_R1"
        old_material.use_fake_user = True
    material = create_paint_material()
    bpy.data.objects.remove(old, do_unlink=True)
    obj = create_source(scene)
    create_generator(obj, material)
    smooth = obj.modifiers.new("Relax voxel pinches", "SMOOTH")
    smooth.factor = .65
    smooth.iterations = 3
    bpy.context.view_layer.objects.active = obj
    obj.select_set(True)
    scene["revision"] = "R2: embedded warped lobes; surface puff packing; broad macro lighting; clustered dabs; grazing rim softness."
    print("UPGRADED R2")


def generator_parameter(obj, name, value):
    """Set a named exposed GN parameter using the interface identifier, not modifier slot guesses."""
    modifier = next(item for item in obj.modifiers if item.type == "NODES")
    socket = next(item for item in modifier.node_group.interface.items_tree if item.name == name and item.in_out == "INPUT")
    # Blender 5.2 moved GN inputs from modifier IDProperties into typed RNA input values.
    input_value = getattr(modifier.properties.inputs, socket.identifier)
    input_value.value = value
    obj.update_tag()


def generator_values(obj):
    """Record the actual typed modifier input values used by this Blender version."""
    modifier = next(item for item in obj.modifiers if item.type == "NODES")
    result = {}
    for socket in modifier.node_group.interface.items_tree:
        if socket.in_out == "INPUT" and socket.socket_type not in {"NodeSocketGeometry", "NodeSocketMaterial"}:
            result[socket.name] = getattr(modifier.properties.inputs, socket.identifier).value
    return result


def set_shape(tower=0, wind=0, spread=0):
    """Reset all shape channels explicitly so different demonstrations do not accumulate deformation."""
    keys = bpy.data.objects[PREFIX + "Cloud"].data.shape_keys.key_blocks
    keys["Tower_Growth"].value = tower
    keys["Wind_Lean"].value = wind
    keys["Spread"].value = spread
    bpy.context.view_layer.update()


def deformation_study(prefix="Deform"):
    """Render fixed-camera source deformations and preserve a native replayable animation."""
    for name, values in [
        ("Deform_Basis", (0, 0, 0)), ("Deform_TowerHalf", (.5, 0, 0)),
        ("Deform_TowerFull", (1, 0, 0)), ("Deform_Wind", (0, 1, 0)),
        ("Deform_Spread", (0, 0, 1)),
    ]:
        set_shape(*values)
        render(name.replace("Deform", prefix), target=(0, 0, 4.8), scale=17.2)
    scene = bpy.data.scenes[PREFIX + "Review"]
    obj = bpy.data.objects[PREFIX + "Cloud"]
    for frame, values in [(1, (0, 0, 0)), (31, (1, 0, 0)), (61, (0, 0, 0)),
                          (91, (0, 1, 0)), (121, (0, 0, 1)), (151, (0, 0, 0))]:
        set_shape(*values)
        for key_name in ["Tower_Growth", "Wind_Lean", "Spread"]:
            obj.data.shape_keys.key_blocks[key_name].keyframe_insert(data_path="value", frame=frame)
    scene.frame_start = 1
    scene.frame_end = 151
    scene.frame_set(1)
    set_shape()
    camera_view()
    print("DEFORMATION STUDY COMPLETE")


def temporal_study(prefix="R3_Motion"):
    """Render consecutive native animation frames; sparse state thumbnails are not a temporal test."""
    scene = bpy.data.scenes[PREFIX + "Review"]
    bpy.context.window.scene = scene
    for frame in range(10, 19):
        scene.frame_set(frame)
        render(f"{prefix}_{frame:03d}", target=(0, 0, 4.8), scale=17.2)
    scene.frame_set(1)
    set_shape()
    camera_view()
    print("CONSECUTIVE FRAMES RENDERED 10..18")


def refresh_primitive_scene(prefix="R3"):
    """Update the existing source-to-cloud demonstration to the current common generator/material."""
    scene = bpy.data.scenes[PREFIX + "MeshInputs"]
    original = bpy.data.scenes[PREFIX + "Review"]
    bpy.context.window.scene = scene
    hero = bpy.data.objects[PREFIX + "Cloud"]
    group = next(item for item in hero.modifiers if item.type == "NODES").node_group
    for obj in scene.objects:
        if obj.type == "MESH":
            modifier = next(item for item in obj.modifiers if item.type == "NODES")
            modifier.node_group = group
            generator_parameter(obj, "Puff Density", 4)
            generator_parameter(obj, "Puff Min", .18)
            generator_parameter(obj, "Puff Max", .45)
            obj.data.materials.clear()
            obj.data.materials.append(bpy.data.materials[PREFIX + "ContinuousPaint"])
    for converted in [False, True]:
        for obj in scene.objects:
            if obj.type == "MESH":
                for modifier in obj.modifiers:
                    modifier.show_render = converted
        suffix = "Converted" if converted else "Source"
        scene.render.filepath = str(ROOT / f"04_Renders/{prefix}_Primitive_{suffix}.png")
        bpy.ops.render.render(write_still=True)
    bpy.context.window.scene = original
    camera_view()
    print("PRIMITIVE SCENE REFRESHED")


def ablation_study():
    """Isolate rim softening and puff packing instead of attributing all visual changes to one cause."""
    obj = bpy.data.objects[PREFIX + "Cloud"]
    material = bpy.data.materials[PREFIX + "ContinuousPaint"]
    rim = material.node_tree.nodes[PREFIX + "RimSoftness"]
    rim.inputs[1].default_value = 0
    render("R2_NoRim")
    rim.inputs[1].default_value = .9
    generator_parameter(obj, "Puff Density", 0)
    render("R2_NoSmallPuffs")
    generator_parameter(obj, "Puff Density", .6)
    generator_parameter(obj, "Puff Max", .55)
    render("R2_PuffMax055")
    generator_parameter(obj, "Puff Max", .32)
    print("ABLATION COMPLETE", generator_values(obj))


def primitive_conversion_study():
    """Demonstrate the same generator on arbitrary meshes as observed in the reference videos."""
    name = PREFIX + "MeshInputs"
    if bpy.data.scenes.get(name):
        raise RuntimeError("Primitive comparison scene already exists.")
    original = bpy.data.scenes[PREFIX + "Review"]
    scene = bpy.data.scenes.new(name)
    bpy.context.window.scene = scene
    scene.render.engine = original.render.engine
    scene.render.resolution_x = 1600
    scene.render.resolution_y = 900
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = "PNG"
    scene.view_settings.view_transform = "Standard"
    scene.world = original.world
    objects = []
    for kind, x in [("Suzanne", -6), ("Cube", 0), ("Torus", 6)]:
        if kind == "Suzanne":
            bpy.ops.mesh.primitive_monkey_add()
        elif kind == "Cube":
            bpy.ops.mesh.primitive_cube_add()
        else:
            bpy.ops.mesh.primitive_torus_add(major_radius=1.6, minor_radius=.55)
        obj = bpy.context.object
        obj.name = PREFIX + "Input_" + kind
        obj.data.transform(Matrix.Scale(1.5, 4))
        for vertex in obj.data.vertices:
            vertex.co.z += 4.2
        obj.location.x = x
        obj.data.materials.append(bpy.data.materials[PREFIX + "ContinuousPaint"])
        create_generator(obj, bpy.data.materials[PREFIX + "ContinuousPaint"])
        generator_parameter(obj, "Puff Density", 4)
        generator_parameter(obj, "Puff Min", .18)
        generator_parameter(obj, "Puff Max", .45)
        obj["help"] = "Same live GN conversion as the hero cloud. Toggle the node modifier to compare raw input."
        objects.append(obj)
    camera_data = bpy.data.cameras.new(PREFIX + "InputsCamera")
    camera = bpy.data.objects.new(PREFIX + "InputsCamera", camera_data)
    scene.collection.objects.link(camera)
    scene.camera = camera
    target = Vector((0, 0, 4.2))
    camera.location = target + Vector((0, -1, .18)).normalized() * 30
    camera.rotation_euler = (target - camera.location).to_track_quat("-Z", "Y").to_euler()
    camera.data.type = "ORTHO"
    camera.data.ortho_scale = 22
    for converted in [False, True]:
        for obj in objects:
            for modifier in obj.modifiers:
                modifier.show_render = converted
        suffix = "Converted" if converted else "Source"
        scene.render.filepath = str(ROOT / f"04_Renders/Primitive_{suffix}.png")
        bpy.ops.render.render(write_still=True)
    report = []
    graph = bpy.context.evaluated_depsgraph_get()
    for obj in objects:
        evaluated = obj.evaluated_get(graph)
        mesh = evaluated.to_mesh()
        report.append({"object": obj.name, "source_vertices": len(obj.data.vertices),
                       "evaluated_vertices": len(mesh.vertices),
                       "triangles": sum(len(face.vertices) - 2 for face in mesh.polygons),
                       "parameters": generator_values(obj)})
        evaluated.to_mesh_clear()
    write_json("06_Validation/primitive_conversion.json", report)
    bpy.context.window.scene = original
    camera_view()
    print("PRIMITIVE CONVERSION COMPLETE", json.dumps(report))


def camera_view(direction=(0, -1, .18), target=(0, 0, 4.2), scale=14.2):
    """Use repeatable evaluation views matching the old V3 composition where possible."""
    scene = bpy.data.scenes[PREFIX + "Review"]
    camera = scene.camera
    target = Vector(target)
    camera.location = target + Vector(direction).normalized() * 26
    camera.rotation_euler = (target - camera.location).to_track_quat("-Z", "Y").to_euler()
    camera.data.type = "ORTHO"
    camera.data.ortho_scale = scale


def build():
    """Create an isolated study scene while preserving all original scenes and native files."""
    if bpy.data.scenes.get(PREFIX + "Review"):
        raise RuntimeError("Study already exists; inspect it rather than overwriting.")
    for relative in ["03_Blender", "04_Renders", "05_Code", "06_Validation"]:
        (ROOT / relative).mkdir(parents=True, exist_ok=True)
    scene = bpy.data.scenes.new(PREFIX + "Review")
    bpy.context.window.scene = scene
    # The active engine value was queried through Blender MCP before creating this scene.
    scene.render.engine = "BLENDER_EEVEE"
    scene.render.resolution_x = 1280
    scene.render.resolution_y = 1024
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = "PNG"
    scene.render.film_transparent = False
    scene.view_settings.view_transform = "Standard"
    scene.view_settings.exposure = 0
    scene.view_settings.gamma = 1
    world = bpy.data.worlds.new(PREFIX + "BlueBackground")
    world.use_nodes = True
    background = next(node for node in world.node_tree.nodes if node.type == "BACKGROUND")
    background.inputs["Color"].default_value = (.092, .196, .32, 1)
    background.inputs["Strength"].default_value = 1
    scene.world = world
    material = create_paint_material()
    cloud = create_source(scene)
    create_generator(cloud, material)
    camera_data = bpy.data.cameras.new(PREFIX + "Camera")
    camera = bpy.data.objects.new(PREFIX + "Camera", camera_data)
    scene.collection.objects.link(camera)
    scene.camera = camera
    camera_view()
    bpy.context.view_layer.objects.active = cloud
    cloud.select_set(True)
    scene["implementation"] = "GPT independent reconstruction; source mesh → live volume union → continuous opaque relief hull."
    scene["stage"] = "Blender visual prototype; not yet a validated Unity game asset."
    print("BUILT", scene.name, "source vertices", len(cloud.data.vertices))


def render(name="R1_Front", direction=(0, -1, .18), target=(0, 0, 4.2), scale=14.2):
    """Render only the selected new scene and record its exact visible conditions."""
    scene = bpy.data.scenes[PREFIX + "Review"]
    bpy.context.window.scene = scene
    camera_view(direction, target, scale)
    scene.render.filepath = str(ROOT / "04_Renders" / (name + ".png"))
    bpy.ops.render.render(write_still=True)
    write_json("04_Renders/" + name + ".json", {"renderer": scene.render.engine,
               "direction": direction, "target": target, "ortho_scale": scale,
               "resolution": [scene.render.resolution_x, scene.render.resolution_y],
               "frame": scene.frame_current,
               "surface": "single opaque hull with painted grazing rim; no coat", "cards": 0,
               "generator_parameters": generator_values(bpy.data.objects[PREFIX + "Cloud"]),
               "shape_keys": {key.name: key.value for key in bpy.data.objects[PREFIX + "Cloud"].data.shape_keys.key_blocks}})
    print("RENDERED", scene.render.filepath)


def metrics():
    """Measure the evaluated geometry instead of confusing the editable cage with the surface."""
    obj = bpy.data.objects[PREFIX + "Cloud"]
    graph = bpy.context.evaluated_depsgraph_get()
    evaluated = obj.evaluated_get(graph)
    mesh = evaluated.to_mesh()
    bm = bmesh.new()
    bm.from_mesh(mesh)
    result = {"source_vertices": len(obj.data.vertices), "evaluated_vertices": len(mesh.vertices),
              "triangles": sum(len(face.vertices) - 2 for face in mesh.polygons),
              "boundary_edges": sum(edge.is_boundary for edge in bm.edges),
              "non_manifold_edges": sum(not edge.is_manifold for edge in bm.edges),
              "surface_cards": 0, "finite": all(math.isfinite(value) for vertex in mesh.vertices for value in vertex.co),
              "shape_keys": [key.name for key in obj.data.shape_keys.key_blocks],
              "bounds": [list(corner) for corner in evaluated.bound_box]}
    remaining = set(bm.verts)
    components = 0
    while remaining:
        components += 1
        pending = [remaining.pop()]
        while pending:
            current = pending.pop()
            for edge in current.link_edges:
                other = edge.other_vert(current)
                if other in remaining:
                    remaining.remove(other)
                    pending.append(other)
    result["connected_components"] = components
    bm.free()
    evaluated.to_mesh_clear()
    write_json("06_Validation/geometry_metrics.json", result)
    print(json.dumps(result))
    return result


def save():
    """Save the reconstruction to a new file; never overwrite the V3 source asset."""
    bpy.context.window.scene = bpy.data.scenes[PREFIX + "Review"]
    bpy.ops.wm.save_as_mainfile(filepath=str(ROOT / "03_Blender/CloudPaintStudy.blend"))
    print("SAVED", bpy.data.filepath)


def write_authoring_contract():
    """Describe the actual Blender-only data and the work still required before a game-engine port."""
    obj = bpy.data.objects[PREFIX + "Cloud"]
    scene = bpy.data.scenes[PREFIX + "Review"]
    material = bpy.data.materials[PREFIX + "ContinuousPaint"]
    record = {
        "implementation_origin": "New GPT-authored reconstruction informed by Gemini visual analysis. No vendor source recovered.",
        "coordinate_system": "Blender right-handed Z-up; unit scale1; object-space procedural fields",
        "source_mesh": obj.data.name,
        "source_vertices": len(obj.data.vertices),
        "generator_parameters": generator_values(obj),
        "geometry_pipeline": "Input mesh → crown-weighted embedded closed puffs → volume union → iso surface → tiny-island removal → relief → concave fillet/cavity → relaxation",
        "surface_cards": 0,
        "shader": "Direct art-lighting with local/macro normals, geometry cavity proxy plus optional ray AO, round dabs, blue/cream ramp and painted Fresnel rim; body transparency disabled",
        "rejected_experiment": "R4 separate curved micro-dab coat was rejected by Gemini and removed from final scene; preserved only in experiment snapshot/code/renders.",
        "physical_volume_scattering": False,
        "original_cloudpaint_shader": False,
        "shape_keys": [key.name for key in obj.data.shape_keys.key_blocks],
        "animation_frames": [scene.frame_start, scene.frame_end],
        "animation_fps": scene.render.fps,
        "topology_note": "Volume union regenerates topology. Source mesh keys are not equivalent to fixed-topology evaluated FBX blendshapes.",
        "deformation_note": "Puff sampling and field noise are deterministic, but source deformation changes surface area and can resample puffs; temporal proof is separate.",
        "scale_note": "Unapplied object transforms scale the local field with the object. Applying scale changes local units and resamples puff/noise sizes, as seen in the reference.",
        "game_port_pending": ["Select static mesh + baked data or runtime field evaluation approach",
                              "Bake lighting-independent normals and cavity channels; preserve object-unit scale",
                              "Replace Blender-only AO/GeometryNodes and reproduce ramp/dab/rim in HDRP",
                              "Choose runtime LOD/triangle/overdraw budgets and validate temporal stability/fly-through/GPU cost"],
    }
    write_json("06_Validation/authoring_contract.json", record)
    text = bpy.data.texts.get("CLOUD_STUDY_README")
    if text is None:
        text = bpy.data.texts.new("CLOUD_STUDY_README")
    text.clear()
    text.write("Cloud Paint independent Blender study\n\n")
    text.write("Open scene CPStudy_Review. Select CPStudy_Cloud.\n")
    text.write("Shape keys: Tower_Growth / Wind_Lean / Spread. Native animation: frames1-151.\n")
    text.write("GN modifier inputs: Voxel Size, Surface Relief, Micro Relief, Puff Density, Puff Min/Max, Cloud Seed.\n")
    text.write("Toggle the GN modifier to inspect the source cage. Scene CPStudy_MeshInputs demonstrates Suzanne/Cube/Torus.\n")
    text.write("Material CPStudy_ContinuousPaint contains labelled macro/local lighting, ramp, dabs and grazing rim controls.\n")
    text.write("This is an independent interpretation, not Cloud Paint source or an already validated Unity asset.\n")
    text.write(json.dumps(record, ensure_ascii=False, indent=2))
    print("AUTHORING CONTRACT WRITTEN")
