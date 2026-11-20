"""Compare fixed-camera noise and matched-motion residuals against a converged, finer-step reference."""
from pathlib import Path
import hashlib
import json
import statistics
import subprocess
import numpy as np
from PIL import Image, ImageDraw

ROOT=Path('D:/AI/Codex/CloudMotionFix_2026-11-12')
RUN=ROOT/'Verified'


def frames(label):
    """Read matching RGB display-space captures in their explicit sequence order."""
    return np.stack([np.asarray(Image.open(p).convert('RGB'),dtype=np.float32)
        for p in sorted((RUN/'02_Sequences'/label).glob('*.png'))])


def main():
    """Measure temporal residual changes separately from intended camera motion, without calling the reference physical ground truth."""
    proof=json.loads((RUN/'proof.json').read_text(encoding='utf-8'))
    out=ROOT/'00_Boards'
    out.mkdir(exist_ok=True)
    metrics=dict(method='RGB 0..255 display-space. Motion residual = test minus converged reference at exactly the same physical pose; residual temporal variation excludes intended reference motion. Reference is a numerical comparison, not physical ground truth.',
        static={},motion={},gpu=[])
    for label in ['Static_Legacy_Jitter','Static_Fix_Jitter','Static_Fix_Stable']:
        data=frames(label)
        files=sorted((RUN/'02_Sequences'/label).glob('*.png'))
        records=[r for r in proof['Captures'] if r['Label']==label]
        metrics['static'][label]=dict(mean_rgb_change=float(np.abs(np.diff(data,axis=0)).mean()),
            unique_png_sha256=len({hashlib.sha256(p.read_bytes()).hexdigest() for p in files}),
            distinct_poses=len({str(r['Position'])+str(r['Rotation']) for r in records}),
            generations=sorted({r['Generation'] for r in records}))
    reference=frames('Reference_Fix_Converged')
    names=['Motion_Legacy_55','Motion_Fix_55','Motion_Fix_75','Motion_Fix_100','Motion_Fix_75_NoHistory']
    for name in names:
        data=frames(name)
        error=data-reference
        # Drop the stationary frame0 and the immediate start transition from the temporal residual metric.
        metrics['motion'][name]=dict(mean_absolute_error=float(np.abs(error[1:]).mean()),
            residual_temporal_variation=float(np.abs(np.diff(error[1:],axis=0)).mean()),
            p99_absolute_error=float(np.percentile(np.abs(error[1:]),99)))
        ref_records=[r for r in proof['Captures'] if r['Label']=='Reference_Fix_Converged']
        records=[r for r in proof['Captures'] if r['Label']==name]
        metrics['motion'][name]['matching_reference_poses']=all(a['Position']==b['Position'] and a['Rotation']==b['Rotation'] for a,b in zip(records,ref_records))
    for timing in proof['Timings']:
        row={k:v for k,v in timing.items() if k not in ['TraceGpuMs','CompositeGpuMs']}
        for field,prefix in [('TraceGpuMs','trace'),('CompositeGpuMs','composite')]:
            values=timing[field]
            row[prefix+'_samples']=len(values)
            if values:
                row[prefix+'_mean_ms']=statistics.mean(values)
                row[prefix+'_p95_ms']=float(np.percentile(values,95))
        metrics['gpu'].append(row)
    (ROOT/'metrics.json').write_text(json.dumps(metrics,indent=2),encoding='utf-8')
    labels=['Motion_Legacy_55','Motion_Fix_55','Motion_Fix_75','Reference_Fix_Converged']
    board=Image.new('RGB',(1280,650),'#17202a')
    ink=ImageDraw.Draw(board)
    for col,label in enumerate(labels):
        image=Image.open(RUN/'02_Sequences'/label/'15.png').convert('RGB')
        ink.text((col*320+8,8),label,fill='white')
        board.paste(image.resize((320,205)),(col*320,30))
        board.paste(image.crop((380,300,760,720)).resize((320,354)),(col*320,250))
    board.save(out/'Fix_Comparison.jpg',quality=95)
    panel_root=out/'MotionFrames'
    panel_root.mkdir(exist_ok=True)
    for index in range(16):
        panel=Image.new('RGB',(1280,880),'#17202a')
        ink=ImageDraw.Draw(panel)
        for quadrant,label in enumerate(labels):
            x=(quadrant%2)*640
            y=(quadrant//2)*440
            ink.text((x+8,y+5),label,fill='white')
            image=Image.open(RUN/'02_Sequences'/label/f'{index:02d}.png').convert('RGB')
            panel.paste(image.resize((640,410)),(x,y+27))
        panel.save(panel_root/f'{index:02d}.png')
    ffmpeg=Path('D:/Dev/ClouDream/.utmp/cloud-media/imageio_ffmpeg/binaries/ffmpeg-win-x86_64-v9.0.2.exe')
    subprocess.run([str(ffmpeg),'-hide_banner','-loglevel','error','-y','-framerate','8','-i',str(panel_root/'%02d.png'),
        '-c:v','libx264','-crf','18','-pix_fmt','yuv420p',str(out/'Motion_Comparison_8fps.mp4')],check=True)
    print(json.dumps(metrics,indent=2))


if __name__=='__main__':
    main()
