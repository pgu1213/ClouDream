"""Audit actual mesh budgets, screen silhouettes, and the normal-Play shape comparison."""
from pathlib import Path
import json
import struct
import statistics
import numpy as np
from PIL import Image, ImageDraw

ROOT=Path('D:/AI/Codex/CloudContourDetail_2026-11-12')


def triangle_mask(vertices,faces,axes,minimum,maximum):
    """Rasterize low-poly silhouettes at a fixed source-space projection, without comparing shaded colors."""
    projected=vertices@axes.T
    corners=np.array([[x,y,z] for x in [minimum[0],maximum[0]] for y in [minimum[1],maximum[1]] for z in [minimum[2],maximum[2]]])@axes.T
    lower=corners.min(0)
    upper=corners.max(0)
    q=(projected-lower)/(upper-lower)*360+12
    image=Image.new('L',(384,384),0)
    draw=ImageDraw.Draw(image)
    for face in faces:
        draw.polygon([tuple(v) for v in q[face]],fill=255)
    return np.asarray(image)>0


def main():
    """Keep shape-retention metrics separate from visual similarity and frame-time claims."""
    out=ROOT/'00_Boards'
    out.mkdir(exist_ok=True)
    summary={'meshes':[],'gpu':[]}
    axes=[np.array([[1,0,0],[0,0,1]]),np.array([[0,1,0],[0,0,1]]),
        np.array([[1,0,0],[0,1,0]]),np.array([[.7071068,.7071068,0],[-.408248,.408248,.816497]])]
    for variant in ['Balanced','Dense']:
        for source in ['S02','M01','L02']:
            folder=ROOT/'03_Authoring'/variant/source
            recipe=json.loads((folder/'recipe.json').read_text())
            records=json.loads((folder/'mesh_metrics.json').read_text())
            meshes=[np.load(folder/f'LOD{lod}.npz') for lod in range(3)]
            values=[]
            for projection in axes:
                masks=[triangle_mask(m['vertices'],m['faces'],projection,recipe['minimum'],recipe['maximum']) for m in meshes]
                values.append([float(np.logical_and(masks[0],m).sum()/np.logical_or(masks[0],m).sum()) for m in masks])
            exported=[]
            for lod in range(3):
                path=ROOT/'04_Blender/Models'/variant/f'{source}_LOD{lod}.glb'
                raw=path.read_bytes()
                length,kind=struct.unpack_from('<II',raw,12)
                gltf=json.loads(raw[20:20+length])
                exported.append(dict(lod=lod,nodes=len(gltf.get('nodes',[])),
                    triangles=sum(gltf['accessors'][p['indices']]['count']//3 for m in gltf['meshes'] for p in m['primitives'])))
            summary['meshes'].append(dict(variant=variant,source=source,features=len(recipe['features']),
                lods=records[:3],sampled_surface_error=records[3],
                silhouette_iou_against_lod0=np.asarray(values).T.tolist(),exported=exported))
    proof=json.loads((ROOT/'Study/proof.json').read_text())
    for cost in proof['Costs']:
        summary['gpu'].append(dict(set=cost['Set'],pose=cost['Pose'],nodes=cost['Nodes'],
            samples=len(cost['TraceGpuMs']),mean_ms=statistics.mean(cost['TraceGpuMs']),p95_ms=float(np.percentile(cost['TraceGpuMs'],95))))
    summary['nonfinite_total']=sum(r['NonFinite'] for r in proof['Images'])
    (ROOT/'analysis.json').write_text(json.dumps(summary,indent=2))
    board=Image.new('RGB',(1500,1242),'#17202a')
    ink=ImageDraw.Draw(board)
    for row,set_name in enumerate(['Before','Balanced','Dense']):
        for source in range(3):
            path=ROOT/'Study/01_Captures'/f'{set_name}_Source{source}_View0.png'
            image=Image.open(path).convert('RGB').crop((200,80,1080,760)).resize((500,386))
            board.paste(image,(source*500,row*414+28))
            ink.text((source*500+10,row*414+8),f'{set_name} / '+['S','M','L'][source],fill='white')
    board.save(out/'Contour_Candidates.jpg',quality=95)
    env=Image.new('RGB',(1280,1690),'#17202a')
    ink=ImageDraw.Draw(env)
    for row,set_name in enumerate(['Before','Balanced']):
        image=Image.open(ROOT/'Study/01_Captures'/f'{set_name}_Environment.png').convert('RGB').resize((1280,820))
        env.paste(image,(0,row*845+25))
        ink.text((10,row*845+6),set_name+' / same procedural sky',fill='white')
    env.save(out/'Environment_Before_After.jpg',quality=95)
    print(json.dumps(dict(nonfinite=summary['nonfinite_total'],gpu=summary['gpu'],
        selected_lod0=[(m['source'],m['lods'][0]['triangles'])for m in summary['meshes'] if m['variant']=='Balanced']),indent=2))


if __name__=='__main__':
    main()
