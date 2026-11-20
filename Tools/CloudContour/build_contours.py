"""Design view-independent, tiered contour growth and extract closed authoring meshes from source density."""
from pathlib import Path
import json
import numpy as np
from scipy import ndimage

ROOT=Path('D:/AI/Codex/CloudContourDetail_2026-11-12')


def sample(volume, points, minimum, pitch):
    """Match normalized source texture sampling at texel centers."""
    grid=(points-minimum)/pitch-.5
    return ndimage.map_coordinates(volume,grid[:,::-1].T,order=1,mode='constant',cval=0)


def marching_tetra(volume, minimum, pitch, level):
    """Extract a shared-edge closed isosurface, keeping only cubes crossing the requested density level."""
    nz,ny,nx=volume.shape
    corners=np.array([[0,0,0],[1,0,0],[1,1,0],[0,1,0],[0,0,1],[1,0,1],[1,1,1],[0,1,1]],dtype=np.int64)
    lower=np.minimum.reduce([volume[z:z+nz-1,y:y+ny-1,x:x+nx-1] for x,y,z in corners])
    upper=np.maximum.reduce([volume[z:z+nz-1,y:y+ny-1,x:x+nx-1] for x,y,z in corners])
    zz,yy,xx=np.where((lower<level)&(upper>=level))
    base=xx+nx*(yy+ny*zz)
    offsets=corners[:,0]+nx*(corners[:,1]+ny*corners[:,2])
    cube=base[:,None]+offsets[None,:]
    flat=volume.ravel()
    tetrahedra=[[0,5,1,6],[0,1,2,6],[0,2,3,6],[0,3,7,6],[0,7,4,6],[0,4,5,6]]
    triangles=[]
    for tetra in tetrahedra:
        ids=cube[:,tetra]
        cases=((flat[ids]>=level)*np.array([1,2,4,8])).sum(axis=1)
        for case in range(1,15):
            selected=ids[cases==case]
            if not len(selected):
                continue
            inside=[i for i in range(4) if case&(1<<i)]
            outside=[i for i in range(4) if not case&(1<<i)]
            if len(inside)==1 or len(inside)==3:
                lone=inside[0]
                other=outside
                if len(inside)==3:
                    lone=outside[0]
                    other=inside
                edges=[(lone,i) for i in other]
            else:
                a,b=inside
                c,d=outside
                edges=[(a,c),(a,d),(b,c),(a,d),(b,d),(b,c)]
            pairs=np.stack([np.stack([selected[:,a],selected[:,b]],axis=1) for a,b in edges],axis=1)
            triangles.append(pairs.reshape(-1,3,2))
    pairs=np.concatenate(triangles,axis=0)
    pairs.sort(axis=-1)
    edges,inverse=np.unique(pairs.reshape(-1,2),axis=0,return_inverse=True)
    ids=edges.astype(np.int64)
    a,b=ids[:,0],ids[:,1]
    alpha=(level-flat[a])/(flat[b]-flat[a])
    positions=[]
    for index in [a,b]:
        positions.append(np.stack([index%nx,(index//nx)%ny,index//(nx*ny)],axis=1))
    vertices=minimum+(positions[0]+(positions[1]-positions[0])*alpha[:,None]+.5)*pitch
    return vertices.astype(np.float32),inverse.reshape(-1,3).astype(np.int32)


def features_for(volume,minimum,pitch,seed,dense):
    """Attach buried ellipsoids in coherent surface clusters, keeping quiet undersides and valleys."""
    rng=np.random.default_rng(seed)
    smooth=ndimage.gaussian_filter(volume,1.2)
    mask=smooth>=3
    signed=ndimage.distance_transform_edt(~mask,sampling=pitch[::-1])-ndimage.distance_transform_edt(mask,sampling=pitch[::-1])
    signed=ndimage.gaussian_filter(signed,1.2)
    gradients=np.gradient(signed,*pitch[::-1])
    shell=mask&~ndimage.binary_erosion(mask)
    coords=np.argwhere(shell)
    order=rng.permutation(len(coords))
    accepted=[]
    centers=[]
    radii=[]
    area=len(coords)*float(np.prod(pitch)**(2/3))
    limit=int(np.clip(area*3.4,65,270))
    if dense:
        limit=int(limit*1.45)
    for index in order:
        z,y,x=coords[index]
        point=minimum+(np.array([x,y,z])+.5)*pitch
        normal=np.array([gradients[2][z,y,x],gradients[1][z,y,x],gradients[0][z,y,x]])
        length=np.linalg.norm(normal)
        if length<1e-5:
            continue
        normal/=length
        if normal[2]<-.4:
            continue
        cluster=np.sin(point[0]*1.8+np.sin(point[2]*1.2))*np.cos(point[1]*1.6+point[2]*.7)
        if cluster<-.20 and rng.random()<.88:
            continue
        radius=rng.uniform(.40,.65)
        if len(accepted)%3==0:
            radius=rng.uniform(.19,.29)
        if dense:
            radius*=.75
        if centers:
            distance=np.linalg.norm(np.asarray(centers)-point,axis=1)
            if np.any(distance < (np.asarray(radii)+radius)*.73):
                continue
        center=point-normal*radius*.25
        if sample(volume,center[None,:],minimum,pitch)[0]<12:
            continue
        if np.min((center-minimum)/(np.asarray(volume.shape[::-1])*pitch))<.025:
            continue
        reference=np.array([0.,0.,1.])
        if abs(normal[2])>.9:
            reference=np.array([0.,1.,0.])
        tangent=np.cross(reference,normal)
        tangent/=np.linalg.norm(tangent)
        bitangent=np.cross(normal,tangent)
        scale=np.array([radius*rng.uniform(1.05,1.55),radius*rng.uniform(.85,1.2),radius*rng.uniform(.95,1.2)])
        extent=np.sqrt(((np.stack([tangent,bitangent,normal])*scale[:,None])**2).sum(axis=0))*1.15
        maximum=minimum+np.asarray(volume.shape[::-1])*pitch
        if np.any(center-extent<minimum+pitch) or np.any(center+extent>maximum-pitch):
            continue
        accepted.append(dict(center=center.tolist(),basis=np.stack([tangent,bitangent,normal]).tolist(),
            radii=scale.tolist(),phase=float(rng.random()*6.2831853)))
        centers.append(point)
        radii.append(radius)
        if len(accepted)>=limit:
            break
    return accepted


def add_growth(volume,minimum,pitch,features):
    """Merge slightly asymmetric ellipsoids into the parent density, rather than displaying separate surface beads."""
    result=volume.copy()
    for feature in features:
        center=np.asarray(feature['center'])
        basis=np.asarray(feature['basis'])
        radii=np.asarray(feature['radii'])
        radius=radii.max()*1.15
        lo=np.maximum(0,np.floor((center-radius-minimum)/pitch).astype(int))
        hi=np.minimum(np.array(result.shape[::-1]),np.ceil((center+radius-minimum)/pitch).astype(int)+1)
        zz,yy,xx=np.meshgrid(np.arange(lo[2],hi[2]),np.arange(lo[1],hi[1]),np.arange(lo[0],hi[0]),indexing='ij')
        points=minimum+(np.stack([xx,yy,zz],axis=-1)+.5)*pitch-center
        q=(points@basis.T)/radii
        phase=feature['phase']
        uneven=1+.09*np.sin(q[...,0]*4+q[...,2]*2+phase)*np.cos(q[...,1]*3-phase)
        distance=np.linalg.norm(q,axis=-1)*uneven
        weight=np.clip((1-distance)/.24,0,1)
        weight=weight*weight*(3-2*weight)
        puff=36*weight
        sub=result[lo[2]:hi[2],lo[1]:hi[1],lo[0]:hi[0]]
        sub[:]=36*(1-(1-np.clip(sub/36,0,1))*(1-puff/36))
    return result


def main():
    """Prepare two honest same-budget contour candidates for all three source shapes."""
    for source_index,source in enumerate(['S02','M01','L02']):
        path=ROOT/'02_Source'/source
        info=json.loads((path/'source.json').read_text(encoding='utf-8'))
        minimum=np.array(list(info['Minimum'].values()))
        maximum=np.array(list(info['Maximum'].values()))
        dims=np.array([info['Width'],info['Height'],info['Depth']])
        pitch=(maximum-minimum)/dims
        fine=np.fromfile(path/'Fine.f32',dtype=np.float32).reshape(tuple(dims[::-1]))
        mesh_dims=np.maximum(8,np.ceil((maximum-minimum)/((maximum[0]-minimum[0])/160)).astype(int))
        mesh_pitch=(maximum-minimum)/mesh_dims
        zz,yy,xx=np.meshgrid(np.arange(mesh_dims[2]),np.arange(mesh_dims[1]),np.arange(mesh_dims[0]),indexing='ij')
        coordinates=minimum+(np.stack([xx,yy,zz],axis=-1)+.5)*mesh_pitch
        coarse=sample(fine,coordinates.reshape(-1,3),minimum,pitch).reshape(tuple(mesh_dims[::-1])).astype(np.float32)
        for variant,dense in [('Balanced',False),('Dense',True)]:
            features=features_for(fine,minimum,pitch,1184+source_index*71,dense)
            refined=add_growth(coarse,minimum,mesh_pitch,features)
            vertices,faces=marching_tetra(refined,minimum,mesh_pitch,3.0)
            folder=ROOT/'03_Authoring'/variant/source
            folder.mkdir(parents=True,exist_ok=True)
            np.savez_compressed(folder/'surface.npz',vertices=vertices,faces=faces)
            mask=refined>=3
            signed=ndimage.distance_transform_edt(~mask,sampling=mesh_pitch[::-1])-ndimage.distance_transform_edt(mask,sampling=mesh_pitch[::-1])
            signed.astype('<f4').tofile(folder/'initial_sdf.f32')
            meta=dict(source=source,variant=variant,minimum=minimum.tolist(),maximum=maximum.tolist(),
                dimensions=mesh_dims.tolist(),pitch=mesh_pitch.tolist(),features=features,triangles_before=len(faces),
                target_triangles={'S02':2400,'M01':4800,'L02':3200}[source],seed=1184+source_index*71)
            (folder/'recipe.json').write_text(json.dumps(meta,indent=2),encoding='utf-8')
            print(source,variant,'features',len(features),'initial triangles',len(faces),flush=True)


if __name__=='__main__':
    main()
