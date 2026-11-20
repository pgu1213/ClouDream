"""Record bounded generalization checks instead of claiming arbitrary-mesh quality guarantees."""

from pathlib import Path
import json
import hashlib
import numpy as np
from PIL import Image
from cloud_suite_config import ROOT, hash_for

IDS = ['S01', 'S02', 'S03', 'M01', 'M02', 'M03', 'L01', 'L02', 'L03', 'T01', 'C00']


def numeric(revision='R1'):
    """Validate finite fresh caches, shared style, absence of art overrides and uncropped density support."""
    rows = []
    for key in IDS:
        source = ROOT / '07_Data' / key
        folder = source
        if revision != 'R1':
            folder = ROOT / '07_Data' / revision / key
        if not (folder / 'fields.json').exists():
            continue
        fields = json.loads((folder / 'fields.json').read_text())
        assert fields['style_sha256'] == hash_for(revision)
        assert not fields['overrides']
        digest = hashlib.sha256((source / 'guide.npz').read_bytes()).hexdigest()
        assert digest == fields['source_sha256']
        density = np.load(folder / 'fine_density.npy', mmap_mode='r')
        edges = [density[0], density[-1], density[:, 0], density[:, -1], density[:, :, 0], density[:, :, -1]]
        border_max = max(float(edge.max()) for edge in edges)
        finite = bool(np.isfinite(density).all())
        del density
        for name in ['base_normal', 'base_visibility', 'paint_normal', 'paint_visibility']:
            values = np.load(folder / (name + '.npy'), mmap_mode='r')
            finite = finite and bool(np.isfinite(values).all())
        assert finite
        row = dict(id=key, style_sha256=fields['style_sha256'], overrides={}, fresh_source_sha256=digest,
                   density_border_max=border_max, finite=finite,
                   large_strokes=fields['large_count'], small_strokes=fields['small_count'],
                   thickness=json.loads((source / 'thickness.json').read_text()))
        rows.append(row)
    assert len(set(row['style_sha256'] for row in rows)) == 1
    assert len(set(row['fresh_source_sha256'] for row in rows)) == len(rows)
    (ROOT / '04_Validation' / (revision + '_numerical_contract.json')).write_text(json.dumps(rows, indent=2))
    print('NUMERICAL_CONTRACT', revision, len(rows), 'max border density', max(row['density_border_max'] for row in rows))


def scale_images():
    """Report full-frame and visible-cloud differences for exact same geometry at three physical sizes."""
    folder = ROOT / '02_Renders/ScaleWorld'
    control = np.asarray(Image.open(folder / 'QM_Front_L0.png'), dtype=np.float32)[..., :3]
    background = control[0, 0]
    foreground = np.max(abs(control - background), axis=-1) > 5
    rows = []
    for key in ['QS', 'QL']:
        values = np.asarray(Image.open(folder / (key + '_Front_L0.png')), dtype=np.float32)[..., :3]
        delta = np.abs(values - control)
        rows.append(dict(id=key, mean_full_rgb=float(delta.mean()), mean_cloud_rgb=float(delta[foreground].mean()),
                         percentile99_cloud=float(np.quantile(delta[foreground], .99)), maximum_rgb=float(delta.max()),
                         unit='8bit channel levels, 0..255',
                         limit='Observed static scale covariance, not bit-exact or guaranteed for all sizes/engine sampling.'))
    (ROOT / '04_Validation/scale_image_comparison.json').write_text(json.dumps(rows, indent=2))
    print(rows)


if __name__ == '__main__':
    import sys
    numeric(sys.argv[1] if len(sys.argv) > 1 else 'R1')
    scale_images()
