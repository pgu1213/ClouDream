"""Prepare explicit file-level cleanup of superseded cloud outputs; protect current deliverables."""
from pathlib import Path
import collections
import hashlib
import json
import tarfile

ROOT = Path('D:/AI/Codex')
OUT = Path('D:/Dev/ClouDream/Docs/StorageCleanup_2026-11-17')
INVENTORY = Path('D:/Dev/ClouDream/.utmp/storage-cleanup-2026-11-17/inventory_before.json')
IDS = ['S01', 'S02', 'S03', 'M01', 'M02', 'M03', 'L01', 'L02', 'L03', 'T01', 'C00']


def sha(path):
    """Hash immutable checkpoints before deleting unrelated intermediate data."""
    with path.open('rb') as stream:
        return hashlib.file_digest(stream, 'sha256').hexdigest()


def main():
    """Resolve only explicit outdated files and record protected file hashes before mutations."""
    data = json.loads(INVENTORY.read_text(encoding='utf-8'))
    files = {f['path']: f for f in data['files']}
    selected = {}

    def choose(path, reason):
        """Select an inventoried file, never a folder or an inferred wildcard target."""
        if path not in files:
            raise FileNotFoundError(path)
        selected[path] = dict(files[path], reason=reason,
                              utc_ticks=files[path]['mtime_ns'] // 100 + 621355968000000000)

    shape = 'CloudShapeSuite_2026-11-11/07_Data'
    fields = ['fine_density.npy', 'proxy_density.npy', 'base_normal.npy', 'paint_normal.npy',
              'base_visibility.npy', 'paint_visibility.npy', 'fine.vdb', 'proxy.vdb']
    for key in IDS:
        for name in fields:
            choose(f'{shape}/{key}/{name}', 'Superseded R1 bake; final R2 fields/VDB and original SDF/guide are retained')

    old = 'CloudC_Refinement_2026-11-11/07_Data/'
    for name in ['high_n.npy', 'high_v.npy', 'nested_n.npy', 'nested_v.npy',
                 'C_high.vdb', 'C_nested.vdb', 'C_nested_lite.vdb']:
        choose(old + name, 'Intermediate/rejected trial cache; selected R5 blend and both final VDBs retained')
    for name in ['Cotton_P8.vdb', 'Cotton_P9.vdb']:
        choose('CloudCottonBoundary_2026-11-05/07_Volume/' + name,
               'Superseded P8/P9; selected Cotton_P10.vdb and final blend retained')

    for path in files:
        if path.startswith('CloudUnityTransfer_2026-11-11/02_Export/') and path.endswith('.raw'):
            choose(path, 'Temporary half-float import staging; source R2 arrays and original Unity transfer package retained')
        if path.startswith('CloudVideo_76auVTgiiaw_2026-11-05/02_AllFrames/') and path.endswith('.png'):
            choose(path, 'Decoded frame cache; source video, timestamps, full contact sheets and evaluation packets retained')
        if path.endswith('.blend1') and path[:-1] in files:
            choose(path, 'Blender automatic previous-save backup; corresponding blend retained')
    for path in ['CloudFieldExplore_2026-11-11/CloudFieldExplore.unitypackage',
                 'CloudProceduralWorld_2026-11-11/CloudProceduralWorld.unitypackage',
                 'CloudSkyEnvironment_2026-11-12/CloudSkyEnvironment.unitypackage',
                 'CloudMotionFix_2026-11-12/CloudSkyEnvironment_Fixed.unitypackage']:
        choose(path, 'Superseded distribution/sky export; latest Contour and original full-resolution transfer packages retained; Unity projects untouched')

    # Keep the complete latest checkpoint, all adopted Blender dependencies, and rebake inputs.
    critical = []
    for path in files:
        if path.startswith('CloudContourDetail_2026-11-12/'):
            critical.append(path)
        elif path.startswith('CloudShapeSuite_2026-11-11/07_Data/R2/'):
            critical.append(path)
        elif path.startswith('CloudShapeSuite_2026-11-11/06_Blender/') and not path.endswith('.blend1'):
            critical.append(path)
        elif path.startswith(shape + '/') and Path(path).name in ['sdf.npy', 'guide.npz', 'grid.json', 'source.json', 'thickness.npy', 'thickness.json']:
            critical.append(path)
        elif path in ['CloudC_Refinement_2026-11-11/07_Data/C_FineOpacity.vdb',
                      'CloudC_Refinement_2026-11-11/07_Data/C_PaintLighting.vdb',
                      'CloudC_Refinement_2026-11-11/06_Final/C_PaintedVolume_R5.blend',
                      'CloudCottonBoundary_2026-11-05/07_Volume/Cotton_P10.vdb',
                      'CloudCottonBoundary_2026-11-05/01_Blender/CottonCloud_Final.blend',
                      'CloudUnityTransfer_2026-11-11/CloudVolumeTransfer.unitypackage',
                      'CloudVideo_76auVTgiiaw_2026-11-05/01_Source/source.mp4']:
            critical.append(path)
    assert not set(critical).intersection(selected)
    assert sum(p.endswith('.raw') for p in selected) == 18

    # Verify that the retained import package really contains the three original data sets.
    package_paths = []
    with tarfile.open(ROOT / 'CloudUnityTransfer_2026-11-11/CloudVolumeTransfer.unitypackage', 'r:gz') as package:
        for entry in package:
            if entry.name.endswith('/pathname'):
                package_paths.append(package.extractfile(entry).read().decode('utf-8'))
    for key in ['S02', 'M01', 'L02']:
        assert any(f'/Data/{key}/' in p for p in package_paths), key

    OUT.mkdir(parents=True, exist_ok=True)
    print('Hashing retained checkpoints and source inputs...', flush=True)
    protected = []
    for index, path in enumerate(critical):
        protected.append(dict(path=path, bytes=files[path]['bytes'], sha256=sha(ROOT / path)))
        if (index + 1) % 100 == 0:
            print('Protected files hashed:', index + 1, flush=True)
    reasons = collections.defaultdict(int)
    for file in selected.values():
        reasons[file['reason']] += file['bytes']
    result = dict(root=str(ROOT), before_bytes=data['total_bytes'], before_files=len(files),
                  disk_free_before=data['disk_free_bytes'],
                  delete_files=sorted(selected.values(), key=lambda f: f['path']),
                  delete_bytes=sum(f['bytes'] for f in selected.values()),
                  reason_bytes=dict(reasons), protected_files=protected,
                  original_transfer_package_verified=True)
    (OUT / 'cleanup_plan.json').write_text(json.dumps(result, ensure_ascii=False, indent=2), encoding='utf-8')
    print(json.dumps(dict(delete_files=len(selected), delete_gib=result['delete_bytes'] / 2**30,
          protected_files=len(protected), reasons_gib={k:round(v / 2**30, 3) for k,v in reasons.items()}), indent=2))


if __name__ == '__main__':
    main()
