"""Test a shallow curved micro-dab coat, independently of the closed cloud hull.

This is an explicit ablation candidate, not a recovered Cloud Paint algorithm. It differs
from V3's large tilted cards in scale, curvature, attachment offset and shading continuity.
"""

import bpy
import math
from mathutils import Matrix

PREFIX = "CPStudy_"


def node(tree, kind, label, location):
    """Create nodes by their stable RNA type and give the hypothesis a readable label."""
    result = tree.nodes.new(kind)
    result.label = label
    result.location = location
    return result


def make_material():
    """Reuse the hull's lighting/cavity field and add a soft, slightly varied dab coverage."""
    base = bpy.data.materials[PREFIX + "ContinuousPaint"]
    material = base.copy()
    material.name = PREFIX + "MicroDabPaint"
    tree = material.node_tree
    coverage = node(tree, "ShaderNodeAttribute", "Soft radial dab coverage", (1000, -750))
    coverage.attribute_name = "BrushCoverage"
    strength = node(tree, "ShaderNodeMath", "Partial paint opacity", (1210, -750))
    strength.operation = "MULTIPLY"
    strength.inputs[1].default_value = .78
    tree.links.new(coverage.outputs["Fac"], strength.inputs[0])
    output = next(item for item in tree.nodes if item.type == "OUTPUT_MATERIAL")
    original_shader = output.inputs["Surface"].links[0].from_socket
    transparent = node(tree, "ShaderNodeBsdfTransparent", "Dab edge vanishes into the hull", (1240, -980))
    mix = node(tree, "ShaderNodeMixShader", "Micro dab only; no hard rectangular edge", (1530, -400))
    tree.links.new(strength.outputs[0], mix.inputs[0])
    tree.links.new(transparent.outputs[0], mix.inputs[1])
    tree.links.new(original_shader, mix.inputs[2])
    tree.links.new(mix.outputs[0], output.inputs["Surface"])
    tone = node(tree, "ShaderNodeAttribute", "Per-dab tone from stable point ID", (0, 1500))
    tone.attribute_name = "BrushTone"
    add = node(tree, "ShaderNodeMath", "Subtle paint variation follows volume lighting", (350, 1500))
    add.operation = "ADD"
    shaped = next(item for item in tree.nodes if item.label == "Shape first, paint second")
    shaded = next(item for item in tree.nodes if item.label == "Shared hull self-occlusion")
    tree.links.new(shaped.outputs[0], add.inputs[0])
    tree.links.new(tone.outputs["Fac"], add.inputs[1])
    tree.links.new(add.outputs[0], shaded.inputs[0])
    material["role"] = "Ablation: 12-triangle curved dabs; .003m attachment offset; no large tilted alpha cards."
    return material


def make_template(material):
    """Create a tiny curved twelve-sided footprint with zero-opacity outer vertices."""
    vertices = [(0, 0, .003)]
    coverage = [1]
    for index in range(12):
        angle = index * math.tau / 12
        radius = 1 + .13 * math.sin(index * 2.7)
        x = math.cos(angle) * .075 * radius
        y = math.sin(angle) * .060 * radius
        z = .003 - (x * x + y * y) / .70
        vertices.append((x, y, z))
        coverage.append(0)
    faces = []
    for index in range(12):
        faces.append((0, index + 1, (index + 1) % 12 + 1))
    mesh = bpy.data.meshes.new(PREFIX + "CurvedDabTemplate")
    mesh.from_pydata(vertices, [], faces)
    mesh.update()
    attribute = mesh.attributes.new("BrushCoverage", "FLOAT", "POINT")
    for datum, value in zip(attribute.data, coverage):
        datum.value = value
    for face in mesh.polygons:
        face.use_smooth = True
    mesh.materials.append(material)
    template = bpy.data.objects.new(PREFIX + "DabTemplate", mesh)
    bpy.data.scenes[PREFIX + "Review"].collection.objects.link(template)
    template.hide_render = True
    template.hide_set(True)
    return template


def build_coat():
    """Generate surface-attached dabs from the evaluated hull so native mesh deformation is followed."""
    if bpy.data.objects.get(PREFIX + "PaintCoat"):
        raise RuntimeError("Coat already exists; do not duplicate the experiment.")
    scene = bpy.data.scenes[PREFIX + "Review"]
    bpy.context.window.scene = scene
    hull = bpy.data.objects[PREFIX + "Cloud"]
    material = make_material()
    template = make_template(material)
    mesh = bpy.data.meshes.new(PREFIX + "CoatCarrier")
    coat = bpy.data.objects.new(PREFIX + "PaintCoat", mesh)
    scene.collection.objects.link(coat)
    coat.parent = hull
    coat.matrix_parent_inverse = Matrix.Identity(4)
    group = bpy.data.node_groups.new(PREFIX + "AttachedMicroDabs", "GeometryNodeTree")
    group.interface.new_socket(name="Geometry", in_out="OUTPUT", socket_type="NodeSocketGeometry")
    tree = group
    source = node(tree, "GeometryNodeObjectInfo", "Evaluated continuous hull", (-900, 250))
    source.inputs["Object"].default_value = hull
    source.transform_space = "RELATIVE"
    points = node(tree, "GeometryNodeDistributePointsOnFaces", "Many tiny attached dabs", (-650, 250))
    points.inputs["Density"].default_value = 50
    points.inputs["Seed"].default_value = 1104
    tree.links.new(source.outputs["Geometry"], points.inputs["Mesh"])
    tone = node(tree, "FunctionNodeRandomValue", "Small shared-light variation", (-650, -150))
    tone.inputs["Min"].default_value = -.065
    tone.inputs["Max"].default_value = .065
    tone.inputs["Seed"].default_value = 1104
    store = node(tree, "GeometryNodeStoreNamedAttribute", "Tone follows surface points", (-400, 250))
    store.inputs["Name"].default_value = "BrushTone"
    tree.links.new(points.outputs["Points"], store.inputs["Geometry"])
    tree.links.new(tone.outputs["Value"], store.inputs["Value"])
    brush = node(tree, "GeometryNodeObjectInfo", "Curved .15x.12m soft footprint", (-400, 650))
    brush.inputs["Object"].default_value = template
    brush.transform_space = "ORIGINAL"
    instances = node(tree, "GeometryNodeInstanceOnPoints", "Curvature-aligned surface coat", (-150, 250))
    tree.links.new(store.outputs["Geometry"], instances.inputs["Points"])
    tree.links.new(brush.outputs["Geometry"], instances.inputs["Instance"])
    tree.links.new(points.outputs["Rotation"], instances.inputs["Rotation"])
    size = node(tree, "FunctionNodeRandomValue", "Stable slight footprint size variation", (-400, -400))
    size.inputs["Min"].default_value = .65
    size.inputs["Max"].default_value = 1.30
    size.inputs["Seed"].default_value = 1105
    tree.links.new(size.outputs["Value"], instances.inputs["Scale"])
    realize = node(tree, "GeometryNodeRealizeInstances", "Evaluated stamp mesh for export research", (100, 250))
    tree.links.new(instances.outputs[0], realize.inputs[0])
    output = node(tree, "NodeGroupOutput", "Coat only; hull remains a separate closed mesh", (350, 250))
    tree.links.new(realize.outputs[0], output.inputs["Geometry"])
    modifier = coat.modifiers.new("Attached curved micro dabs", "NODES")
    modifier.node_group = group
    coat["experimental_role"] = "Optional micro-brush ablation; body remains separately closed."
    coat["footprint_m"] = [.15, .12]
    coat["attachment_offset_m"] = .003
    print("MICRO COAT BUILT")


def show_coat(enabled):
    """Keep the body-only and coated candidates independently reviewable."""
    coat = bpy.data.objects[PREFIX + "PaintCoat"]
    coat.hide_render = not enabled
    coat.hide_set(not enabled)
