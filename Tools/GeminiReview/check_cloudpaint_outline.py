"""Measure selection-outline stability without treating a color mask as exact Blender geometry."""

import json
from pathlib import Path
import numpy as np
from scipy import ndimage
from PIL import Image,ImageDraw,ImageFont

ROOT=Path('D:/AI/Codex/CloudLightingMechanism_2026-11-06')


def check():
    """Compare orange pixels across the fixed-view pre-crossfade slider segment."""
    index=json.loads((ROOT/'07_Video_8_11/index.json').read_text(encoding='utf-8'))
    frames=[f for f in index['frames'] if f['pts_seconds']<=8.58334]
    masks=[]
    records=[]
    for frame in frames:
        image=np.array(Image.open(frame['path']).convert('RGB'))[:,:1180]
        r=image[...,0].astype(float)
        g=image[...,1].astype(float)
        b=image[...,2].astype(float)
        mask=(r>180)&(g>r*.55)&(g<r*.79)&(b<r*.48)
        # Restrict to the selected cloud, excluding the top-right axis gizmo and other UI.
        mask[:260]=False
        masks.append(mask)
    reference=masks[0]
    distance_to_reference=ndimage.distance_transform_edt(~reference)
    for frame,mask in zip(frames,masks):
        union=np.count_nonzero(mask|reference)
        distances=distance_to_reference[mask]
        records.append({'pts_seconds':frame['pts_seconds'],'orange_pixels':int(mask.sum()),
                        'pixel_mask_IoU':float(np.count_nonzero(mask&reference)/max(union,1)),
                        'orange_distance_to_first_p95_pixels':float(np.percentile(distances,95))})
    result={'source_range':[8,8.583333],'frames':len(frames),'roi':[0,260,1180,1080],
            'max_p95_orange_distance_pixels':max(x['orange_distance_to_first_p95_pixels'] for x in records),
            'min_mask_IoU':min(x['pixel_mask_IoU'] for x in records),
            'exact_pixel_invariance':all(np.array_equal(reference,m) for m in masks),
            'caveat':'Thresholded encoded-video orange pixels are not groundtruth geometry. Compression,antialiasing,occlusion and shader color can affect mask. Supports approximate outline stability, not one-pixel exact invariance.',
            'frames_evidence':records}
    (ROOT/'05_Validation/outline_stability.json').write_text(json.dumps(result,indent=2))
    selected=[frames[0],frames[len(frames)//2],frames[-1]]
    board=Image.new('RGB',(1920,640),(19,29,42))
    draw=ImageDraw.Draw(board)
    font=ImageFont.truetype('C:/Windows/Fonts/arial.ttf',22)
    for column,frame in enumerate(selected):
        image=Image.open(frame['path']).crop((180,270,1150,810)).resize((640,356),Image.Resampling.LANCZOS)
        board.paste(image,(column*640,40))
        draw.text((column*640+12,8),f"{frame['pts_seconds']:.4f}s / fixed view",font=font,fill='white')
    draw.text((12,425),'Orange support contour stays approximately stable while visible detail changes.',font=font,fill='white')
    draw.text((12,470),'This supports geometry/appearance separation; it does not identify planes or VDB.',font=font,fill=(170,205,224))
    draw.text((12,515),f"Color-mask exact invariance: {result['exact_pixel_invariance']} | max p95 pixel-distance: {result['max_p95_orange_distance_pixels']:.2f}",font=font,fill=(170,205,224))
    board.save(ROOT/'07_Video_8_11/Outline_vs_Appearance.png')
    print(json.dumps({key:result[key] for key in ['frames','max_p95_orange_distance_pixels','min_mask_IoU','exact_pixel_invariance']}))


if __name__=='__main__':
    check()
