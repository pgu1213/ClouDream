"""Inspect large derived datasets and backup files before selecting cleanup targets."""
import json
from pathlib import Path


def main():
    """Show concise group sizes and filenames using the immutable first inventory."""
    data = json.loads(Path('.utmp/storage-cleanup-2026-11-17/inventory_before.json').read_text(encoding='utf-8'))
    print('SHAPE DATA')
    for path, size in sorted(data['directories'].items()):
        if path.startswith('CloudShapeSuite_2026-11-11/07_Data') and len(path.split('/')) <= 4:
            print(path, round(size / 2**30, 3), 'GiB')
    print('FLAT DATA AND BACKUPS')
    for file in data['files']:
        path = file['path']
        if path.endswith('.blend1') or any(path.startswith(prefix) for prefix in [
            'CloudC_Refinement_2026-11-11/07_Data/', 'CloudCottonBoundary_2026-11-05/07_Volume/']):
            print(path, round(file['bytes'] / 2**20, 1), 'MiB')


if __name__ == '__main__':
    main()
