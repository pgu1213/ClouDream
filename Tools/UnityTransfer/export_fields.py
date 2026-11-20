"""Export Blender's actual volume fields to x-fast linear half-float Unity texture payloads."""

from pathlib import Path
import json
import hashlib
import numpy as np

SOURCE = Path('D:/AI/Codex/CloudShapeSuite_2026-11-11')
ROOT = Path('D:/AI/Codex/CloudUnityTransfer_2026-11-11')


def export_texture(source, target, channels):
    """Keep voxel centers, axes and half-float precision; reorder storage rather than repainting the asset."""
    values = np.load(source, mmap_mode='r')
    shape = values.shape[:3]
    if channels == 1:
        result = np.array(values, dtype=np.float16)
        result[abs(result) <= .0001] = 0
        result = np.ascontiguousarray(result.transpose(2, 1, 0))
    else:
        result = np.zeros(shape + (4,), dtype=np.float16)
        result[..., :values.shape[3]] = values
        if values.shape[3] >= 3:
            mask = np.all(abs(result[..., :3]) <= .0001, axis=-1)
            result[..., :3][mask] = 0
        result[..., 3][abs(result[..., 3]) <= .0001] = 0
        result = np.ascontiguousarray(result.transpose(2, 1, 0, 3))
    result.tofile(target)
    return dict(path=str(target), width=int(shape[0]), height=int(shape[1]), depth=int(shape[2]),
                channels=channels, bytes=target.stat().st_size, sha256=hashlib.sha256(target.read_bytes()).hexdigest())


def export():
    """Export three physical size classes through one identical raw-field contract."""
    for folder in ['01_Reference', '02_Export', '03_Captures', '04_Evaluation', '05_Validation', '06_Source']:
        (ROOT / folder).mkdir(parents=True, exist_ok=True)
    records = []
    for key in ['S02', 'M01', 'L02']:
        base = SOURCE / '07_Data' / key
        fields = SOURCE / '07_Data/R2' / key
        grid = json.loads((base / 'grid.json').read_text())
        style = json.loads((fields / 'fields.json').read_text())
        profile = json.loads((base / 'source.json').read_text())
        folder = ROOT / '02_Export' / key
        folder.mkdir(exist_ok=True)
        textures = []
        for name, channels in [('fine_density', 1), ('proxy_density', 1), ('base_normal', 4),
                               ('base_visibility', 4), ('paint_normal', 4), ('paint_visibility', 4)]:
            record = export_texture(fields / (name + '.npy'), folder / (name + '.raw'), channels)
            record['name'] = name
            textures.append(record)
        views = []
        for view in ['Front', 'Close', 'Side']:
            capture = json.loads((SOURCE / '02_Renders/R2_WORLD' / (key + '_' + view + '_L0.json')).read_text())
            views.append(dict(name=view, cameraCanonical=(np.array(capture['world_camera']) / capture['scale']).tolist(),
                              targetCanonical=capture['canonical_target'], orthoWidthCanonical=capture['ortho_world'] / capture['scale']))
        records.append(dict(id=key, label=profile['label'], worldScale=profile['world_scale'],
                            minimum=grid['minimum'], maximum=grid['maximum'], textures=textures,
                            views=views, sunlight=[dict(x=v[0], y=v[1], z=v[2]) for v in style['sun_directions']], styleSha256=style['style_sha256']))
        print('UNITY_FIELDS_EXPORTED', key, sum(item['bytes'] for item in textures), flush=True)
    manifest = dict(source=str(SOURCE), output=str(ROOT), project='D:/Dev/testCloud',
                    axisContract='Texture xyz = Blender xyz. Unity world=(Blender x, Blender z, Blender y). X-fast little-endian IEEE half.',
                    mode='Real3D density/normal/visibility raymarch; no Blender rendered image used as runtime texture',
                    assets=records)
    (ROOT / '02_Export/manifest.json').write_text(json.dumps(manifest, indent=2))


if __name__ == '__main__':
    export()
