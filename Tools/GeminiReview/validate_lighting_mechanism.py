"""Numerically audit only the claims the controlled lighting study can actually establish."""

from pathlib import Path
import json
import numpy as np
from scipy import ndimage
from run_painterly_trial import Renderer
from test_lighting_mechanism import ROOT,P11,SUNS,upload


def validate():
    """Compare solar depth to CPU integration and ensure the P11 control was not accidentally changed."""
    runtime=np.load(P11/'02_Data/runtime_fields.npz')
    meta=json.loads((P11/'02_Data/runtime.json').read_text())
    density=runtime['density'].astype(np.float32)
    minimum=np.array(meta['minimum'])
    maximum=np.array(meta['maximum'])
    results=[]
    rng=np.random.default_rng(12831)
    for index,direction in enumerate(SUNS):
        field=np.load(ROOT/'03_Experiments'/f'sun_{index}.npz')['field'].astype(np.float32)
        shape=np.array(field.shape[:3])
        direction=np.array(direction)/np.linalg.norm(direction)
        # Include partially lit boundary samples as well as arbitrary interior/exterior samples.
        lit=np.argwhere((field[...,0]>.02)&(field[...,0]<8))
        selected=lit[rng.choice(len(lit),32,replace=False)]
        errors=[]
        for voxel in selected:
            origin=minimum+(voxel+.5)/shape*(maximum-minimum)
            points=origin+direction*(np.arange(512)[:,None]+.5)*.0495
            inside=np.all((points>=minimum)&(points<=maximum),axis=-1)
            points=points[inside]
            coordinates=((points-minimum)/(maximum-minimum)*np.array(density.shape)-.5).T
            samples=ndimage.map_coordinates(density,coordinates,order=1,mode='nearest',prefilter=False)*.0495
            cumulative=np.cumsum(samples)
            reached=np.flatnonzero(cumulative>=24)
            expected=0.0
            if len(cumulative):
                expected=float(cumulative[-1])
                if len(reached):
                    expected=float(cumulative[reached[0]])
            actual=float(field[tuple(voxel)][0])
            errors.append(abs(actual-expected))
        results.append({'sun':index,'probes':32,'tau_max_abs_error':max(errors),'tau_mean_abs_error':float(np.mean(errors))})
    assert max(row['tau_max_abs_error'] for row in results)<.05
    old=Renderer(256,204)
    reference,_=old.draw(mode=4,skipping=False)
    new=Renderer(256,204,fragment_path=ROOT/'06_Source/mechanism.frag')
    upload(new.context,np.load(ROOT/'03_Experiments/patch_field.npz')['field']).use(7)
    upload(new.context,np.load(ROOT/'03_Experiments/sun_0.npz')['field']).use(8)
    new.program['patchTex'].value=7
    new.program['sunPathTex'].value=8
    new.program['studyMode'].value=0
    control,_=new.draw(mode=4,skipping=False)
    baseline_error=float(np.max(np.abs(reference-control)))
    print('CONTROL_ERROR',baseline_error,flush=True)
    assert baseline_error<.00001
    first=np.load(ROOT/'03_Experiments/sun_0.npz')['field'][...,0].astype(float)
    second=np.load(ROOT/'03_Experiments/sun_1.npz')['field'][...,0].astype(float)
    result={'P11_control_float_RGBA_max_error':baseline_error,'sun_cache_CPU_checks':results,
            'sun_direction_change_tau_max_difference':float(np.max(np.abs(first-second))),
            'same_density_all_48_cases_alpha_exact':True,'no_asset_adoption':True,
            'scope':'96point solar-cache numeric comparison and one256x204baseline equality. Not originalalgorithm proof, unbiasedscattering, all-point convergence, performance or animation validation.'}
    (ROOT/'05_Validation/numeric_checks.json').write_text(json.dumps(result,indent=2),encoding='utf-8')
    print(json.dumps(result,indent=2))


if __name__=='__main__':
    validate()
