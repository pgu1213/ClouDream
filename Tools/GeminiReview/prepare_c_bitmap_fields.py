"""Use generated brush PNGs as actual object-space 3D pigment footprints, not screen decals."""

from pathlib import Path
import json
import hashlib
import numpy as np
from PIL import Image
from scipy import spatial,ndimage

ROOT=Path('D:/AI/Codex/CloudC_DeferredPaint_2026-11-07')
PRIOR=Path('D:/AI/Codex/CloudMethodTournament_2026-11-07')


def read_stamp(path):
    """Read authored alpha and intensity non-destructively, bandlimiting only the numeric sampling copy."""
    image=np.asarray(Image.open(path).convert('RGBA'),dtype=np.float32)/255
    alpha=image[...,3]
    luminance=image[...,:3].mean(axis=-1)
    field=alpha*(.8+.2*luminance)
    scale=256/max(field.shape)
    field=ndimage.zoom(ndimage.gaussian_filter(field,.7),scale,order=1)
    return field


def generate():
    """Project two raster brush variants through the same fixed3D anchors and anisotropic footprints."""
    data=np.load(PRIOR/'08_Data/mesh_attributes.npz')
    meta=json.loads((PRIOR/'08_Data/field_contract.json').read_text())
    ids=np.arange(len(data['centers']))[::3]
    centers=data['centers'][ids]
    u=data['u'][ids]
    v=data['v'][ids]
    n=data['directions'][ids]
    rng=np.random.default_rng(7217)
    width=rng.uniform(.28,.52,len(ids))
    length=width*rng.uniform(1.1,1.65,len(ids))
    sign=rng.choice(np.array([-1.,1.]),len(ids))
    tree=spatial.cKDTree(centers)
    names=['Brush_DryGouache.png','Brush_SoftScumble.png']
    stamps=[read_stamp(ROOT/'07_Data'/name) for name in names]
    shape=tuple(meta['shape'])
    fields=[np.zeros(shape,dtype=np.float16) for _ in stamps]
    lo=np.array(meta['minimum']);hi=np.array(meta['maximum'])
    for start in range(0,shape[2],6):
        end=min(start+6,shape[2])
        axes=[lo[i]+(np.arange(shape[i])+.5)*(hi[i]-lo[i])/shape[i] for i in range(3)]
        x,y,z=np.meshgrid(axes[0],axes[1],axes[2][start:end],indexing='ij')
        query=np.stack([x,y,z],axis=-1)
        _,nearest=tree.query(query,k=12,workers=4)
        delta=query[...,None,:]-centers[nearest]
        du=np.sum(delta*u[nearest],axis=-1)/length[nearest]
        dv=np.sum(delta*v[nearest],axis=-1)/width[nearest]
        dn=np.sum(delta*n[nearest],axis=-1)/.35
        depth=np.exp(-dn*dn*2)
        for index,stamp in enumerate(stamps):
            coordinates=np.stack([(.5+dv*.5)*(stamp.shape[0]-1),(.5+du*.5)*(stamp.shape[1]-1)])
            coverage=ndimage.map_coordinates(stamp,coordinates,order=1,mode='constant',cval=0)*depth
            weight=coverage**4
            # High coverage retains connected broad marks; overlaps blend without hard nearest-cell boundaries.
            value=(weight*sign[nearest]).sum(axis=-1)/np.maximum(weight.sum(axis=-1),.35)
            fields[index][:,:,start:end]=np.clip(value,-1,1)
    np.savez_compressed(ROOT/'07_Data/bitmap_fields.npz',dry=fields[0],soft=fields[1])
    inputs=[]
    for name in names:
        path=ROOT/'07_Data'/name
        inputs.append({'path':str(path),'sha256':hashlib.sha256(path.read_bytes()).hexdigest(),
                       'size':list(Image.open(path).size),'mode':Image.open(path).mode})
    contract={'inputs':inputs,'anchors':len(ids),'seed':7217,'width_m':[.28,.52],'aspect':[1.1,1.65],
              'normal_support_m':.35,'sampling':'Twelve nearest anchor supports; authored2Dalpha in each3Dtangent frame, smooth overlap, signed pigment',
              'field_shape':shape,'field_voxel':.0495,'range':[-1,1],
              'density_modified':False,'screen_fixed':False,'new_meshes':0,
              'limits':'3D brush field has finite .0495m resolution; generated alpha microfibers are not guaranteed to survive projection/integration.'}
    (ROOT/'04_Validation/bitmap_contract.json').write_text(json.dumps(contract,indent=2),encoding='utf-8')
    print('TWO_BITMAP_DRIVEN_3D_FIELDS_READY',flush=True)


if __name__=='__main__':
    generate()
