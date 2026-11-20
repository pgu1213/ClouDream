"""Validate the exact two accepted discussions and archive a reproducible, source-traceable research report."""

from pathlib import Path
import argparse
import hashlib
import json
import shutil

HERE = Path(__file__).resolve().parent
ROOT = Path('D:/AI/Codex/CloudSceneResearch_2026-11-11')


def digest(path):
    """Hash source bytes in bounded chunks, including the public video/PDF originals."""
    with path.open('rb') as stream:
        return hashlib.file_digest(stream, 'sha256').hexdigest()


def audit_discussion(number, name):
    """Require verified Argon High and complete image delivery from a specifically named run."""
    folder = ROOT / '03_Discussion' / ('Round' + str(number)) / 'runs' / name
    acceptance = json.loads((folder / 'acceptance.json').read_text(encoding='utf-8'))
    audit = json.loads((folder / 'event_audit.json').read_text(encoding='utf-8'))
    review = json.loads((folder / 'review.accepted.json').read_text(encoding='utf-8'))
    if not acceptance['accepted'] or not acceptance['packet_hashes_unchanged'] or not acceptance['model_pin_verified_by_cli_and_runtime'] or not acceptance['image_read_events_verified']:
        raise RuntimeError('Discussion did not pass model/hash acceptance')
    if audit['runtime_model'] != 'gemini-4-argon-high' or review['missing_image_ids'] or len(review['seen_images']) != 13 or len(audit['completed_reads']) != 13:
        raise RuntimeError('Wrong model or missing visual evidence')
    return dict(round=number, run=name, model=audit['runtime_model'], seen_images=len(review['seen_images']),
        accepted=True, verdict=review['verdict'], findings=[item['id'] for item in review['findings']])


def archive(round2_name):
    """Preserve reports, interpretation, exact code and input provenance without changing any game assets."""
    records = [audit_discussion(1, '20261111-143137-996427-visual-review'), audit_discussion(2, round2_name)]
    (ROOT / '03_Discussion/discussion_audit.json').write_text(json.dumps(records, ensure_ascii=False, indent=2), encoding='utf-8')
    for source in HERE.rglob('*'):
        if not source.is_file() or '__pycache__' in source.parts:
            continue
        target = ROOT / '04_Source' / source.relative_to(HERE)
        target.parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(source, target)
    for name in ['REPORT_KO.md', 'DISCUSSION_DECISIONS_KO.md']:
        shutil.copy2(HERE / name, ROOT / name)
    for name in ['RESEARCH_NOTES_KO.md', 'GPT_FOLLOWUP_KO.md']:
        shutil.copy2(HERE / name, ROOT / '02_Analysis' / name)
    inventory = []
    for source in sorted((ROOT / '01_References').rglob('*')):
        if source.is_file():
            inventory.append(dict(path=source.relative_to(ROOT).as_posix(), bytes=source.stat().st_size, sha256=digest(source)))
    (ROOT / 'source_inventory.json').write_text(json.dumps(inventory, ensure_ascii=False, indent=2), encoding='utf-8')
    print('Research archive verified:', records, 'reference files:', len(inventory))


if __name__ == '__main__':
    parser = argparse.ArgumentParser()
    parser.add_argument('--round2-run', required=True)
    args = parser.parse_args()
    archive(args.round2_run)
