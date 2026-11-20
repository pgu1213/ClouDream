"""Verify selected deletions, retained artifacts, and record the actual storage reduction."""
from pathlib import Path
import collections
import gzip
import hashlib
import json
import shutil

ROOT = Path('D:/AI/Codex')
OUT = Path('D:/Dev/ClouDream/Docs/StorageCleanup_2026-11-17')
INVENTORY = Path('D:/Dev/ClouDream/.utmp/storage-cleanup-2026-11-17/inventory_before.json')


def digest(path):
    """Compare final and required data against the pre-deletion content hash."""
    with path.open('rb') as stream:
        return hashlib.file_digest(stream, 'sha256').hexdigest()


def main():
    """Require every unselected original file to remain and every protected content hash to match."""
    plan = json.loads((OUT / 'cleanup_plan.json').read_text(encoding='utf-8'))
    before = json.loads(INVENTORY.read_text(encoding='utf-8'))
    deleted = {f['path'] for f in plan['delete_files']}
    rows = [json.loads(line) for line in (OUT / 'deleted_files.jsonl').read_text(encoding='utf-8-sig').splitlines()]
    assert len(rows) == len(deleted)
    assert sum(row['Bytes'] for row in rows) == plan['delete_bytes']
    remaining_bytes = 0
    for file in before['files']:
        path = ROOT / file['path']
        if file['path'] in deleted:
            assert not path.exists(), path
        else:
            assert path.is_file(), path
            assert path.stat().st_size == file['bytes'], path
            remaining_bytes += path.stat().st_size
    print('All unselected original files retained; checking checkpoint content...', flush=True)
    for index, file in enumerate(plan['protected_files']):
        assert digest(ROOT / file['path']) == file['sha256'], file['path']
        if (index + 1) % 200 == 0:
            print('Protected hashes verified:', index + 1, flush=True)
    assert remaining_bytes == before['total_bytes'] - plan['delete_bytes']
    result = dict(before_bytes=before['total_bytes'], remaining_original_bytes=remaining_bytes,
                  deleted_bytes=plan['delete_bytes'], deleted_files=len(deleted),
                  retained_original_files=len(before['files']) - len(deleted),
                  protected_hashes_verified=len(plan['protected_files']),
                  all_unselected_original_files_present=True,
                  disk_free_before_bytes=plan['disk_free_before'],
                  disk_free_after_bytes=shutil.disk_usage(ROOT).free,
                  project_code_or_assets_modified=False,
                  notes='Storage and content verification only. No new Unity/Blender render or Play test was necessary or performed.')
    (OUT / 'verification.json').write_text(json.dumps(result, indent=2), encoding='utf-8')
    with gzip.open(OUT / 'inventory_before.json.gz', 'wb') as target:
        target.write(INVENTORY.read_bytes())

    labels = {
        'Superseded R1': '최종 R2 이전의 R1 베이크 결과',
        'Intermediate/rejected': 'C 보강 실험의 중간 배열·기각 후보 캐시',
        'Superseded P8/P9': 'P10 이전 Cotton P8/P9 볼륨',
        'Blender automatic': '현재 blend가 남아 있는 자동 백업 blend1',
        'Temporary half-float': 'Unity 임포트를 마친 임시 raw18개',
        'Decoded frame': '원본 영상에서 다시 추출 가능한 프레임 PNG',
        'Superseded distribution': '최신 하늘 패키지로 대체된 과거 내보내기4개'}
    body = ['# 구름 산출물 저장 공간 정리 — 2026-11-17', '',
            f"`D:/AI/Codex`의 구름 작업 산출물 중 **{len(deleted):,}개 파일 / {plan['delete_bytes'] / 2**30:.2f}GiB ({plan['delete_bytes'] / 10**9:.2f}GB)**를 삭제했다.", '',
            f"원래 산출물 기준 **{before['total_bytes'] / 2**30:.2f} → {remaining_bytes / 2**30:.2f}GiB**, 약{plan['delete_bytes'] / before['total_bytes'] * 100:.1f}% 감소다. 아래 정리 기록 파일의 작은 추가 용량은 별도다.", '',
            '| 삭제 항목 | 확보 용량 |', '|---|---:|']
    for reason, size in plan['reason_bytes'].items():
        for prefix, label in labels.items():
            if reason.startswith(prefix):
                body.append(f'| {label} | {size / 2**30:.3f}GiB |')
                break
    body.extend(['', '## 보존 및 확인', '',
        '- 최신 `CloudContourDetail_2026-11-12` 폴더 전체를 보존했다. 최종 씬 패키지, Blender 메시/LOD, 소스·이동 영상·비교·Gemini 기록을 포함한다.',
        '- `CloudShapeSuite`의 R2 데이터 전체, 최종 Blender 라이브러리·입력 메시·스타일 소스와 재베이크 입력 SDF/guide/grid/thickness를 보존했다. R1 폴더를 통째로 삭제하지 않았다.',
        '- C 최종 R5의 blend와 C_FineOpacity/C_PaintLighting VDB, Cotton 최종 blend와 P10 VDB를 보존했다.',
        '- 모든 보고서·평가 결과·Gemini 동결 패킷·검증 수치·비교 보드·재현 소스를 보존했다. 영상 프레임 캐시를 제외한 기존 렌더 이미지도 보존했다.',
        '- 원본 참고 영상과 프레임 시각 색인·전 프레임 연락시트, 최초 고해상도 Unity 이식 패키지를 보존했다.',
        f"- 보존 대상 **{len(plan['protected_files']):,}개 콘텐츠의 SHA-256이 삭제 전후 동일**하다. 삭제 목록 밖의 기존 **{len(before['files']) - len(deleted):,}개 파일이 모두 존재하고 크기도 동일**하다.",
        '- `D:/Dev/testCloud`, `D:/Dev/ClouDream`의 Unity 코드·에셋·씬은 정리 대상으로 삼지 않았다. 이번 변경은 산출물과 정리 도구/기록이다.',
        '', '## 과거 체크포인트를 다시 실행할 때', '',
        '과거 보고서는 생성 당시의 전체 파일 구성을 기록한다. 이번에 제거한 R1/P8/P9/High/Nested/Lite 후보의 캐시나 임시 raw를 필요로 하는 과거 실험은 보존된 제작·변환 코드로 해당 데이터를 다시 만들어야 한다. 기각 후보의 모든 과거 blend를 즉시 재렌더할 수 있다는 뜻은 아니다. 최종 선택된 Blender 산출물의 필수 상대 경로 VDB는 유지했다.', '',
        '구형 FieldExplore/ProceduralWorld/SkyEnvironment/Fixed 독립 unitypackage는 삭제했다. 실제 Unity 프로젝트와 각 단계 소스·보고서는 남겼으며, 재사용 내보내기는 최신 `CloudSkyEnvironment_Contour.unitypackage`를 사용한다. 최초 단일 이식 비교의 `CloudVolumeTransfer.unitypackage`는 별도로 보존했다.', '',
        '참고 영상의 `02_AllFrames/*.png`는 원본 `01_Source/source.mp4`에서 다시 추출할 수 있다. 프레임 타임스탬프 index와 평가에 제공한 연락시트·패킷은 그대로다.', '',
        '## 감사 기록', '',
        '- `cleanup_plan.json`: 삭제 파일별 정확한 경로·용량·수정 시각·선정 이유와 보존 파일별 해시.',
        '- `deleted_files.jsonl`: 실제 삭제 완료 파일과 UTC 시각.',
        '- `verification.json`: 전체 누락/크기 및 주요 콘텐츠 해시 검사 결과.',
        '- `inventory_before.json.gz`: 정리 전 전체 파일 목록.', '',
        '디스크 여유 공간은 다른 프로세스의 쓰기에도 영향을 받으므로, 확보 용량은 실제 삭제 완료 파일 바이트 합계로 계산했다. 보존 파일의 무결성 검사이며 Unity Play나 Blender 재렌더를 다시 수행한 결과는 아니다.', ''])
    report = '\n'.join(body)
    (OUT / 'REPORT_KO.md').write_text(report, encoding='utf-8')
    published = ROOT / '_StorageCleanup_2026-11-17'
    published.mkdir(exist_ok=True)
    for name in ['cleanup_plan.json', 'deleted_files.jsonl', 'verification.json', 'inventory_before.json.gz', 'REPORT_KO.md']:
        shutil.copy2(OUT / name, published / name)
    affected = sorted({p.split('/')[0] for p in deleted})
    for folder in affected:
        note = '# 저장 공간 정리 기록\n\n2026-11-17 중간 산출물 일부를 정리했습니다. 원래 보고서는 작업 당시 기준입니다.\n\n삭제 내역·보존 범위·재생성 주의사항: [정리 보고서](../_StorageCleanup_2026-11-17/REPORT_KO.md).\n'
        (ROOT / folder / 'STORAGE_CLEANUP_2026-11-17.md').write_text(note, encoding='utf-8')
    after_bytes = sum(path.stat().st_size for path in ROOT.rglob('*') if path.is_file())
    result['actual_root_bytes_after_including_cleanup_records'] = after_bytes
    (OUT / 'verification.json').write_text(json.dumps(result, indent=2), encoding='utf-8')
    shutil.copy2(OUT / 'verification.json', published / 'verification.json')
    print(json.dumps(dict(deleted_files=len(deleted), reclaimed_gib=plan['delete_bytes'] / 2**30,
                         retained_gib=after_bytes / 2**30, protected_hashes_verified=len(plan['protected_files']),
                         report=str(published / 'REPORT_KO.md')), indent=2))


if __name__ == '__main__':
    main()
