"""Inventory only the user-designated cloud-output root without following junctions."""
from pathlib import Path
import collections
import datetime
import json
import os
import shutil
import stat

ROOT = Path('D:/AI/Codex')
OUT = Path('D:/Dev/ClouDream/.utmp/storage-cleanup-2026-11-17')


def main():
    """Record every ordinary file and aggregate sizes before selecting explicit cleanup targets."""
    files = []
    skipped = []
    directories = collections.defaultdict(int)
    extensions = collections.defaultdict(int)
    for current, names, leaves in os.walk(ROOT, followlinks=False):
        retained = []
        for name in names:
            path = Path(current) / name
            if path.lstat().st_file_attributes & stat.FILE_ATTRIBUTE_REPARSE_POINT:
                skipped.append(str(path))
            else:
                retained.append(name)
        names[:] = retained
        for name in leaves:
            path = Path(current) / name
            info = path.lstat()
            if info.st_file_attributes & stat.FILE_ATTRIBUTE_REPARSE_POINT:
                skipped.append(str(path))
                continue
            relative = path.relative_to(ROOT)
            files.append(dict(path=relative.as_posix(), bytes=info.st_size, mtime_ns=info.st_mtime_ns))
            extensions[path.suffix.lower()] += info.st_size
            for ancestor in relative.parents:
                directories[ancestor.as_posix()] += info.st_size
    usage = shutil.disk_usage(ROOT)
    OUT.mkdir(parents=True, exist_ok=True)
    result = dict(root=str(ROOT), time=datetime.datetime.now(datetime.timezone.utc).isoformat(),
                  files=files, directories=dict(directories), skipped_reparse_points=skipped,
                  disk_free_bytes=usage.free, total_bytes=sum(f['bytes'] for f in files))
    (OUT / 'inventory_before.json').write_text(json.dumps(result, ensure_ascii=False, indent=2), encoding='utf-8')
    top = sorted(((p, s) for p, s in directories.items() if len(Path(p).parts) == 1 and p != '.'), key=lambda x: -x[1])
    sub = sorted(((p, s) for p, s in directories.items() if len(Path(p).parts) == 2), key=lambda x: -x[1])
    print(json.dumps(dict(total_gib=result['total_bytes'] / 2**30, files=len(files),
          top=[(p, round(s / 2**30, 3)) for p, s in top],
          largest_subfolders=[(p, round(s / 2**30, 3)) for p, s in sub[:65]],
          largest_files=[(f['path'], round(f['bytes'] / 2**30, 3)) for f in sorted(files, key=lambda f: -f['bytes'])[:30]],
          extensions_gib={k:round(v / 2**30, 3) for k,v in sorted(extensions.items(), key=lambda x: -x[1])[:15]},
          skipped=skipped), ensure_ascii=False, indent=2))


if __name__ == '__main__':
    main()
