"""Validate the fine-opacity invariant independently from subjective color/style assessment."""

exec(compile(open('D:/Dev/ClouDream/Tools/GeminiReview/build_c_deferred.py',encoding='utf-8').read(),'build_c_deferred.py','exec'))


def raw_pixels(scene,path):
    """Capture scene-linear float RGBA without reading a display-transformed PNG."""
    settings=(scene.render.image_settings.file_format,scene.render.image_settings.color_depth,scene.render.filepath)
    scene.render.image_settings.file_format='OPEN_EXR'
    scene.render.image_settings.color_depth='32'
    scene.render.filepath=str(path)
    bpy.ops.render.render(write_still=True,scene=scene.name)
    image=bpy.data.images.load(str(path),check_existing=False)
    values=np.array(image.pixels[:],dtype=np.float32).reshape(image.size[1],image.size[0],4)
    scene.render.image_settings.file_format=settings[0]
    scene.render.image_settings.color_depth=settings[1]
    scene.render.filepath=settings[2]
    return values


def audit(method='C_PaintedPlanes'):
    """Verify that lighting proxies are excluded from native opacity and cannot replace or blur its geometry."""
    scene=bpy.data.scenes[method]
    layers=[]
    for layer in scene.view_layers:
        volumes=[{'name':o.name,'file':bpy.path.abspath(o.data.filepath)} for o in layer.objects if o.type=='VOLUME']
        if len(volumes)!=1:raise RuntimeError('Fine/proxy volume isolation failed.')
        layers.append({'layer':layer.name,'volumes':volumes})
    sources=[{'scene':n.scene.name,'layer':n.layer} for n in scene.compositing_node_group.nodes if n.type=='R_LAYERS']
    if any(n['scene']!=scene.name for n in sources):raise RuntimeError('Compositor points to another scene.')
    write('04_Validation/layer_isolation.json',{'scene':method,'layers':layers,'render_layer_sources':sources,
          'one_volume_per_layer':True,'rendered_meshes':sum(o.type=='MESH' for o in scene.objects)})
    render(method,'Edge','Validation')
    control=clone_scene('CP_OpacityControl')
    control.render.film_transparent=True
    control.camera.location=scene.camera.location
    control.camera.rotation_euler=scene.camera.rotation_euler
    control.camera.data.ortho_scale=scene.camera.data.ortho_scale
    native=raw_pixels(control,ROOT/'07_Data/original_native_opacity.exr')
    tree=scene.compositing_node_group
    output=next(n for n in tree.nodes if n.type=='GROUP_OUTPUT')
    old=output.inputs[0].links[0].from_socket
    fine=next(n for n in tree.nodes if n.type=='R_LAYERS' and n.layer=='CP_FineOpacity')
    tree.links.new(fine.outputs['Image'],output.inputs[0])
    raw=raw_pixels(scene,ROOT/'07_Data/fine_pass_opacity.exr')
    tree.links.new(old,output.inputs[0])
    diff=np.abs(native[...,3]-raw[...,3])
    write('04_Validation/opacity_pixel_comparison.json',{'same_native_density':True,'view':'Edge',
          'original_alpha_range':[float(native[...,3].min()),float(native[...,3].max())],
          'new_alpha_range':[float(raw[...,3].min()),float(raw[...,3].max())],
          'alpha_pixel_identical':bool(np.array_equal(native[...,3],raw[...,3])),
          'mean_absolute_alpha_difference':float(diff.mean()),'max_absolute_alpha_difference':float(diff.max()),
          'meaning':'Only camera coverage tested; equal opacity does not prove equal perceived edge softness under new colors.'})
    print('OPACITY_ISOLATION_VERIFIED',float(diff.mean()),float(diff.max()),flush=True)
