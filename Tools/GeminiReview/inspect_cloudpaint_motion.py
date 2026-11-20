"""Inspect every native frame in the user-specified8–11s Cloud Paint interval."""

from pathlib import Path
import sys
import json
import subprocess
import re
import hashlib
import shutil
from PIL import Image,ImageDraw,ImageFont,ImageOps

HERE=Path(__file__).resolve().parent
sys.path.insert(0,str(HERE.parents[1]/'.utmp/cloud-media'))
import imageio_ffmpeg

ROOT=Path('D:/AI/Codex/CloudLightingMechanism_2026-11-06')
SOURCE=Path('D:/AI/Codex/CloudPaint_Rebuild_2026-11-04/01_References/QyhDqCu4ERU')


def extract():
    """Decode all PTS8.000..11.000 inclusive; retain full frames and legible motion/UI evidence."""
    folder=ROOT/'07_Video_8_11'
    frames_folder=folder/'frames'
    frames_folder.mkdir(parents=True,exist_ok=True)
    if list(frames_folder.glob('frame_*.png')):
        raise RuntimeError('Reuse existing extraction; do not overwrite provenance.')
    metadata=json.loads((SOURCE/'metadata.json').read_text(encoding='utf-8'))
    command=[imageio_ffmpeg.get_ffmpeg_exe(),'-hide_banner','-i',str(SOURCE/'source.mp4'),'-an',
             '-vf',r"select=between(t\,8\,11),showinfo",'-fps_mode','passthrough','-compression_level','2',str(frames_folder/'frame_%04d.png')]
    result=subprocess.run(command,capture_output=True,text=True,encoding='utf-8',errors='replace')
    (folder/'decode.log').write_text(result.stderr,encoding='utf-8')
    result.check_returncode()
    times=[float(x) for x in re.findall(r'\bn:\s*\d+\s+pts:.*?\bpts_time:([\d.+-]+)',result.stderr)]
    paths=sorted(frames_folder.glob('frame_*.png'))
    assert len(times)==len(paths)
    frames=[]
    font=ImageFont.truetype('C:/Windows/Fonts/arial.ttf',20)
    for index,(path,seconds) in enumerate(zip(paths,times),1):
        image=Image.open(path)
        frames.append({'interval_frame':index,'pts_seconds':seconds,'path':str(path),'pixel_sha256':hashlib.sha256(image.tobytes()).hexdigest()})
    boards=[]
    for start in range(0,len(frames),20):
        board=Image.new('RGB',(1920,1520),(19,29,42))
        draw=ImageDraw.Draw(board)
        for position,record in enumerate(frames[start:start+20]):
            x=(position%4)*480
            y=(position//4)*304
            image=Image.open(record['path'])
            thumbnail=ImageOps.contain(image.convert('RGB'),(480,270))
            board.paste(thumbnail,(x,y+30))
            draw.text((x+5,y+3),f"F{record['interval_frame']:03d} | {record['pts_seconds']:.4f}s",font=font,fill='white')
        path=folder/f'allframes_{start//20:02d}.png'
        board.save(path)
        boards.append({'path':str(path),'frames':[r['interval_frame'] for r in frames[start:start+20]]})
    for seconds in [8,8.5,9,9.5,10,10.5,11]:
        record=min(frames,key=lambda item:abs(item['pts_seconds']-seconds))
        shutil.copyfile(record['path'],folder/f'detail_{seconds:.1f}.png')
    attachment=Path('C:/Users/pgu51/AppData/Local/Temp/codex-clipboard-9b83eea0-72c0-4e78-a63f-b61b2de88d35.png')
    shutil.copyfile(attachment,ROOT/'01_Reference/Orange_outline_user.png')
    image=Image.open(attachment)
    image.crop((65,170,340,320)).resize((825,450),Image.Resampling.NEAREST).save(ROOT/'01_Reference/Orange_inner_hole.png')
    index={'video_id':'QyhDqCu4ERU','metadata':metadata,'range':[8,11],'native_frames':len(frames),
           'first_pts':times[0],'last_pts':times[-1],'boards':boards,'frames':frames,
           'scope':'Allnativeframes in3s interval represented onboards;7selected native frames supplied separately. No claim of allnativeframes individually read at fullresolution.'}
    (folder/'index.json').write_text(json.dumps(index,ensure_ascii=False,indent=2),encoding='utf-8')
    print('DECODED',len(frames),times[0],times[-1],len(boards))


if __name__=='__main__':
    extract()
