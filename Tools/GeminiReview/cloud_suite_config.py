"""One geometry-independent painterly style contract for every cloud in the suite."""

from pathlib import Path
import hashlib
import json
import os

ROOT = Path(os.environ.get('CLOUD_SUITE_ROOT', 'D:/AI/Codex/CloudShapeSuite_2026-11-11'))
R5 = Path('D:/AI/Codex/CloudC_Refinement_2026-11-11')
STYLE = dict(canonical_extent=10.0, density_voxel=.020, field_voxel=.030,
             broad_normal_radius=.24, local_normal_radius=.055, broad_normal_mix=.65,
             large_strokes_per_area=3.75, small_strokes_per_area=7.50, seed=7217,
             large_width=[.28, .52], small_width=[.105, .22],
             large_aspect=[1.1, 1.65], small_aspect=[1.35, 2.1],
             large_tilt=.30, small_tilt=.38, large_support=.40, small_support=.20,
             large_strength=.94, small_strength=.72, core_density=36.,
             boundary_fade=.060, cotton_cell=.085, cotton_displacement=.075,
             coarse_displacement=.15, fine_displacement=.012,
             proxy_gain=1.8, fine_highlight_recovery=.16,
             solar_extinction=.14, solar_step=.030,
             scale_policy='Normalize source longest extent to10; world density and emission compensate inverse world scale',
             palette='R5 WarmShoulder, unchanged for all shapes',
             supported_input='Triangulated finite closed oriented meshes; boundary repair explicitly recorded; unresolved thin features flagged')
SUNS = [(-.72, -.05, .69), (.72, -.05, .69), (-.25, -.85, .46),
        (.32, .71, .63)]
STYLE_R2 = dict(STYLE, adaptive_geometry=True, thickness_reference=2.5,
                feature_scale_limits=[.35, 1.0], minimum_brush_width_voxels=3.,
                medium_billow_amplitude=.14, medium_billow_thickness_limit=.075,
                maximum_optical_displacement=.28, shadow_small_stroke_floor=.35)


def style_for(revision='R1'):
    """Select one shared global policy revision, never a per-asset artistic exception."""
    if revision == 'R2':
        return STYLE_R2
    return STYLE


def hash_for(revision='R1'):
    """Identify the exact shared style contract for each controlled global-policy experiment."""
    return hashlib.sha256(json.dumps(style_for(revision), sort_keys=True).encode()).hexdigest()


def style_hash():
    """Bind all assets to exactly the same serialized style configuration."""
    return hashlib.sha256(json.dumps(STYLE, sort_keys=True).encode()).hexdigest()


def prepare():
    """Create the authorized output structure without modifying previous assets."""
    import shutil
    for folder in ['01_Reference', '02_Renders', '03_Evaluation', '04_Validation',
                   '05_Source', '06_Blender', '07_Data', '08_Record']:
        (ROOT / folder).mkdir(parents=True, exist_ok=True)
    for name in ['Reference_original.png', 'upper-emphasis.png', 'lower-emphasis.png']:
        shutil.copy2(R5 / '01_Reference' / name, ROOT / '01_Reference' / name)
    shutil.copy2(R5 / '07_Data/Brush_DryGouache.png', ROOT / '07_Data/Brush_DryGouache.png')
    (ROOT / 'style_contract.json').write_text(json.dumps(dict(style=STYLE, sha256=style_hash(), lights=SUNS), indent=2))
    print(ROOT, style_hash())


if __name__ == '__main__':
    prepare()
