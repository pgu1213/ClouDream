"""Prepare a reduced, softly filtered base and recompute its artistic sunlight visibility."""

from pathlib import Path
import json
import shutil
import numpy as np
from scipy import ndimage
import prepare_tournament_fields as solar
from prepare_candidate_fields import sample

ROOT=Path('D:/AI/Codex/CloudCandidateRefinement_2026-11-07')
PRIOR=Path('D:/AI/Codex/CloudMethodTournament_2026-11-07')


def prepare():
    """Keep the softened optical experiment separate from the preserved native-density control."""
    density=np.load(PRIOR/'08_Data/density2.npz')['density'].astype(np.float32)
    density=ndimage.gaussian_filter(density,sigma=.8)
    np.savez_compressed(ROOT/'07_Data/smooth_density.npz',density=density.astype(np.float16))
    folder=ROOT/'07_Data/SolarRebake'
    (folder/'08_Data').mkdir(parents=True,exist_ok=True)
    (folder/'04_Validation').mkdir(exist_ok=True)
    np.savez_compressed(folder/'08_Data/density2.npz',density=density.astype(np.float16))
    shutil.copy2(PRIOR/'08_Data/density2.json',folder/'08_Data/density2.json')
    shutil.copy2(PRIOR/'08_Data/field_contract.json',folder/'08_Data/field_contract.json')
    solar.ROOT=folder
    solar.solar()
    visibility=np.load(folder/'08_Data/sun_visibility.npz')['visibility'].astype(np.float32)
    metadata=json.loads((PRIOR/'08_Data/field_contract.json').read_text())
    lo=np.array(metadata['minimum']);hi=np.array(metadata['maximum'])
    dabs=np.load(ROOT/'07_Data/projected_dabs_R2.npz')
    positions=np.load(ROOT/'07_Data/conformal_fields_R2.npz')['positions']
    anchors=dabs['anchors'][dabs['ids']]
    shadow=sample(visibility,anchors,lo,hi)*.8+sample(visibility,(anchors+positions)*.5,lo,hi)*.2
    np.savez_compressed(ROOT/'07_Data/soft_dab_visibility.npz',visibility=shadow.astype(np.float32))
    print('SOFT_BASE_AND_MATCHING_SUN_CACHE_READY',flush=True)


if __name__=='__main__':
    prepare()
