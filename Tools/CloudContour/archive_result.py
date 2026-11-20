"""Deliver selected contour geometry, comparisons, measured evidence, and an audited package."""
from pathlib import Path
import hashlib
import json
import shutil
import statistics
import subprocess
import tarfile
from PIL import Image, ImageDraw

WORK = Path('D:/Dev/ClouDream')
UNITY = Path('D:/Dev/testCloud')
ROOT = Path('D:/AI/Codex/CloudContourDetail_2026-11-12')


def load(path):
    """Read measured evidence without retaining an entire flight log in console output."""
    return json.loads(Path(path).read_text(encoding='utf-8-sig'))


def write(path, value):
    """Store derived evidence separately from the original measurements."""
    path = Path(path)
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(json.dumps(value, ensure_ascii=False, indent=2), encoding='utf-8')


def digest(path):
    """Identify the exact delivered bytes."""
    with Path(path).open('rb') as stream:
        return hashlib.file_digest(stream, 'sha256').hexdigest()


def comparisons():
    """Compare matching ordinary Play frames with unchanged image aspect ratios."""
    out = ROOT / '00_Boards'
    out.mkdir(exist_ok=True)
    board = Image.new('RGB', (1500, 700), '#17202a')
    ink = ImageDraw.Draw(board)
    for row, name in enumerate(['Before', 'SoftBalanced']):
        folder = ROOT / 'Study/01_Captures'
        if name == 'SoftBalanced':
            folder = ROOT / 'SoftStudy/01_Captures'
        for source, label in enumerate(['S / 2400 triangles', 'M / 4800 triangles', 'L / 3200 triangles']):
            image = Image.open(folder / f'{name}_Source{source}_View0.png').convert('RGB')
            image.thumbnail((500, 320), Image.Resampling.LANCZOS)
            x = source * 500 + (500 - image.width) // 2
            y = row * 350 + 28
            board.paste(image, (x, y))
            caption = ['S', 'M', 'L'][source]
            if name == 'SoftBalanced':
                caption = label
            ink.text((source * 500 + 12, row * 350 + 8), name + ' / ' + caption, fill='white')
    board.save(out / 'Final_Contour_Comparison.jpg', quality=95)
    board = Image.new('RGB', (1280, 1690), '#17202a')
    ink = ImageDraw.Draw(board)
    for row, name in enumerate(['Before', 'SoftBalanced']):
        folder = ROOT / 'Study/01_Captures'
        if name == 'SoftBalanced':
            folder = ROOT / 'SoftStudy/01_Captures'
        image = Image.open(folder / f'{name}_Environment.png').convert('RGB')
        assert image.size == (1280, 820)
        board.paste(image, (0, row * 845 + 25))
        ink.text((12, row * 845 + 7), name + ' / identical procedural distribution and camera', fill='white')
    board.save(out / 'Final_Environment_Comparison.jpg', quality=95)


def flight_video():
    """Encode sparse actual screenshots to their recorded times, without claiming full-rate footage."""
    folder = ROOT / 'FinalFlight'
    result = load(folder / '02_Validation/traversal_captures.json')
    assert result['Complete'] and result['RestoredInput'] and result['ConsumedKeyUp']
    elapsed = 0
    times = {}
    for frame in result['Frames']:
        elapsed += frame['Milliseconds'] / 1000
        times[frame['Number']] = elapsed
    rows = []
    for path in sorted((folder / '04_Flight').glob('frame_*.png')):
        frame = load(path.with_suffix('.json'))['frame']
        if frame in times:
            rows.append((path, times[frame]))
    lines = ['ffconcat version 1.0']
    for index, (path, instant) in enumerate(rows):
        duration = .2
        if index + 1 < len(rows):
            duration = max(.01, rows[index + 1][1] - instant)
        lines.extend([f"file '{path.as_posix()}'", f'duration {duration:.6f}'])
    lines.append(f"file '{rows[-1][0].as_posix()}'")
    concat = folder / 'flight.ffconcat'
    concat.write_text('\n'.join(lines) + '\n', encoding='utf-8')
    ffmpeg = WORK / '.utmp/cloud-media/imageio_ffmpeg/binaries/ffmpeg-win-x86_64-v9.0.2.exe'
    target = folder / 'CloudContour18km.mp4'
    subprocess.run([str(ffmpeg), '-hide_banner', '-loglevel', 'error', '-y', '-f', 'concat', '-safe', '0', '-i', str(concat),
                    '-r', '30', '-c:v', 'libx264', '-crf', '20', '-pix_fmt', 'yuv420p', '-movflags', '+faststart', str(target)], check=True)
    summary = {key: result[key] for key in ['Complete', 'RestoredInput', 'ConsumedKeyUp', 'Distance', 'Generations', 'CaptureCount']}
    summary['video_note'] = 'Approximately 5 actual screenshots/s encoded at 30fps. Capture I/O is not timing evidence or proof of frame pacing.'
    write(folder / 'summary.json', summary)


def audit_package():
    """Audit selected runtime assets and editable LODs; reject accidental trial dependencies."""
    path = ROOT / 'CloudSkyEnvironment_Contour.unitypackage'
    paths = []
    with tarfile.open(path, 'r:gz') as archive:
        for entry in archive:
            if entry.name.endswith('/pathname'):
                paths.append(archive.extractfile(entry).read().decode('utf-8'))
    required = ['Assets/CloudSkyEnvironment/Scenes/CloudSkyFlight.unity',
                'Assets/CloudSkyEnvironment/Prefabs/CloudSkyEnvironment.prefab',
                'Assets/CloudProceduralWorld/CloudFormationProfile.cs',
                'Assets/CloudProceduralWorld/CloudDistributionFormationProfile.cs',
                'Assets/CloudVolumeField/CloudViewRenderer.cs',
                'Assets/CloudContourDetail/CloudContourSourceDefinition.cs']
    for source in ['S02', 'M01', 'L02']:
        required.append(f'Assets/CloudContourDetail/Data/SoftBalanced/{source}/EmptyDistanceSquared.asset')
        required.append(f'Assets/CloudContourDetail/Meshes/Balanced/{source}_Definition.asset')
        for lod in range(3):
            required.append(f'Assets/CloudContourDetail/Meshes/Balanced/{source}_LOD{lod}.asset')
    missing = [p for p in required if p not in paths]
    assert not missing, missing
    rejected = [p for p in paths if any(s in p for s in ['/Trials/', '/Data/Dense/', '/Data/Balanced/', '/Data/Mild', '/Data/Compact/'])]
    assert not rejected, rejected
    write(ROOT / 'package_audit.json', dict(bytes=path.stat().st_size, sha256=digest(path), assets=len(paths),
          paths=paths, required_present=True, independent_clean_project_import_tested=False))


def main():
    """Assemble only already verified work and distinguish adopted data from rejected experiments."""
    comparisons()
    proof = load(ROOT / 'SoftStudy/proof.json')
    assert proof['Complete'] and not any(image['NonFinite'] for image in proof['Images'])
    costs = [dict(pose=c['Pose'], samples=len(c['TraceGpuMs']), mean_ms=statistics.mean(c['TraceGpuMs'])) for c in proof['Costs']]
    write(ROOT / 'selected_summary.json', dict(variant='SoftBalanced', geometry='Balanced', costs=costs,
          captures=len(proof['Images']), nonfinite=0, mesh_runtime_draw_triangles_added=0,
          safe_space=load(ROOT / '02_Validation/safe_space.json')))
    source_dir = ROOT / '06_Source'
    source_dir.mkdir(exist_ok=True)
    hashes = {}
    for source in (WORK / 'Tools/CloudContour').iterdir():
        if source.is_file():
            shutil.copy2(source, source_dir / source.name)
    for relative in ['Assets/CloudContourDetail/CloudContourSourceDefinition.cs',
                     'Assets/CloudContourDetail/Shaders/CloudContourBake.compute',
                     'Assets/CloudContourDetail/Editor/CloudContourBaker.cs',
                     'Assets/CloudProceduralWorld/CloudProceduralRenderer.cs',
                     'Assets/CloudProceduralWorld/Shaders/CloudProcedural.compute',
                     'Assets/CloudSkyEnvironment/Scenes/CloudSkyFlight.unity',
                     'Assets/CloudSkyEnvironment/Prefabs/CloudSkyEnvironment.prefab']:
        source = UNITY / relative
        target = source_dir / 'Production' / relative
        target.parent.mkdir(exist_ok=True, parents=True)
        shutil.copy2(source, target)
        hashes[relative] = digest(source)
    write(source_dir / 'production_hashes.json', hashes)
    audit_package()
    flight_video()
    shutil.copy2(WORK / 'Docs/CloudContourDetail-2026-11-12.md', ROOT / 'REPORT_KO.md')
    print(json.dumps(dict(report=str(ROOT / 'REPORT_KO.md'), costs=costs, package='passed', video='complete'), indent=2))


if __name__ == '__main__':
    main()
