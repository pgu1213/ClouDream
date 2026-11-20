"""Build shared soft brush-normal fields and finer solar caches for the five-method experiment."""

import json
from pathlib import Path
import numpy as np
from scipy import ndimage,spatial
import moderngl

ROOT=Path('D:/AI/Codex/CloudMethodTournament_2026-11-07')
P11=Path('D:/AI/Codex/CloudPainterlyTrial_2026-11-05')
SUNS=[(-.72,-.05,.69),(.72,-.05,.69),(-.25,-.85,.46)]


def normalize(array):
    """Normalize artist directions without allowing empty vectors to become NaN."""
    return array/np.maximum(np.linalg.norm(array,axis=-1)[...,None],1e-7)


def make_fields(revision='R1'):
    """Blend overlapping anisotropic brush neighborhoods instead of nearest Voronoi cells."""
    mesh=np.load(ROOT/'08_Data/guide.npz')
    points=mesh['points']
    normals=mesh['normals']
    faces=mesh['triangles']
    rng=np.random.default_rng(7117)
    verts=points[faces]
    areas=np.linalg.norm(np.cross(verts[:,1]-verts[:,0],verts[:,2]-verts[:,0]),axis=-1)
    suffix=''
    count=2600
    macro_weight=.6
    perturbation=.32
    width_range=(.14,.30)
    aspect_range=(1.15,2.1)
    angle_range=1.0
    if revision=='R2':
        suffix='_R2'
        count=1800
        macro_weight=.78
        perturbation=.45
        width_range=(.22,.40)
        aspect_range=(1.05,1.65)
        angle_range=np.pi
    selected=rng.choice(len(faces),count,p=areas/areas.sum())
    triangles=verts[selected]
    a=np.sqrt(rng.random(len(selected)))
    b=rng.random(len(selected))
    centers=triangles[:,0]*(1-a[:,None])+triangles[:,1]*(a*(1-b))[:,None]+triangles[:,2]*(a*b)[:,None]
    n=normalize(normals[faces[selected,0]]*(1-a[:,None])+normals[faces[selected,1]]*(a*(1-b))[:,None]+normals[faces[selected,2]]*(a*b)[:,None])
    macro=normalize((centers-np.array([0,0,4.2]))*np.array([.045,.12,.055]))
    n=normalize(n*(1-macro_weight)+macro*macro_weight)
    up=np.tile([0,0,1.],(len(n),1))
    tangent=up-n*np.sum(up*n,axis=-1)[:,None]
    degenerate=np.linalg.norm(tangent,axis=-1)<.1
    tangent[degenerate]=np.cross(n[degenerate],[0,1,0])
    tangent=normalize(tangent)
    side=np.cross(n,tangent)
    angle=rng.uniform(-angle_range,angle_range,len(n))
    u=tangent*np.cos(angle[:,None])+side*np.sin(angle[:,None])
    v=np.cross(n,u)
    artist=normalize(n+u*rng.uniform(-perturbation,perturbation,(len(n),1))+v*rng.uniform(-perturbation,perturbation,(len(n),1)))
    width=rng.uniform(*width_range,len(n))
    length=width*rng.uniform(*aspect_range,len(n))
    value=rng.uniform(-1,1,len(n))
    tree=spatial.cKDTree(centers)

    def evaluate(query):
        """Interpolate coherent patch directions with soft anisotropic weights and a parent fallback."""
        distances,ids=tree.query(query,k=6,workers=4)
        delta=query[...,None,:]-centers[ids]
        du=np.sum(delta*u[ids],axis=-1)/length[ids]
        dv=np.sum(delta*v[ids],axis=-1)/width[ids]
        dn=np.sum(delta*n[ids],axis=-1)/.25
        w=np.exp(-(du*du+dv*dv+dn*dn)*2)
        total=w.sum(axis=-1)
        patch=(artist[ids]*w[...,None]).sum(axis=-2)/np.maximum(total[...,None],1e-7)
        closest=n[ids[...,0]]
        confidence=np.minimum(total,1)[...,None]
        result=normalize(patch*confidence+closest*(1-confidence))
        accent=(value[ids]*w).sum(axis=-1)/np.maximum(total,.25)
        return result,accent

    vertex_n,vertex_value=evaluate(points)
    np.savez_compressed(ROOT/('08_Data/mesh_attributes'+suffix+'.npz'),normals=vertex_n.astype(np.float32),value=vertex_value.astype(np.float32),
                        centers=centers.astype(np.float32),directions=n.astype(np.float32),u=u.astype(np.float32),v=v.astype(np.float32),
                        width=width.astype(np.float32),length=length.astype(np.float32),patch_normals=artist.astype(np.float32),patch_value=value.astype(np.float32))
    meta=json.loads((P11/'02_Data/runtime.json').read_text())
    shape=tuple(meta['shape'])
    lo=np.array(meta['minimum']);hi=np.array(meta['maximum'])
    result=np.zeros(shape+(4,),dtype=np.float16)
    for start in range(0,shape[2],8):
        end=min(start+8,shape[2])
        axes=[lo[i]+(np.arange(shape[i])+.5)*(hi[i]-lo[i])/shape[i] for i in range(3)]
        x,y,z=np.meshgrid(axes[0],axes[1],axes[2][start:end],indexing='ij')
        q=np.stack([x,y,z],axis=-1)
        artist_n,accent=evaluate(q)
        result[:,:,start:end,:3]=artist_n
        result[:,:,start:end,3]=accent
    np.savez_compressed(ROOT/('08_Data/brush_field'+suffix+'.npz'),field=result)
    (ROOT/('08_Data/field_contract'+suffix+'.json')).write_text(json.dumps({'minimum':lo.tolist(),'maximum':hi.tolist(),'shape':list(shape),
          'seed':7117,'patches':count,'macro_local_normal_mix':[macro_weight,1-macro_weight],'normal_perturbation':perturbation,
          'method':'Soft overlapping tangent ellipses, six neighboring anchors. No nearest-cell quantization, no image-space pattern.',
          'width_range':width_range,'aspect_range':aspect_range,'native_density_voxel':.0165},indent=2))
    print('SHARED_FIELDS_READY',flush=True)


def solar(revision='R1'):
    """Integrate sunlight through finer source density into full-resolution style-field caches."""
    suffix=''
    if revision=='R2':suffix='_R2'
    meta=json.loads((ROOT/('08_Data/density2'+suffix+'.json')).read_text())
    data=np.load(ROOT/('08_Data/density2'+suffix+'.npz'))['density']
    field_meta=json.loads((ROOT/'08_Data/field_contract.json').read_text())
    ctx=moderngl.create_standalone_context(require=430)
    tex=ctx.texture3d(tuple(data.shape),1,np.ascontiguousarray(data.transpose(2,1,0)).tobytes(),dtype='f2',alignment=1)
    tex.filter=(moderngl.LINEAR,moderngl.LINEAR);tex.repeat_x=False;tex.repeat_y=False;tex.repeat_z=False;tex.use(0)
    shape=tuple(field_meta['shape'])
    output=ctx.texture3d(shape,4,dtype='f2');output.bind_to_image(0,read=False,write=True)
    shader=ctx.compute_shader('''#version 430
    layout(local_size_x=4,local_size_y=4,local_size_z=4)in;
    layout(rgba16f,binding=0)writeonly uniform image3D resultField;
    uniform sampler3D densityTex;uniform vec3 densityMin;uniform vec3 densityMax;
    uniform vec3 fieldMin;uniform vec3 fieldMax;uniform vec3 toSun;
    // Cache artistic sun visibility from the actual3D extinction field.
    void main(){ivec3 id=ivec3(gl_GlobalInvocationID);ivec3 size=imageSize(resultField);
    if(any(greaterThanEqual(id,size))){return;}
    vec3 p=fieldMin+(vec3(id)+.5)/vec3(size)*(fieldMax-fieldMin);float tau=0;
    for(int i=0;i<768;i++){vec3 q=p+toSun*(float(i)+.5)*.02475;
    if(any(lessThan(q,densityMin))||any(greaterThan(q,densityMax))||tau>25){break;}
    tau+=texture(densityTex,(q-densityMin)/(densityMax-densityMin)).r*.02475;}
    imageStore(resultField,id,vec4(exp(-tau*.14),tau,0,1));}''')
    shader['densityTex'].value=0
    for name,key in [('densityMin','minimum'),('densityMax','maximum')]:shader[name].value=tuple(meta[key])
    for name,key in [('fieldMin','minimum'),('fieldMax','maximum')]:shader[name].value=tuple(field_meta[key])
    channels=[]
    for direction in SUNS:
        d=np.array(direction);d=d/np.linalg.norm(d);shader['toSun'].value=tuple(d)
        shader.run(*tuple((n+3)//4 for n in shape));ctx.memory_barrier();ctx.finish()
        array=np.frombuffer(output.read(),dtype=np.float16).reshape(shape[2],shape[1],shape[0],4).transpose(2,1,0,3)
        channels.append(array[...,0].copy())
    np.savez_compressed(ROOT/('08_Data/sun_visibility'+suffix+'.npz'),visibility=np.stack(channels,axis=-1))
    (ROOT/('04_Validation/solar_contract'+suffix+'.json')).write_text(json.dumps({'cache_shape':list(shape),'density_shape':list(data.shape),
          'density_voxel':.033,'step':.02475,'sun_directions':SUNS,'artistic_extinction_multiplier':.14,
          'dynamic_lighting':'Three discrete sun caches, rebake required for other light directions in volume methods.',
          'physical_scattering':False},indent=2))
    print('SOLAR_FIELDS_READY',flush=True)


if __name__=='__main__':
    make_fields()
    solar()
