"""Capture limited offline camera sequences for the selected C lighting-plane prototype."""

exec(compile(open('D:/Dev/ClouDream/Tools/GeminiReview/build_c_deferred.py',encoding='utf-8').read(),'build_c_deferred.py','exec'))


def capture():
    """Record eight orbit samples and twelve consecutive small-arc positions without claiming interactive temporal stability."""
    scene=bpy.data.scenes['C_PaintedPlanes']
    folder=ROOT/'02_Renders/Motion'
    folder.mkdir(exist_ok=True)
    target=Vector((0,0,4.2))
    set_light(scene,0)
    scene.camera.data.ortho_scale=14.2
    poses=[]
    for kind,count in [('Orbit',8),('Arc',12)]:
        for index in range(count):
            degrees=index*45
            if kind=='Arc':degrees=index-5.5
            angle=math.radians(degrees)
            direction=Vector((math.sin(angle),-math.cos(angle),.18)).normalized()
            scene.camera.location=target+direction*26
            scene.camera.rotation_euler=(target-scene.camera.location).to_track_quat('-Z','Y').to_euler()
            scene.frame_set(index+1)
            path=folder/(kind+'_'+str(index).zfill(2)+'.png')
            scene.render.filepath=str(path)
            bpy.ops.render.render(write_still=True,scene=scene.name)
            poses.append({'kind':kind,'index':index,'degrees':degrees,'frame':index+1,'file':path.name,
                          'camera':list(scene.camera.location)})
            write('04_Validation/motion_progress.json',{'kind':kind,'index_done':index+1,'total':count})
            print('C_MOTION_CAPTURED',kind,index,flush=True)
    scene.frame_set(1)
    write('04_Validation/motion_capture.json',{'poses':poses,'meaning':'Offline native Blender renders;8separatedviews and12smallconsecutiveposes. Not game/TAA/performance certification.'})
    render('C_PaintedPlanes','Front','R4',0)
    print('C_MOTION_COMPLETE',flush=True)
