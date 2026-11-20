"""Archive cause-isolation materials without modifying production Unity assets."""
from pathlib import Path
import hashlib
import json
import shutil

WORK = Path('D:/Dev/ClouDream')
UNITY = Path('D:/Dev/testCloud')
ROOT = Path('D:/AI/Codex/CloudMotionDiagnosis_2026-11-12')


def digest(path):
    """Identify exact source and screenshot bytes for reproducible comparisons."""
    return hashlib.sha256(path.read_bytes()).hexdigest()


def main():
    """Keep original kernels separate from diagnostic variants and explicitly record restoration limits."""
    shutil.copy2(WORK / 'Docs/CloudMotionDiagnosis-2026-11-12.md', ROOT / 'REPORT_KO.md')
    source = ROOT / '05_Source'
    source.mkdir(exist_ok=True)
    originals = {
        'CloudProcedural.compute': UNITY / 'Assets/CloudProceduralWorld/Shaders/CloudProcedural.compute',
        'CloudProceduralRenderer.cs': UNITY / 'Assets/CloudProceduralWorld/CloudProceduralRenderer.cs',
        'CloudProceduralDisplay.shader': UNITY / 'Assets/CloudProceduralWorld/Shaders/CloudProceduralDisplay.shader',
    }
    initial = {'CloudProcedural.compute':'12894000092609ddc8c637a16555b71673b37a834102575de4071c8e51af9623',
        'CloudProceduralRenderer.cs':'1f0a1dca0601eb55f137013814df45b54d691a5bfbb0e34d8e4d5db5f85115a6'}
    audit = {'project':str(UNITY),'production_sources':{},'diagnostic_sources':{},'png_sequences':{}}
    for name,path in originals.items():
        target = source / 'Original' / name
        target.parent.mkdir(exist_ok=True)
        shutil.copy2(path,target)
        record = dict(path=str(path),sha256=digest(path))
        if name in initial:
            record['matches_start_of_investigation'] = digest(path) == initial[name]
            if not record['matches_start_of_investigation']:
                raise ValueError('Production code changed during diagnosis: '+name)
        audit['production_sources'][name] = record
    for path in (WORK/'Tools/CloudMotionDiagnosis').iterdir():
        if path.is_file():
            target=source/'Diagnostic'/path.name
            target.parent.mkdir(exist_ok=True)
            shutil.copy2(path,target)
            audit['diagnostic_sources'][path.name]=digest(path)
    for case in sorted((ROOT/'02_Sequences').iterdir()):
        files=sorted(case.glob('*.png'))
        audit['png_sequences'][case.name]=dict(count=len(files),unique_sha256=len({digest(p) for p in files}))
    if audit['png_sequences']['Static_NoGuide_Fixed']['unique_sha256'] != 1:
        raise ValueError('Fixed-sampling images differ at byte level.')
    evidence=json.loads((ROOT/'sequence_evidence.json').read_text(encoding='utf-8'))
    audit['sequence_runtime_restored']=evidence['Restored']
    audit['all_sequence_frames']=len(evidence['Frames'])
    (ROOT/'source_and_capture_audit.json').write_text(json.dumps(audit,indent=2),encoding='utf-8')
    decisions='''# GPT 평가 채택 기록

- F1: 채택. 사용자 균열이 정지32샘플과1024스텝/LOD OFF에서 남는 관측은 같은 포즈의 원본 캡처로 확인했다.
- F2: 채택. NoGuide에서 문제 영역의 사선/쐐기가 사라진다. 단, 전체 화면이 수학적으로 픽셀 동일하다는 표현은 채택하지 않는다. 적분 경로가 달라져 실제 색 차이는 존재한다.
- F3: 채택. 작은 내부 잔균열도 같은 분기 제거에서 사라진다.
- 시간 안정성/성능 합격: 보류. Gemini 정지사진 검토로 통과시키지 않는다. GPT는 별도128프레임과 고정카메라 차이 측정으로 샘플링 변동을 입증했으나 모든 실제 이동 안정성과 비용을 보장하지 않는다.
- 영구 수정: 이번에는 없음. 원인 조사 범위에서 원본을 복구하고 독립 진단 변형만 보존했다.
'''
    (ROOT/'03_Gemini/implementation_decisions.md').write_text(decisions,encoding='utf-8')
    print(json.dumps(dict(report=str(ROOT/'REPORT_KO.md'),frames=audit['all_sequence_frames'],
        original_hashes_match=True,fixed_png_unique_hashes=audit['png_sequences']['Static_NoGuide_Fixed']['unique_sha256']),indent=2))


if __name__=='__main__':
    main()
