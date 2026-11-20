"""Generate conformal optical-boundary placement and fixed-density painterly fields."""

from pathlib import Path
import json
import numpy as np
from scipy import ndimage,spatial

ROOT=Path('D:/AI/Codex/CloudCandidateRefinement_2026-11-07')
PRIOR=Path('D:/AI/Codex/CloudMethodTournament_2026-11-07')


def normalize(values):
    """Normalize finite artist directions independently of physical surface normals."""
    return values/np.maximum(np.linalg.norm(values,axis=-1,keepdims=True),1e-7)


def sample(array,points,minimum,maximum):
    """Sample actual voxel centers trilinearly, preserving the source voxel-face bounds."""
    shape=np.array(array.shape[:3])
    coordinates=(points-minimum)/(maximum-minimum)*shape-.5
    if array.ndim==3:
        return ndimage.map_coordinates(array,coordinates.T,order=1,mode='nearest')
    return np.stack([ndimage.map_coordinates(array[...,i],coordinates.T,order=1,mode='nearest') for i in range(array.shape[-1])],axis=-1)


def conformal(revision='R1'):
    """Seat all projected vertices on the real density transition and transfer consistent parent lighting."""
    suffix=''
    if revision=='R2':suffix='_R2'
    data=np.load(ROOT/('07_Data/projected_dabs'+suffix+'.npz'))
    fields=np.load(PRIOR/'08_Data/brush_field.npz')['field'].astype(np.float32)
    visibility=np.load(PRIOR/'08_Data/sun_visibility.npz')['visibility'].astype(np.float32)
    metadata=json.loads((PRIOR/'08_Data/field_contract.json').read_text())
    lo=np.array(metadata['minimum']);hi=np.array(metadata['maximum'])
    density=np.load(PRIOR/'08_Data/density2.npz')['density'].astype(np.float32)
    density_meta=json.loads((PRIOR/'08_Data/density2.json').read_text())
    dlo=np.array(density_meta['minimum']);dhi=np.array(density_meta['maximum'])
    positions=data['points'].astype(np.float32)
    normal=data['normals'].astype(np.float32)
    offsets=np.full(len(positions),-.04,dtype=np.float32)
    for distance in np.linspace(-.04,.20,41):
        value=sample(density,positions+normal*distance,dlo,dhi)
        offsets[value>3]=distance
    unresolved=0
    valid=np.ones(len(positions),dtype=np.float32)
    if revision=='R2':
        # Stop at the first optical exit, preventing a corner from jumping across a gap to another puff.
        distances=np.linspace(-.08,.24,65)
        previous=sample(density,positions+normal*distances[0],dlo,dhi)
        active=previous>=3
        offsets=np.full(len(positions),-.08,dtype=np.float32)
        for distance in distances[1:]:
            current=sample(density,positions+normal*distance,dlo,dhi)
            crossing=active & (current<3)
            interpolation=(previous[crossing]-3)/np.maximum(previous[crossing]-current[crossing],1e-6)
            offsets[crossing]=(distance-.005)+interpolation*.005
            active[crossing]=False
            previous=current
        unresolved=int(active.sum())
        offsets[active]=.24
        valid[active]=0
    positions=positions+normal*(offsets[:,None]-.002)
    anchor=data['anchors'][data['ids']]
    query=(positions+anchor)*.5
    parent=sample(fields,query,lo,hi)
    anchor_fields=sample(fields,anchor,lo,hi)
    old=np.load(PRIOR/'08_Data/mesh_attributes.npz')
    source_ids=data['ids']
    share=.30
    if revision=='R2':
        source_ids=data['source_ids'][data['ids']]
        share=.5
    normals=normalize(anchor_fields[:,:3]*(1-share)+old['patch_normals'][source_ids]*share)
    brush=old['patch_value'][source_ids]*.70+parent[:,3]*.30
    shadow=sample(visibility,query,lo,hi)*.2+sample(visibility,anchor,lo,hi)*.8
    guide=np.load(PRIOR/'08_Data/guide.npz')['points']
    base=sample(fields,guide,lo,hi)
    np.savez_compressed(ROOT/('07_Data/conformal_fields'+suffix+'.npz'),positions=positions,normals=normals,brush=brush,
                        visibility=shadow,valid=valid,base_normals=normalize(base[:,:3]),base_brush=base[:,3],
                        base_visibility=sample(visibility,guide,lo,hi))
    (ROOT/('04_Validation/conformal_contract'+suffix+'.json')).write_text(json.dumps({
        'density_position_source_voxel':.033,'density_isovalue':3,'search_m':[-.04,.20] if revision=='R1' else [-.08,.24],
        'placement_relative_to_isosurface':-.002,'offset_min':float(offsets.min()),'offset_max':float(offsets.max()),
        'flat_patch_artist_share':share,'anchor_visibility_share':.8,'corner_query_anchor_share':.5,
        'first_optical_exit':revision=='R2','unresolved_at_outer_search_limit':unresolved,
        'alpha_edge_radius':[.34,.51] if revision=='R1' else [.32,.52],'grazing_fade':[.20,.55],
        'H_opacity_cap':.55 if revision=='R1' else .70,
        'H_opaque_core':False,'boundary_error_limit':'Placement is based on .033m reduced density; original .0165m puff transitions may differ.'},indent=2))
    print('CONFORMAL_OPTICAL_FIELDS_READY',flush=True)


def paint_field():
    """Change style and shadow grouping alone while leaving optical density completely unchanged."""
    source=np.load(PRIOR/'08_Data/brush_field.npz')['field'].astype(np.float32)
    visibility=np.load(PRIOR/'08_Data/sun_visibility.npz')['visibility'].astype(np.float32)
    metadata=json.loads((PRIOR/'08_Data/field_contract.json').read_text())
    data=np.load(PRIOR/'08_Data/mesh_attributes.npz')
    tree=spatial.cKDTree(data['centers'])
    lo=np.array(metadata['minimum']);hi=np.array(metadata['maximum']);shape=source.shape[:3]
    result=np.empty_like(source)
    for start in range(0,shape[2],8):
        end=min(start+8,shape[2])
        axes=[lo[i]+(np.arange(shape[i])+.5)*(hi[i]-lo[i])/shape[i] for i in range(3)]
        x,y,z=np.meshgrid(axes[0],axes[1],axes[2][start:end],indexing='ij')
        q=np.stack([x,y,z],axis=-1)
        _,ids=tree.query(q,k=6,workers=4)
        delta=q[...,None,:]-data['centers'][ids]
        du=np.sum(delta*data['u'][ids],axis=-1)/(data['length'][ids]*1.3)
        dv=np.sum(delta*data['v'][ids],axis=-1)/(data['width'][ids]*1.3)
        dn=np.sum(delta*data['directions'][ids],axis=-1)/.30
        # Sharper elliptical support remains finite and softly blended; no hard nearest-cell lookup.
        weights=np.exp(-(du*du+dv*dv+dn*dn)*5)
        total=np.maximum(weights.sum(axis=-1),1e-6)
        patch=(data['patch_normals'][ids]*weights[...,None]).sum(axis=-2)/total[...,None]
        value=(data['patch_value'][ids]*weights).sum(axis=-1)/total
        old=source[:,:,start:end]
        confidence=np.minimum(total,1)
        mix=confidence*.4
        result[:,:,start:end,:3]=normalize(old[...,:3]*(1-mix[...,None])+patch*mix[...,None])
        result[:,:,start:end,3]=old[...,3]*.35+value*.65
    for channel in range(3):
        visibility[...,channel]=ndimage.gaussian_filter(visibility[...,channel],sigma=1.2)
    if not np.isfinite(result).all() or not np.isfinite(visibility).all():raise RuntimeError('Invalid style field')
    np.savez_compressed(ROOT/'07_Data/paint_fields.npz',normal=result[...,:3].astype(np.float16),
                        brush=result[...,3].astype(np.float16),visibility=visibility.astype(np.float16))
    (ROOT/'04_Validation/paint_contract.json').write_text(json.dumps({'native_density_change':False,
        'normal_patch_mix_max':.4,'brush_value_patch_mix':.65,'brush_tone_gain':.085,
        'visibility_smoothing_sigma_voxels':1.2,'visibility_smoothing_m':.0594,
        'meaning':'Stylistic grouping of precomputed three-direction shadow field; not new physical scattering or continuous dynamic lighting',
        'kept':'Original full .0165m density and original four-stop linear palette'},indent=2))
    print('FIXED_DENSITY_PAINT_FIELDS_READY',flush=True)


if __name__=='__main__':
    conformal()
    paint_field()
