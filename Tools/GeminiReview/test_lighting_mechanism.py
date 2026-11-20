"""Falsify lighting-design mechanisms on unchanged P11 density, without matching a composition."""

import json
from pathlib import Path
import time
import numpy as np
from scipy import ndimage, spatial
import moderngl
from PIL import Image, ImageDraw, ImageFont
from run_painterly_trial import Renderer

ROOT=Path('D:/AI/Codex/CloudLightingMechanism_2026-11-06')
P11=Path('D:/AI/Codex/CloudPainterlyTrial_2026-11-05')
HERE=Path(__file__).resolve().parent
SUNS=[(-.72,-.05,.69),(.72,-.05,.69),(-.25,-.85,.46)]
LABELS=['P11_scalar_paint','Base_unpainted','Visibility_only','Patch_normal_only','Normal_and_visibility','N_V_sharp_tone','N_V_tone_shape','Tone_only']


def write(relative,value):
    """Save explicit experiment conditions, not a target-style success score."""
    (ROOT/relative).write_text(json.dumps(value,ensure_ascii=False,indent=2),encoding='utf-8')


def upload(context,array):
    """Upload XYZ fields with OpenGL X-fast memory ordering and clamped linear sampling."""
    components=1
    axes=(2,1,0)
    if array.ndim==4:
        components=array.shape[3]
        axes=(2,1,0,3)
    raw=np.ascontiguousarray(array.astype(np.float16).transpose(axes)).tobytes()
    texture=context.texture3d(tuple(array.shape[:3]),components,raw,alignment=1,dtype='f2')
    texture.filter=(moderngl.LINEAR,moderngl.LINEAR)
    texture.repeat_x=False
    texture.repeat_y=False
    texture.repeat_z=False
    return texture


def make_patch_field():
    """Construct fixed 3D patch normals and ellipse masks from the existing cloud guide."""
    meta=json.loads((P11/'02_Data/runtime.json').read_text())
    runtime=np.load(P11/'02_Data/runtime_fields.npz')
    guide=np.load(P11/'02_Data/stroke_guide.npz')
    vertices=guide['points'][guide['triangles']]
    area=np.linalg.norm(np.cross(vertices[:,1]-vertices[:,0],vertices[:,2]-vertices[:,0]),axis=-1)
    rng=np.random.default_rng(6106)
    count=2200
    triangles=vertices[rng.choice(len(vertices),count,p=area/area.sum())]
    a=np.sqrt(rng.random(count))
    b=rng.random(count)
    centers=triangles[:,0]*(1-a[:,None])+triangles[:,1]*(a*(1-b))[:,None]+triangles[:,2]*(a*b)[:,None]
    coords=((centers-np.array(meta['shading_minimum']))/(np.array(meta['shading_maximum'])-meta['shading_minimum'])*np.array(runtime['shading'].shape[:3])-.5).T
    normals=np.stack([ndimage.map_coordinates(runtime['shading'][...,axis].astype(float),coords,order=1,mode='nearest',prefilter=False) for axis in range(3)],axis=-1)
    normals/=np.maximum(np.linalg.norm(normals,axis=-1)[:,None],1e-7)
    preferred=np.tile([0,0,1.0],(count,1))
    tangent=preferred-normals*np.sum(normals*preferred,axis=-1)[:,None]
    degenerate=np.linalg.norm(tangent,axis=-1)<.1
    tangent[degenerate]=np.cross(normals[degenerate],[0,1,0])
    tangent/=np.maximum(np.linalg.norm(tangent,axis=-1)[:,None],1e-7)
    bitangent=np.cross(normals,tangent)
    patch_normal=normals+tangent*rng.uniform(-.65,.65,(count,1))+bitangent*rng.uniform(-.65,.65,(count,1))
    patch_normal/=np.linalg.norm(patch_normal,axis=-1)[:,None]
    lengths=rng.uniform(.18,.42,count)
    widths=rng.uniform(.12,.25,count)
    minimum=np.array(meta['minimum'])
    maximum=np.array(meta['maximum'])
    shape=tuple(runtime['density'].shape)
    result=np.zeros(shape+(4,),dtype=np.float16)
    tree=spatial.cKDTree(centers)
    for start in range(0,shape[2],16):
        end=min(start+16,shape[2])
        axes=[minimum[axis]+(np.arange(shape[axis])+.5)*(maximum[axis]-minimum[axis])/shape[axis] for axis in range(3)]
        x,y,z=np.meshgrid(axes[0],axes[1],axes[2][start:end],indexing='ij')
        points=np.stack([x,y,z],axis=-1)
        _,indices=tree.query(points,workers=4)
        delta=points-centers[indices]
        u=np.sum(delta*tangent[indices],axis=-1)/lengths[indices]
        v=np.sum(delta*bitangent[indices],axis=-1)/widths[indices]
        w=np.sum(delta*normals[indices],axis=-1)/.25
        mask=np.clip(1-u*u-v*v-w*w,0,1)
        result[:,:,start:end,:3]=patch_normal[indices]
        result[:,:,start:end,3]=mask*mask*(3-2*mask)
    np.savez_compressed(ROOT/'03_Experiments/patch_field.npz',field=result)
    write('05_Validation/patch_contract.json',{'patch_count':count,'seed':6106,'fixed_local_3D':True,'parent_geometry_changed':False,
          'normal_perturbation':'bounded tangent-space offsets +/-0.65; normalized, perpatch constant before0.65blend with parent',
          'shape':'nearest surface-patch partition with compact elliptical3Dmask. This diagnostic is not a final brush-baking method and can produce Voronoi/facet artifacts.',
          'length_range': [.18,.42],'width_range':[.12,.25]})


def bake_sun_paths():
    """Integrate actual density along sunlight rays into coarse optical-depth caches for three lights."""
    meta=json.loads((P11/'02_Data/runtime.json').read_text())
    density=np.load(P11/'02_Data/runtime_fields.npz')['density']
    context=moderngl.create_standalone_context(require=430)
    texture=upload(context,density)
    texture.use(0)
    shape=tuple(int(value) for value in (np.array(density.shape)+1)//2)
    output=context.texture3d(shape,4,dtype='f2')
    output.bind_to_image(0,read=False,write=True)
    shader=context.compute_shader('''#version 430
    layout(local_size_x=4,local_size_y=4,local_size_z=4)in;
    layout(rgba16f,binding=0)writeonly uniform image3D resultField;
    uniform sampler3D densityTex;uniform vec3 boxMin;uniform vec3 boxMax;uniform vec3 toSun;
    // Integrate extinction toward the light, distinct from the camera optical path.
    void main()
    {
        ivec3 index=ivec3(gl_GlobalInvocationID);ivec3 size=imageSize(resultField);
        if(any(greaterThanEqual(index,size))){return;}
        vec3 origin=boxMin+(vec3(index)+.5)/vec3(size)*(boxMax-boxMin);
        float stepSize=.0495;float tau=0;
        for(int i=0;i<512;i++)
        {
            vec3 point=origin+toSun*(float(i)+.5)*stepSize;
            if(any(lessThan(point,boxMin))||any(greaterThan(point,boxMax))||tau>=24){break;}
            tau+=texture(densityTex,(point-boxMin)/(boxMax-boxMin)).r*stepSize;
        }
        imageStore(resultField,index,vec4(tau,exp(-tau),0,1));
    }''')
    shader['densityTex'].value=0
    shader['boxMin'].value=tuple(meta['minimum'])
    shader['boxMax'].value=tuple(meta['maximum'])
    records=[]
    for index,direction in enumerate(SUNS):
        normalized=np.array(direction)/np.linalg.norm(direction)
        shader['toSun'].value=tuple(normalized)
        start=time.perf_counter()
        shader.run(*tuple(int((n+3)//4) for n in shape))
        context.memory_barrier()
        context.finish()
        field=np.frombuffer(output.read(),dtype=np.float16).reshape(shape[2],shape[1],shape[0],4).transpose(2,1,0,3).copy()
        assert np.isfinite(field).all()
        np.savez_compressed(ROOT/'03_Experiments'/f'sun_{index}.npz',field=field)
        records.append({'sun':normalized.tolist(),'shape':list(shape),'tau_range':[float(field[...,0].min()),float(field[...,0].max())],
                        'wall_seconds_for_cache_only':time.perf_counter()-start})
    write('05_Validation/sun_path_contract.json',{'records':records,'step_m':.0495,'max_steps':512,'tau_stop':24,
          'definition':'tau=integral density(p+s*sun)ds; raw transmittance exp(-tau). Coarse cache with linear interpolation, not exact scattering.',
          'artistic_rendering':'For readability the later NPR shader uses exp(-0.28*tau), not the physical rawT. Explicit artistic compression, not a physical solar solution.',
          'performance_scope':'Cache construction walltime is diagnostic only; dynamic cache updates, game GPU time, and consistency under deformation are not validated.'})


def write_shader():
    """Reuse P11 integration and change only the isolated shading rule."""
    original=(HERE/'painterly_trial.frag').read_text()
    start=original.index('vec3 shadePoint(')
    end=original.index('// Intersect an axis-aligned',start)
    replacement='''// Controlled NPR diagnostics: shape/alpha integration remains untouched.
vec3 shadePoint(vec3 point, bool paint, float edgeMask)
{
    vec4 data=texture(shadingTex,(point-shadingMin)/(shadingMax-shadingMin));
    vec3 normal=normalize(data.xyz+vec3(1e-8));
    vec4 patch=texture(patchTex,densityCoordinates(point));
    if(studyMode==3||studyMode==4||studyMode==5||studyMode==6)
    {
        normal=normalize(mix(normal,patch.xyz,.65));
    }
    float direct=dot(normal,sunDirection)*.5+.5;
    float sky=normal.z*.5+.5;
    float visibility=1.0;
    if(studyMode==2||studyMode==4||studyMode==5||studyMode==6)
    {
        visibility=exp(-.28*texture(sunPathTex,densityCoordinates(point)).r);
    }
    float light=(.72*direct*visibility+.28*sky)*(.82*data.w+.18);
    if(studyMode==0&&paint)
    {
        float brush=texture(brushTex,densityCoordinates(point)).r*2.0-1.0;
        float terminator=1.0-smoothstep(.08,.32,abs(light-.60));
        light+=brush*brushStrength*terminator*edgeMask;
    }
    if(studyMode<5){return palette(light)*.98;}
    float threshold=.57;
    if(studyMode==6)
    {
        // Alter transition shape, not extinction or an unconditionally bright painted color.
        threshold+=(patch.w-.35)*.065;
    }
    vec3 cool=mix(vec3(.065,.105,.25),vec3(.18,.27,.52),smoothstep(.08,.54,light));
    float lit=smoothstep(threshold-.045,threshold+.045,light);
    return mix(cool,vec3(.98,.82,.60),lit)*.98;
}

'''
    result='uniform sampler3D sunPathTex;\nuniform sampler3D patchTex;\nuniform int studyMode;\n'+original[:start]+replacement+original[end:]
    (ROOT/'06_Source/mechanism.frag').write_text(result)


def save_image(name,rgba):
    """Convert linearRGB for display; preserve and separately measure camera optical alpha."""
    alpha=rgba[...,3:4]
    color=rgba[...,:3]*alpha+np.array([.085,.17,.25])*(1-alpha)
    color=np.where(color<=.0031308,color*12.92,1.055*np.maximum(color,0)**(1/2.4)-.055)
    image=Image.fromarray(np.uint8(np.clip(color,0,1)*255+.5))
    folder=ROOT/'03_Experiments/M1'
    folder.mkdir(exist_ok=True)
    image.save(folder/(name+'.png'))
    return image


def render():
    """Ablate six rules for the same density, camera, palette colors, seed, and three light directions."""
    write_shader()
    renderer=Renderer(800,640,fragment_path=ROOT/'06_Source/mechanism.frag')
    patch=upload(renderer.context,np.load(ROOT/'03_Experiments/patch_field.npz')['field'])
    patch.use(7)
    renderer.program['patchTex'].value=7
    renderer.program['sunPathTex'].value=8
    records=[]
    for sun,direction in enumerate(SUNS):
        texture=upload(renderer.context,np.load(ROOT/'03_Experiments'/f'sun_{sun}.npz')['field'])
        texture.use(8)
        renderer.set_sun(direction)
        for view,options in [('Front',{}),('Close',{'target':(-1.1,-.5,5.8),'scale':4.5})]:
            renderer.set_camera(**options)
            reference_alpha=None
            for mode,label in enumerate(LABELS):
                renderer.program['studyMode'].value=mode
                rgba,_=renderer.draw(mode=4,skipping=False)
                assert np.isfinite(rgba).all()
                if reference_alpha is None:
                    reference_alpha=rgba[...,3]
                difference=float(np.max(np.abs(reference_alpha-rgba[...,3])))
                assert difference==0
                save_image(f'S{sun}_{view}_{mode}_{label}',rgba)
                records.append({'sun':sun,'view':view,'mode':mode,'camera_alpha_max_difference':difference})
    write('05_Validation/ablation.json',records)
    font=ImageFont.truetype('C:/Windows/Fonts/arial.ttf',22)
    for view in ['Front','Close']:
        board=Image.new('RGB',(3200,1360),(19,29,42))
        draw=ImageDraw.Draw(board)
        for mode,label in enumerate(LABELS):
            x=(mode%4)*800
            y=(mode//4)*680
            draw.text((x+12,y+12),str(mode)+' / '+label,font=font,fill='white')
            board.paste(Image.open(ROOT/'03_Experiments/M1'/f'S0_{view}_{mode}_{label}.png'),(x,y+40))
        board.save(ROOT/'03_Experiments'/('Ablation_'+view+'.png'))
    board=Image.new('RGB',(2400,1360),(19,29,42))
    draw=ImageDraw.Draw(board)
    for sun in range(3):
        for row,mode in enumerate([0,6]):
            draw.text((sun*800+12,row*680+12),f'Sun{sun} / '+LABELS[mode],font=font,fill='white')
            board.paste(Image.open(ROOT/'03_Experiments/M1'/f'S{sun}_Front_{mode}_{LABELS[mode]}.png'),(sun*800,row*680+40))
    board.save(ROOT/'03_Experiments/Light_Response.png')
    print('CONTROLLED_RENDER_DONE',len(records))


if __name__=='__main__':
    make_patch_field()
    bake_sun_paths()
    render()
