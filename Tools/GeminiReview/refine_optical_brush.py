"""Isolate grazing-mask faceting before judging optical brush geometry potential."""

exec(compile(open('D:/Dev/ClouDream/Tools/GeminiReview/build_candidate_refinement.py',encoding='utf-8').read(),'build_candidate_refinement.py','exec'))


def coherent_grazing(revision='R1'):
    """Replace triangle-face-dependent opacity with a continuous parent-support direction, leaving positions and light fields unchanged."""
    scene=bpy.data.scenes['H_OpticalBrush']
    obj=next(o for o in scene.objects if o.type=='MESH')
    suffix=''
    if revision=='R2':suffix='_R2'
    source=np.load(ROOT/('07_Data/projected_dabs'+suffix+'.npz'))
    ids=source['ids']
    vertices_per_patch=len(source['points'])//len(source['anchors'])
    anchor_normals=source['normals'][np.arange(len(source['anchors']))*vertices_per_patch]
    support=anchor_normals[ids]
    attribute=obj.data.attributes.new('cr_support_normal','FLOAT_VECTOR','POINT')
    attribute.data.foreach_set('vector',np.ascontiguousarray(support,dtype=np.float32).ravel())
    tree=obj.data.materials[0].node_tree
    mask=tree.nodes['Suppress edge-on paper geometry']
    absolute=mask.inputs['Value'].links[0].from_node
    dot=absolute.inputs[0].links[0].from_node
    support_node=tree.nodes.new('ShaderNodeAttribute')
    support_node.attribute_name='cr_support_normal'
    support_node.name='Continuous physical support facing; no per-triangle alpha facets'
    tree.links.new(support_node.outputs['Vector'],dot.inputs[0])
    write('04_Validation/coherent_grazing_ablation'+suffix+'.json',{'same_positions':True,'same_lighting':True,'same_opacity_cap':tree.nodes['Opacity cap'].inputs[1].default_value,
          'only_change':'View-fade uses constant physical parent support normal per dab, not triangle True Normal',
          'purpose':'Distinguish geometric intersections from alpha faceting; does not prove temporal stability'})
    print('COHERENT_GRAZING_MASK_APPLIED',flush=True)


def dense_geometry():
    """Test finer curved tessellation and first-exit placement while retaining the original optical base."""
    scene=bpy.data.scenes['H_OpticalBrush']
    for obj in list(scene.objects):
        if obj.type=='MESH':bpy.data.objects.remove(obj,do_unlink=True)
    material=surface_material(bpy.data.materials['MT_OpticalPaint'],'CR_DenseOpticalDabs',True,.70)
    material.node_tree.nodes['Wide soft brush edge'].inputs['From Min'].default_value=.32
    material.node_tree.nodes['Wide soft brush edge'].inputs['From Max'].default_value=.52
    add_dabs(scene,material,'R2')
    coherent_grazing('R2')
    obj=next(o for o in scene.objects if o.type=='MESH')
    data=np.load(ROOT/'07_Data/conformal_fields_R2.npz')
    valid=obj.data.attributes.new('cr_valid_support','FLOAT','POINT')
    valid.data.foreach_set('value',data['valid'])
    tree=material.node_tree
    attribute=tree.nodes.new('ShaderNodeAttribute')
    attribute.attribute_name='cr_valid_support'
    cap=tree.nodes['Opacity cap']
    current=cap.inputs[0].links[0].from_socket
    filtered=math_node(tree,'Fade unresolved optical support','MULTIPLY',current,attribute.outputs['Fac'])
    tree.links.new(filtered,cap.inputs[0])
    write('04_Validation/dense_geometry.json',{'patches':1300,'vertices':len(obj.data.vertices),
          'triangles':sum(len(p.vertices)-2 for p in obj.data.polygons),'opacity_cap':.70,
          'alpha_radius':[.32,.52],'density':'unchanged P10 native .0165m optical base in geometry-only ablation',
          'limit':'Higher tessellation is a quality diagnostic; not a game-ready polygon budget or performance pass.'})
    print('DENSE_OPTICAL_BRUSH_READY',flush=True)


def install_soft_base():
    """Write a separately smoothed optical base and fresh matching sunlight caches for the role-separated hybrid."""
    metadata=json.loads((PRIOR/'08_Data/density2.json').read_text())
    values=np.load(ROOT/'07_Data/smooth_density.npz')['density'].astype(np.float32)
    lo=np.array(metadata['minimum'])
    size=.033
    transform=vdb.createLinearTransform([[size,0,0,0],[0,size,0,0],[0,0,size,0],
                                        [float(lo[0]+size*.5),float(lo[1]+size*.5),float(lo[2]+size*.5),1]])
    density=vdb.FloatGrid(background=0)
    density.name='density'
    density.gridClass=vdb.GridClass.FOG_VOLUME
    density.transform=transform
    density.copyFromArray(values,tolerance=.0005)
    path=str(PRIOR/'08_Data/MT_OpticalFields.vdb')
    grids=[density,vdb.read(path,'mt_normal'),vdb.read(path,'mt_brush')]
    visibility=np.load(ROOT/'07_Data/SolarRebake/08_Data/sun_visibility.npz')['visibility'].astype(np.float32)
    grid=vdb.Vec3SGrid(background=(0,0,0))
    grid.name='mt_visibility'
    grid.transform=grids[1].transform
    grid.copyFromArray(visibility,tolerance=(.0001,.0001,.0001))
    grids.append(grid)
    vdb.write(str(ROOT/'07_Data/SoftBase.vdb'),grids=grids)
    scene=bpy.data.scenes['H_OpticalBrush']
    volume=next(o for o in scene.objects if o.type=='VOLUME')
    volume.data.filepath=str(ROOT/'07_Data/SoftBase.vdb')
    dabs=next(o for o in scene.objects if o.type=='MESH')
    shadow=np.load(ROOT/'07_Data/soft_dab_visibility.npz')['visibility']
    dabs.data.attributes['mt_visibility'].data.foreach_set('vector',np.ascontiguousarray(shadow,dtype=np.float32).ravel())
    write('04_Validation/soft_base.json',{'density_voxel':.033,'smoothing_sigma_voxels':.8,'smoothing_sigma_m':.0264,
          'density_active_voxels':density.activeVoxelCount(),'fresh_solar_cache':True,
          'density_changed':True,'original_density_preserved':False,
          'dab_geometry_unchanged_from_dense_geometry_ablation':True,
          'limit':'Reduced-density .033m input plus smoothing; resolution and filtering effects are combined, not isolated.'})
    print('SOFT_OPTICAL_BASE_INSTALLED',flush=True)
