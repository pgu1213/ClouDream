"""Record controlled camera paths for visual assessment without temporal accumulation."""

import json
from pathlib import Path
import numpy as np
from PIL import Image, ImageDraw
from run_painterly_trial import Renderer, save_image, ROOT


def capture_motion():
    """Capture72orbit and72entry/exit frames for base, guarded depth correction, and per-step paint."""
    renderer=Renderer(512,410)
    folder=ROOT/'03_Renders/Motion'
    folder.mkdir(exist_ok=True)
    records=[]
    for path in ['Orbit','Flight']:
        frames=[]
        for number in range(72):
            phase=number/71
            if path=='Orbit':
                angle=(phase-.5)*np.pi*.9
                renderer.set_camera(direction=(np.sin(angle),-np.cos(angle),.18))
            else:
                y=-18+phase*30
                renderer.set_camera(position=(.2,y,4.2),target=(.2,y+8,4.3),perspective=True)
            sheet=Image.new('RGB',(1536,450),(19,29,42))
            draw=ImageDraw.Draw(sheet)
            alphas=[]
            for column,mode in enumerate([1,3,4]):
                color,counters=renderer.draw(mode,False)
                assert np.isfinite(color).all()
                image=save_image('Motion/'+path+'_'+str(mode)+'_'+f'{number:03d}',color)
                sheet.paste(image,(column*512,40))
                draw.text((column*512+10,10),['B / Base','D / Guarded depth paint','E / Per-step paint'][column]+f' | {path} F{number+1:02d}/72',fill='white')
                alphas.append(color[...,3])
            difference=max(float(np.max(np.abs(a-alphas[0]))) for a in alphas)
            records.append({'path':path,'frame':number,'phase':phase,'alpha_max_mode_difference':difference})
            sheet.save(folder/(path+'_'+f'{number:03d}'+'.png'))
            frames.append(sheet)
        frames[0].save(ROOT/'03_Renders'/('Compare_'+path+'.gif'),save_all=True,append_images=frames[1:],duration=80,loop=0,optimize=False)
        # Contiguous representative frames near contour overlap or entry provide auditable comparisons.
        selected=[32,33,34,35]
        if path=='Flight':
            selected=[34,35,36,37]
        board=Image.new('RGB',(1536,450*4),(19,29,42))
        for row,index in enumerate(selected):
            board.paste(frames[index],(0,row*450))
        board.save(ROOT/'03_Renders'/('Temporal_'+path+'.png'))
    renderer.set_camera()
    a,_=renderer.draw(4,False)
    b,_=renderer.draw(4,False)
    result={'frames':144,'modes_per_frame':[1,3,4],'resolution_per_mode':[512,410],'no_TAA_no_history':True,
            'mode_alpha_max_difference':max(r['alpha_max_mode_difference'] for r in records),
            'stationary_repeat_max_difference':float(np.max(np.abs(a-b))),
            'scope':'Two fixed single-cloud paths, not all camera speeds, multiple-cloud overlap or game stability certification.',
            'frames_evidence':records}
    (ROOT/'05_Validation/motion.json').write_text(json.dumps(result,indent=2),encoding='utf-8')
    print('MOTION_DONE',result['mode_alpha_max_difference'],result['stationary_repeat_max_difference'])


if __name__=='__main__':
    capture_motion()
