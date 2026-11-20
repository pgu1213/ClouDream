"""Apply GPT-authored changes selected from Argon High's fixed-shape visual review."""

import bpy
from pathlib import Path

BASE = Path('D:/Dev/ClouDream/Tools/GeminiReview/build_cloud_shader_study.py')
exec(compile(BASE.read_text(encoding='utf-8'), str(BASE), 'exec'))


def labeled(tree, label):
    """Find our authored semantic node labels rather than localized Blender node names."""
    return next(item for item in tree.nodes if item.label == label)


def scalar_paint(name, feather):
    """Keep smooth normals and modulate only the lighting transition with directional paint."""
    material = bpy.data.materials['CF_B_R5Surface'].copy()
    material.name = 'CF_' + name
    material.use_fake_user = True
    tree = material.node_tree
    coordinates = next(item for item in tree.nodes if item.type == 'TEX_COORD')
    geometry = next(item for item in tree.nodes if item.type == 'NEW_GEOMETRY')
    labeled(tree, 'Local / macro volume normal').inputs[0].default_value = .42
    labeled(tree, 'Paint tone amplitude').inputs[1].default_value = 0
    ao = labeled(tree, 'Bound valley contrast')
    ao.inputs[1].default_value = .82
    ao.inputs[2].default_value = .18
    stretch = node(tree, 'ShaderNodeVectorMath', 'Directional paint coordinates', (-1800, -1400))
    stretch.operation = 'MULTIPLY'
    stretch.inputs[1].default_value = (.75, 1.2, 1.65)
    tree.links.new(coordinates.outputs['Object'], stretch.inputs[0])
    warp = node(tree, 'ShaderNodeTexNoise', 'Low-frequency painterly flow', (-1600, -1400))
    warp.inputs['Scale'].default_value = 1.7
    warp.inputs['Detail'].default_value = 2
    tree.links.new(coordinates.outputs['Object'], warp.inputs['Vector'])
    scale = node(tree, 'ShaderNodeVectorMath', 'Flow displacement in paint coordinates only', (-1400, -1400))
    scale.operation = 'SCALE'
    scale.inputs['Scale'].default_value = .23
    tree.links.new(warp.outputs['Color'], scale.inputs[0])
    add = node(tree, 'ShaderNodeVectorMath', 'Flow-warped directional dabs', (-1200, -1400))
    add.operation = 'ADD'
    tree.links.new(stretch.outputs[0], add.inputs[0])
    tree.links.new(scale.outputs[0], add.inputs[1])
    brush = node(tree, 'ShaderNodeTexVoronoi', 'Medium dry-brush clusters', (-1000, -1400))
    brush.feature = 'SMOOTH_F1'
    brush.inputs['Scale'].default_value = 4.8
    brush.inputs['Smoothness'].default_value = .40
    tree.links.new(add.outputs[0], brush.inputs['Vector'])
    coarse = scalar(tree, 'SUBTRACT', brush.outputs['Distance'], .40, 'Centered medium brush', (-750, -1400))
    coarse = scalar(tree, 'MULTIPLY', coarse, .42, 'Color threshold modulation; never a normal', (-530, -1400))
    fine = node(tree, 'ShaderNodeTexNoise', 'Fine dry-brush stipple', (-1000, -1700))
    fine.inputs['Scale'].default_value = 34
    fine.inputs['Detail'].default_value = 2
    fine.inputs['Roughness'].default_value = .7
    tree.links.new(add.outputs[0], fine.inputs['Vector'])
    grain = scalar(tree, 'SUBTRACT', fine.outputs['Fac'], .5, 'Centered stipple', (-750, -1700))
    grain = scalar(tree, 'MULTIPLY', grain, .10, 'Restrained fine color grain', (-530, -1700))
    paint = scalar(tree, 'ADD', coarse, grain, 'Two paint scales, no bump shader', (-300, -1400))
    shaded = labeled(tree, 'Shared hull self-occlusion').outputs[0]
    center = scalar(tree, 'SUBTRACT', shaded, .59, 'Highlight-to-shadow transition center', (-750, -2000))
    distance = scalar(tree, 'ABSOLUTE', center, 0, 'Distance from transition', (-530, -2000))
    distance = scalar(tree, 'DIVIDE', distance, .26, 'Transition brush width', (-310, -2000))
    mask = scalar(tree, 'SUBTRACT', 1, distance, 'Paint stays strongest near terminator', (-90, -2000))
    mask.node.use_clamp = True
    paint = scalar(tree, 'MULTIPLY', paint, mask, 'Keep crowns and valleys quiet', (140, -1400))
    finished = labeled(tree, 'Opaque body with painted rim light')
    result = scalar(tree, 'ADD', finished.outputs[0], paint, 'Scalar painted lighting, smooth 3D shape', (400, -1300))
    ramp = labeled(tree, 'Cream light / blue-violet valleys')
    tree.links.new(result, ramp.inputs['Fac'])
    material['paint_contract'] = 'No new geometry and no normal/bump perturbation. Object-space directional dabs affect art-light scalar near its transition.'
    material['macro_normal_mix'] = .42
    material['rim_feather'] = feather
    if feather:
        dot = node(tree, 'ShaderNodeVectorMath', 'Grazing angle from unperturbed geometry', (-1700, -2350))
        dot.operation = 'DOT_PRODUCT'
        tree.links.new(geometry.outputs['Normal'], dot.inputs[0])
        tree.links.new(geometry.outputs['Incoming'], dot.inputs[1])
        facing = scalar(tree, 'ABSOLUTE', dot.outputs['Value'], 0, 'Two-sided angular distance', (-1450, -2350))
        rim = scalar(tree, 'SUBTRACT', .30, facing, 'Feather only the outer grazing zone', (-1200, -2350))
        rim = scalar(tree, 'DIVIDE', rim, .30, 'Normalize narrow rim width', (-980, -2350))
        rim.node.use_clamp = True
        rim = scalar(tree, 'POWER', rim, 2, 'Avoid broad translucent interior patches', (-760, -2350))
        pattern = scalar(tree, 'MULTIPLY_ADD', fine.outputs['Fac'], .55, 'Stipple breaks the rim opacity', (-980, -2600))
        pattern.node.inputs[2].default_value = .30
        alpha = scalar(tree, 'MULTIPLY', rim, pattern, 'Rim-only transparent shader fraction', (-520, -2350))
        alpha = scalar(tree, 'MULTIPLY', alpha, .72, 'Bound feather opacity', (-300, -2350))
        mix = next(item for item in tree.nodes if item.type == 'MIX_SHADER')
        tree.links.new(alpha, mix.inputs[0])
    return material


def build_refinements():
    """Preserve rejected comparisons and add separately named opaque/feathered revisions."""
    scalar_paint('F_ScalarPaint', False)
    scalar_paint('G_FeatheredPaint', True)
    write_json('04_Validation/GPT_changes_after_review1.json', {
        'adopted': ['F1/F4: remove added bump, transition-only directional scalar paint',
                    'F3: macro normal .18 to .42; cavity contrast .70/.30 to .82/.18',
                    'F2: separate bounded grazing-rim transparency test'],
        'deferred': ['F5 geometry pinch removal: fixed positions and indices are the experiment control',
                     'C physical volume tuning and E grid rendering unresolved; neither is selected'],
        'scope': 'Independent node implementation. No vendor source recovered. No Unity changes.'})


def render_refinements():
    """Render identical cameras for the two revisions and inspect their side behavior."""
    for case in ['F_ScalarPaint', 'G_FeatheredPaint']:
        render(case)
        render(case, 'Close', (-.5, -1, .25), (.5, -.5, 5.3), 4.5)
        render(case, 'Side', (1, -.15, .2))
        render(case, 'Back', (.2, 1, .18))
    render('B_R5Surface', 'Side', (1, -.15, .2))
    render('B_R5Surface', 'Back', (.2, 1, .18))
    render('G_FeatheredPaint')
    save()


def stroke_refinement():
    """Replace dark cellular pits with positive, elongated light strokes and quiet highlight variation."""
    material = bpy.data.materials['CF_F_ScalarPaint'].copy()
    material.name = 'CF_H_StrokePaint'
    material.use_fake_user = True
    tree = material.node_tree
    coordinates = next(item for item in tree.nodes if item.type == 'TEX_COORD')
    stretch = node(tree, 'ShaderNodeVectorMath', 'Elongated rising strokes, no cellular pits', (-1800, -3100))
    stretch.operation = 'MULTIPLY'
    stretch.inputs[1].default_value = (1.7, 1.3, .50)
    tree.links.new(coordinates.outputs['Object'], stretch.inputs[0])
    flow = labeled(tree, 'Low-frequency painterly flow')
    warp = node(tree, 'ShaderNodeVectorMath', 'Restrained coherent stroke flow', (-1600, -3350))
    warp.operation = 'SCALE'
    warp.inputs['Scale'].default_value = .15
    tree.links.new(flow.outputs['Color'], warp.inputs[0])
    add = node(tree, 'ShaderNodeVectorMath', 'Rising flow field', (-1350, -3100))
    add.operation = 'ADD'
    tree.links.new(stretch.outputs[0], add.inputs[0])
    tree.links.new(warp.outputs[0], add.inputs[1])
    brush = node(tree, 'ShaderNodeTexNoise', 'Overlapping light strokes, not inverted Voronoi cells', (-1100, -3100))
    brush.inputs['Scale'].default_value = 4.6
    brush.inputs['Detail'].default_value = 2
    brush.inputs['Roughness'].default_value = .55
    tree.links.new(add.outputs[0], brush.inputs['Vector'])
    strokes = node(tree, 'ShaderNodeMapRange', 'Positive stroke opacity; no dark holes', (-850, -3100))
    choices = [item.identifier for item in strokes.bl_rna.properties['interpolation_type'].enum_items]
    if 'SMOOTHSTEP' in choices:
        strokes.interpolation_type = 'SMOOTHSTEP'
    strokes.inputs['From Min'].default_value = .40
    strokes.inputs['From Max'].default_value = .72
    strokes.inputs['To Min'].default_value = 0
    strokes.inputs['To Max'].default_value = .105
    tree.links.new(brush.outputs['Fac'], strokes.inputs['Value'])
    mask = labeled(tree, 'Paint stays strongest near terminator')
    labeled(tree, 'Transition brush width').inputs[1].default_value = .34
    paint = scalar(tree, 'MULTIPLY', strokes.outputs[0], mask.outputs[0], 'Overlap bright strokes along terminator', (-580, -3100))
    macro = labeled(tree, 'Macro normal')
    gate = node(tree, 'ShaderNodeVectorMath', 'Large mass suppresses isolated back-side highlights', (-1100, -3650))
    gate.operation = 'DOT_PRODUCT'
    gate.inputs[1].default_value = LIGHT
    tree.links.new(macro.outputs[0], gate.inputs[0])
    gate_value = scalar(tree, 'MULTIPLY_ADD', gate.outputs['Value'], .65, 'Macro-facing stroke gate', (-850, -3650))
    gate_value.node.inputs[2].default_value = .42
    gate_value.node.use_clamp = True
    paint = scalar(tree, 'MULTIPLY', paint, gate_value, 'Avoid disconnected shadow-side twigs', (-340, -3100))
    quiet = scalar(tree, 'SUBTRACT', flow.outputs['Fac'], .5, 'Quiet lit-zone tone variation', (-850, -3900))
    quiet = scalar(tree, 'MULTIPLY', quiet, .045, 'Avoid featureless highlight plates', (-580, -3900))
    finished = labeled(tree, 'Opaque body with painted rim light')
    result = scalar(tree, 'ADD', finished.outputs[0], paint, 'Positive layered scalar paint', (-80, -3100))
    result = scalar(tree, 'ADD', result, quiet, 'Gradual crown-to-terminator texture change', (160, -3100))
    ramp = labeled(tree, 'Cream light / blue-violet valleys')
    ramp.color_ramp.elements[-1].position = .99
    tree.links.new(result, ramp.inputs['Fac'])
    material['paint_contract'] = 'Opaque, no added bump. Positive elongated noise strokes near terminator, macro-facing attenuation, low-contrast crown variation. No cellular paint subtraction.'
    material['rim_feather'] = False
    write_json('04_Validation/GPT_changes_after_review2.json', {
        'adopted': ['Reject G internal grazing double contours; remain opaque',
                    'Replace cellular subtractive paint with positive elongated strokes',
                    'Widen transition .26 to .34; quiet crown tone; ramp highlight endpoint .86 to .99',
                    'Macro-facing gate suppresses detached back-side stroke highlights'],
        'unchanged': 'Frozen positions/indices; no new cards; C/E deferred; geometry pinch and fuzzy silhouette unresolved'})
    return material
