"""Measure fixed-camera sample instability and assemble auditable comparison boards."""
from pathlib import Path
import json
import subprocess
import numpy as np
from PIL import Image, ImageDraw

ROOT = Path('D:/AI/Codex/CloudMotionDiagnosis_2026-11-12')


def main():
    """Use only identical camera poses for temporal difference metrics; motion images remain qualitative."""
    out = ROOT / '00_Boards'
    out.mkdir(exist_ok=True)
    sequence = json.loads((ROOT / 'sequence_evidence.json').read_text(encoding='utf-8'))
    metrics = dict(method='Consecutive absolute RGB differences on stationary, forced-moving sample path; RGB 0..255. No real movement or warp. Motion sequences are not zero-motion error metrics.', cases={})
    for name in ['Static_Base_Jitter', 'Static_NoGuide_Jitter', 'Static_NoGuide_Fixed']:
        files = sorted((ROOT / '02_Sequences' / name).glob('*.png'))
        frames = np.stack([np.asarray(Image.open(p).convert('RGB'), dtype=np.float32) for p in files])
        diffs = np.abs(np.diff(frames, axis=0))
        region = diffs[:, 320:690, 400:720]
        records = [r for r in sequence['Frames'] if r['Case'] == name]
        metrics['cases'][name] = dict(frames=len(files), mean_rgb_change=float(diffs.mean()),
            slit_roi_mean_change=float(region.mean()), p99_pixel_channel_change=float(np.percentile(diffs,99)),
            fraction_pixels_over_5=float((diffs.max(axis=-1)>5).mean()), generations=sorted({r['Generation'] for r in records}),
            distinct_positions=len({tuple(r['Position'].values()) for r in records}), distinct_rotations=len({tuple(r['Rotation'].values()) for r in records}))
    (ROOT / 'temporal_metrics.json').write_text(json.dumps(metrics, indent=2), encoding='utf-8')
    names = ['UserPose_Still', 'NoGuide_Still', 'Original_1024Steps_NoLod']
    board = Image.new('RGB', (1200, 510), '#17202a')
    draw = ImageDraw.Draw(board)
    for col, name in enumerate(names):
        im = Image.open(ROOT / '01_Captures' / (name+'.png')).convert('RGB')
        draw.text((col*400+8,8),name,fill='white')
        board.paste(im.resize((400,256)), (col*400,32))
        board.paste(im.crop((400,330,720,690)).resize((190,214)), (col*400+100,292))
    board.save(out / 'Static_CauseIsolation.jpg', quality=95)
    board = Image.new('RGB',(1280, 1020),'#17202a')
    draw=ImageDraw.Draw(board)
    names=['Motion_Base_History','Motion_NoGuide_History','Motion_NoGuide_NoHistory','Motion_NoGuide_Fixed']
    for row,name in enumerate(names):
        draw.text((8,row*255+5),name,fill='white')
        for col,index in enumerate([0,5,10,15]):
            im=Image.open(ROOT/'02_Sequences'/name/f'{index:02d}.png').convert('RGB')
            board.paste(im.crop((400,330,720,690)).resize((202,227)), (col*320+58,row*255+25))
    board.save(out/'Motion_Crops.jpg',quality=95)
    video_frames=out/'VideoFrames'
    video_frames.mkdir(exist_ok=True)
    labels=['Motion_Base_History','Motion_NoGuide_History','Motion_NoGuide_Fixed','Motion_NoGuide_FullResolution']
    for index in range(16):
        panel=Image.new('RGB',(1280,680),'#17202a')
        ink=ImageDraw.Draw(panel)
        for quadrant,name in enumerate(labels):
            x=(quadrant%2)*640
            y=(quadrant//2)*340
            ink.text((x+8,y+5),name,fill='white')
            im=Image.open(ROOT/'02_Sequences'/name/f'{index:02d}.png').convert('RGB')
            panel.paste(im.crop((300,250,940,820)).resize((640,310)),(x,y+28))
        panel.save(video_frames/f'{index:02d}.png')
    ffmpeg=Path('D:/Dev/ClouDream/.utmp/cloud-media/imageio_ffmpeg/binaries/ffmpeg-win-x86_64-v9.0.2.exe')
    subprocess.run([str(ffmpeg),'-hide_banner','-loglevel','error','-y','-framerate','8','-i',str(video_frames/'%02d.png'),
        '-c:v','libx264','-crf','18','-pix_fmt','yuv420p',str(out/'Motion_AB_8fps.mp4')],check=True)
    print(json.dumps(metrics,indent=2))


if __name__=='__main__':
    main()
