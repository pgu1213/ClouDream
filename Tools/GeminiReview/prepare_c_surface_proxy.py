"""Sample the already baked paint field on an independent lighting-only guide surface."""

from pathlib import Path
import json
import numpy as np
from scipy import ndimage

ROOT = Path('D:/AI/Codex/CloudC_Refinement_2026-11-11')
PRIOR = Path('D:/AI/Codex/CloudMethodTournament_2026-11-07/08_Data')


def prepare():
    """Remove depth averaging from the lighting control while retaining the true-volume opacity pass."""
    guide = np.load(PRIOR / 'guide.npz')
    meta = json.loads((ROOT / '04_Validation/high_field_contract.json').read_text())
    points = guide['points']
    coordinates = ((points - np.array(meta['minimum'])) / np.array(meta['voxel']) - .5).T
    fields = {}
    for suffix in ['n', 'v']:
        source = np.load(ROOT / '07_Data' / ('nested_' + suffix + '.npy'), mmap_mode='r')
        fields[suffix] = np.stack([ndimage.map_coordinates(source[..., channel].astype(np.float32),
                                                           coordinates, order=1, mode='nearest')
                                   for channel in range(3)], axis=-1)
    fields['n'] /= np.maximum(np.linalg.norm(fields['n'], axis=-1, keepdims=True), 1e-7)
    np.savez_compressed(ROOT / '07_Data/surface_proxy.npz', points=points, triangles=guide['triangles'],
                        normal=fields['n'], visibility=fields['v'])
    print('LIGHTING_ONLY_SURFACE_SAMPLES_READY', len(points))


if __name__ == '__main__':
    prepare()
