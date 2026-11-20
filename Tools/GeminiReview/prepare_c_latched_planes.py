"""Paint local illumination frames into3D space using the two generated bitmap footprint masks."""

from pathlib import Path
import json
import numpy as np
from scipy import ndimage,spatial
from prepare_c_bitmap_fields import read_stamp

ROOT=Path('D:/AI/Codex/CloudC_DeferredPaint_2026-11-07')
PRIOR=Path('D:/AI/Codex/CloudMethodTournament_2026-11-07')


def normalize(values):
    """Keep all artist lighting directions finite and normalized."""
    return values/np.maximum(np.linalg.norm(values,axis=-1,keepdims=True),1e-7)


def sample(array,points,lo,hi):
    """Sample broad proxy attributes at fixed anchor positions using voxel-center coordinates."""
    coordinates=((points-lo)/(hi-lo)*np.array(array.shape[:3])-.5).T
    return np.stack([ndimage.map_coordinates(array[...,i],coordinates,order=1,mode='nearest') for i in range(3)],axis=-1)


def generate():
    """Layer brush footprints as coherent local-normal/visibility plateaus instead of averaging signed scalar noise."""
    meta=json.loads((PRIOR/'08_Data/field_contract.json').read_text())
    lo=np.array(meta['minimum']);hi=np.array(meta['maximum']);shape=tuple(meta['shape'])
    data=np.load(PRIOR/'08_Data/mesh_attributes.npz')
    selected=np.arange(len(data['centers']))[::3]
    centers=data['centers'][selected];u=data['u'][selected];v=data['v'][selected];n=data['directions'][selected]
    rng=np.random.default_rng(7217)
    widths=rng.uniform(.28,.52,len(selected));lengths=widths*rng.uniform(1.1,1.65,len(selected))
    rng.choice([-1.,1.],len(selected))
    priority=rng.permutation(len(selected))
    proxy_n=np.load(PRIOR/'08_Data/brush_field_R2.npz')['field'][...,:3].astype(np.float32)
    proxy_v=np.load(PRIOR/'08_Data/sun_visibility_R2.npz')['visibility'].astype(np.float32)
    anchor_n=sample(proxy_n,centers,lo,hi)
    anchor_n=normalize(anchor_n+u*rng.uniform(-.30,.30,(len(selected),1))+v*rng.uniform(-.30,.30,(len(selected),1)))
    anchor_v=sample(proxy_v,centers,lo,hi)
    tree=spatial.cKDTree(centers)
    stamps=[read_stamp(ROOT/'07_Data'/name) for name in ['Brush_DryGouache.png','Brush_SoftScumble.png']]
    normals=[np.empty(shape+(3,),dtype=np.float16) for _ in stamps]
    visibility=[np.empty(shape+(3,),dtype=np.float16) for _ in stamps]
    for start in range(0,shape[2],4):
        end=min(start+4,shape[2])
        axes=[lo[i]+(np.arange(shape[i])+.5)*(hi[i]-lo[i])/shape[i] for i in range(3)]
        x,y,z=np.meshgrid(axes[0],axes[1],axes[2][start:end],indexing='ij')
        query=np.stack([x,y,z],axis=-1)
        _,ids=tree.query(query,k=24,workers=4)
        order=np.argsort(priority[ids],axis=-1)
        ids=np.take_along_axis(ids,order,axis=-1)
        delta=query[...,None,:]-centers[ids]
        du=np.sum(delta*u[ids],axis=-1)/lengths[ids]
        dv=np.sum(delta*v[ids],axis=-1)/widths[ids]
        dn=np.sum(delta*n[ids],axis=-1)/.40
        depth=np.exp(-dn*dn*2)
        for index,stamp in enumerate(stamps):
            coords=np.stack([(.5+dv*.5)*(stamp.shape[0]-1),(.5+du*.5)*(stamp.shape[1]-1)])
            masks=ndimage.map_coordinates(stamp,coords,order=1,mode='constant',cval=0)
            masks=np.minimum(masks**2*depth*.94,.94)
            result_n=proxy_n[:,:,start:end].copy()
            result_v=proxy_v[:,:,start:end].copy()
            for stroke in range(24):
                alpha=masks[...,stroke,None]
                target=ids[...,stroke]
                result_n=result_n*(1-alpha)+anchor_n[target]*alpha
                result_v=result_v*(1-alpha)+anchor_v[target]*alpha
            normals[index][:,:,start:end]=normalize(result_n)
            visibility[index][:,:,start:end]=result_v
    np.savez_compressed(ROOT/'07_Data/latched_fields.npz',dry_normal=normals[0],dry_visibility=visibility[0],
                        soft_normal=normals[1],soft_visibility=visibility[1])
    (ROOT/'04_Validation/latched_field_contract.json').write_text(json.dumps({'anchors':len(selected),'seed':7217,
         'field_voxel':.0495,'stroke_alpha_max':.94,'nearest_supports':24,'local_tilt':.30,
         'method':'Ordered overpainting of actual bitmap masks; local lighting directions and shadow visibility latch to anchor, not scalar additive noise',
         'same_input_anchors_as_R1':True,'fine_density_affected':False},indent=2))
    print('TWO_BITMAP_ORDERED_LIGHTING_FIELDS_READY',flush=True)


if __name__=='__main__':
    generate()
