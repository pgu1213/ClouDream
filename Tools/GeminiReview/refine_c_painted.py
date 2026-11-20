"""Apply the final Argon suggestions without changing fine opacity or adding any mesh."""

exec(compile(open('D:/Dev/ClouDream/Tools/GeminiReview/build_c_deferred.py',encoding='utf-8').read(),'build_c_deferred.py','exec'))


def refine():
    """Concentrate broad lighting weights near the front shell and gently recover highlight variation."""
    scene=bpy.data.scenes['C_PaintedPlanes']
    proxy=next(o for o in scene.objects if o.type=='VOLUME' and 'ShadingProxy' in o.name)
    shader=proxy.data.materials[0].node_tree
    density=shader.nodes['Native P10 optical density'].outputs['Density']
    gain=shader.nodes.new('ShaderNodeMath')
    gain.name='Shallow lighting moment shell only; native opacity unchanged'
    gain.operation='MULTIPLY'
    gain.inputs[1].default_value=1.8
    shader.links.new(density,gain.inputs[0])
    shader.links.new(gain.outputs[0],shader.nodes['Single optical volume'].inputs['Density'])
    shader.links.new(gain.outputs[0],shader.nodes['Density-limited emission'].inputs[0])
    tree=scene.compositing_node_group
    fine=tree.nodes['Normalize integrated illumination R over B'].outputs[0]
    painted=tree.nodes['Native-proxy lighting blend'].outputs[0]
    gate=tree.nodes.new('ShaderNodeMapRange')
    gate.name='Reintroduce fine variation only in bright paint'
    gate.interpolation_type='SMOOTHERSTEP'
    gate.inputs['From Min'].default_value=.58
    gate.inputs['From Max'].default_value=.85
    tree.links.new(painted,gate.inputs['Value'])
    amount=math_node(tree,'Fine highlight detail amount','MULTIPLY',gate.outputs[0],.16)
    delta=math_node(tree,'Fine minus painted lighting','SUBTRACT',fine,painted)
    amended=math_node(tree,'Bright-only detail recovery','ADD',painted,
                      math_node(tree,'Bounded fine highlight deviation','MULTIPLY',delta,amount))
    combined=tree.nodes['Illumination plus object-space pigment']
    tree.links.new(amended,combined.inputs[0])
    set_palette(tree.nodes['Post-integration art palette'],[
        (.08,(.035,.052,.15,1)),(.29,(.075,.115,.27,1)),(.43,(.15,.23,.43,1)),
        (.57,(.28,.34,.54,1)),(.72,(.82,.65,.51,1)),(.89,(.98,.84,.63,1)),(.995,(1,.94,.78,1))])
    write('04_Validation/final_refinement.json',{'method':'C_PaintedPlanes','fine_density_change':False,
          'proxy_extinction_and_emission_gain':1.8,'purpose':'Front-weighted lighting moments; ratio preserves neutral carrier energy',
          'fine_detail_recovery':.16,'highlight_gate':[.58,.85],
          'shadow_palette':'Continuous additional blue-violet separation; no stepped threshold bands',
          'changes_together':'Proxy weighting, highlight recovery, and dark palette tuned together; not a one-variable causal test.'})
    print('C_PAINTED_FINAL_REFINEMENT_APPLIED',flush=True)
