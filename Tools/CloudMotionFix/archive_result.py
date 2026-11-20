"""Archive the selected default, distinguish measurements from limitations, and audit the reusable package."""
from pathlib import Path
import csv
import hashlib
import json
import shutil
import subprocess
import tarfile
import numpy as np
from PIL import Image, ImageDraw

WORK=Path('D:/Dev/ClouDream')
UNITY=Path('D:/Dev/testCloud')
ROOT=Path('D:/AI/Codex/CloudMotionFix_2026-11-12')


def load(path):
    """Read a recorded UTF-8 evidence file."""
    return json.loads(Path(path).read_text(encoding='utf-8-sig'))


def write(path,value):
    """Keep derived evidence explicit and human-readable."""
    Path(path).parent.mkdir(exist_ok=True,parents=True)
    Path(path).write_text(json.dumps(value,ensure_ascii=False,indent=2),encoding='utf-8')


def digest(path):
    """Identify the actual bytes delivered to the user."""
    with Path(path).open('rb') as stream:
        return hashlib.file_digest(stream,'sha256').hexdigest()


def final_board():
    """Present the actual selected default beside the same-scale original and the finer numerical reference."""
    items=[('BEFORE / .55',ROOT/'Verified/02_Sequences/Motion_Legacy_55/15.png'),
        ('AFTER / .55 / selected default',ROOT/'Default/02_Sequences/Motion_Fix_55_NoHistory/15.png'),
        ('NUMERICAL REFERENCE / 1.0',ROOT/'Verified/02_Sequences/Reference_Fix_Converged/15.png')]
    board=Image.new('RGB',(1200,665),'#17202a')
    ink=ImageDraw.Draw(board)
    for col,(label,path) in enumerate(items):
        image=Image.open(path).convert('RGB')
        ink.text((col*400+8,8),label,fill='white')
        board.paste(image.resize((400,256)),(col*400,30))
        board.paste(image.crop((400,330,760,690)),(col*400+20,300))
    board.save(ROOT/'00_Boards/Final_Default_Comparison.jpg',quality=95)


def video():
    """Encode the actual final-default cruise, holding sparse captures to their recorded update times."""
    folder=ROOT/'FinalFlight'
    result=load(folder/'02_Validation/traversal_captures.json')
    assert result['Complete'] and result['RestoredInput'] and result['ConsumedKeyUp']
    elapsed=0
    times={}
    for frame in result['Frames']:
        elapsed+=frame['Milliseconds']/1000
        times[frame['Number']]=elapsed
    files=sorted((folder/'04_Flight').glob('frame_*.png'))
    rows=[]
    for path in files:
        capture=load(path.with_suffix('.json'))
        if capture['frame'] in times:
            rows.append((path,times[capture['frame']]))
    lines=['ffconcat version 1.0']
    for index,(path,time) in enumerate(rows):
        duration=.2
        if index+1<len(rows):
            duration=max(.01,rows[index+1][1]-time)
        lines.extend([f"file '{path.as_posix()}'",f'duration {duration:.6f}'])
    lines.append(f"file '{rows[-1][0].as_posix()}'")
    concat=folder/'flight.ffconcat'
    concat.write_text('\n'.join(lines)+'\n',encoding='utf-8')
    ffmpeg=WORK/'.utmp/cloud-media/imageio_ffmpeg/binaries/ffmpeg-win-x86_64-v9.0.2.exe'
    target=folder/'CloudSky18km_Fixed.mp4'
    subprocess.run([str(ffmpeg),'-hide_banner','-loglevel','error','-y','-f','concat','-safe','0','-i',str(concat),
        '-r','30','-c:v','libx264','-crf','20','-pix_fmt','yuv420p','-movflags','+faststart',str(target)],check=True)
    write(folder/'video_evidence.json',dict(captured_frames=len(rows),distance_m=result['Distance'],
        encoded_fps=30,note='Approximately5fps actual screenshots, held to recorded times. Encoding at30fps does not provide30 unique frames/s or prove frame pacing.'))


def package():
    """Verify the package includes runtime bases and all three safe-distance assets, excluding diagnostics and dense originals."""
    path=ROOT/'CloudSkyEnvironment_Fixed.unitypackage'
    paths=[]
    with tarfile.open(path,'r:gz') as archive:
        for entry in archive:
            if entry.name.endswith('/pathname'):
                paths.append(archive.extractfile(entry).read().decode('utf-8'))
    required=['Assets/CloudSkyEnvironment/Scenes/CloudSkyFlight.unity',
        'Assets/CloudSkyEnvironment/Prefabs/CloudSkyEnvironment.prefab',
        'Assets/CloudProceduralWorld/CloudFormationProfile.cs',
        'Assets/CloudProceduralWorld/CloudDistributionFormationProfile.cs',
        'Assets/CloudVolumeField/CloudViewRenderer.cs',
        'Assets/CloudSkyEnvironment/Editor/CloudEmptyDistanceBaker.cs',
        'Assets/CloudSkyEnvironment/Shaders/CloudEmptyDistance.compute']
    for source in ['S02','M01','L02']:
        required.append(f'Assets/CloudSkyEnvironment/Data/Compact/{source}/EmptyDistanceSquared.asset')
    assert all(p in paths for p in required)
    assert not any(p.startswith('Assets/CloudMotionFix/') or p.startswith('Assets/CloudMotionDiagnosis/') or p.startswith('Assets/CloudVolumeTransfer/Data/') for p in paths)
    write(ROOT/'package_audit.json',dict(bytes=path.stat().st_size,sha256=digest(path),assets=len(paths),
        paths=paths,required_present=True,independent_clean_project_import_tested=False))


def archive():
    """Retain source, final measurements, model evidence, and a concrete decision log."""
    paths=['Assets/CloudProceduralWorld/CloudProceduralRenderer.cs',
        'Assets/CloudProceduralWorld/Shaders/CloudProcedural.compute',
        'Assets/CloudVolumeTransfer/CloudTransferAsset.cs',
        'Assets/CloudSkyEnvironment/CloudSkyEnvironmentController.cs',
        'Assets/CloudSkyEnvironment/Editor/CloudEmptyDistanceBaker.cs',
        'Assets/CloudSkyEnvironment/Shaders/CloudEmptyDistance.compute']
    sources={}
    for relative in paths:
        source=UNITY/relative
        target=ROOT/'05_Source/Production'/relative
        target.parent.mkdir(exist_ok=True,parents=True)
        shutil.copy2(source,target)
        sources[relative]=digest(source)
    for source in (WORK/'Tools/CloudMotionFix').iterdir():
        if source.is_file():
            target=ROOT/'05_Source/Verification'/source.name
            target.parent.mkdir(exist_ok=True,parents=True)
            shutil.copy2(source,target)
    write(ROOT/'source_hashes.json',sources)
    board=ROOT/'00_Boards'
    board.mkdir(exist_ok=True)
    final_board()
    metric=load(ROOT/'metrics.json')
    test=np.stack([np.asarray(Image.open(f).convert('RGB'),dtype=np.float32) for f in sorted((ROOT/'Default/02_Sequences/Motion_Fix_55_NoHistory').glob('*.png'))])
    reference=np.stack([np.asarray(Image.open(f).convert('RGB'),dtype=np.float32) for f in sorted((ROOT/'Verified/02_Sequences/Reference_Fix_Converged').glob('*.png'))])
    error=test-reference
    metric['selected_default']=dict(mean_absolute_error=float(np.abs(error[1:]).mean()),
        residual_temporal_variation=float(np.abs(np.diff(error[1:],axis=0)).mean()),
        timing_raw_file='Default/proof.json')
    write(ROOT/'metrics.json',metric)
    rows=list(csv.DictReader((ROOT/'distance_check.csv').open()))
    valid=[r for r in rows if float(r['safeDistance'])>=0]
    travel=[r for r in valid if float(r['safeDistance'])>1 and float(r['actualTravel'])>1]
    violations=[r for r in travel if max(float(r['rawBefore']),float(r['rawAfter']))>1e-6]
    write(ROOT/'distance_check_summary.json',dict(candidates=len(rows),inside_workset=len(valid),
        intervals_over_1m=len(travel),violations=len(violations),max_travel_m=max(float(r['actualTravel']) for r in travel)))
    assert not violations
    regression=[load(p) for p in (ROOT/'Regression/02_Validation').glob('*.json')]
    assert len(regression)==14 and not any(r['NonFinite'] or r['GPUError'] for r in regression)
    write(ROOT/'regression_summary.json',dict(views=len(regression),nonfinite=0,gpu_readback_errors=0,
        empty=[r for r in regression if r['Label']=='Sky_Empty']))
    package()
    video()
    decisions='''# GPT 결정 기록

- 평균 밀도 캐시로 빈 공간을 판정하는 분기는 제거했다. 브릭 점유 합집합과 정확한 거리변환, 왜곡 상한, 공간 경계 제한을 채택했다.
- 최초 보수적 구현의25ms 비용은 채택하지 않았다. 빠른 경계 배제와 소스 복셀 예산을 적용하고 실제 기본값 비용을 다시 측정했다.
- Gemini 두 평가의 균열 제거·색/주름 보존 관측을 채택했다. 프레임15만으로 이동·GPU 성능을 통과시키지 않았다.
- 낮은 배율의 부드러움·계단감과 얇은 주름 차이는 남는 한계다. 해상도 증가에 따른 비용을 함께 기록했다.
- 별도 resolve, 이전 지터 보정, 이웃 범위 제한은 구현했지만 단일 깊이 이력의 한계가 있어 최종 기본값은 재투영OFF다. ON/OFF 실험에서 OFF가 더 작은 오차를 보였다.
- 고정 샘플링 결과의 소수 잔여 변동과 상주 영역의 작은 광학 차이를 완전 해결로 표현하지 않는다.
- 최종 씬·프리팹·거리 자료·재사용 패키지를 저장했다. 원본 밀도와 구름 레시피는 변경하지 않았다.
'''
    (ROOT/'03_Gemini/implementation_decisions.md').write_text(decisions,encoding='utf-8')
    shutil.copy2(WORK/'Docs/CloudMotionFix-2026-11-12.md',ROOT/'REPORT_KO.md')
    print(json.dumps(dict(report=str(ROOT/'REPORT_KO.md'),package_bytes=(ROOT/'CloudSkyEnvironment_Fixed.unitypackage').stat().st_size,
        distance_violations=len(violations),regression_views=len(regression)),indent=2))


if __name__=='__main__':
    archive()
