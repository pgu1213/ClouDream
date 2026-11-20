"""Capture settled ordinary Unity Play frames via the pinned MCP session, with freshness evidence."""

from pathlib import Path
import json
import time
from mcp_client import UnityMcp

ROOT = Path('D:/AI/Codex/CloudUnityTransfer_2026-11-11')


def unwrap(value):
    """Require actual successful native Unity MCP results rather than only JSON-RPC delivery."""
    data = value.get('structuredContent')
    if data is None:
        data = json.loads(value['content'][0]['text'])
    if not data.get('success'):
        raise RuntimeError(json.dumps(data, ensure_ascii=False))
    return data['data']['result']


def capture():
    """Change asset/view/sun through MCP and wait for a newer end-of-frame screen capture."""
    client = UnityMcp(instance='testCloud@11e57f70ccad0136')
    records = []
    for identifier in ['S02', 'M01', 'L02']:
        for view, sun in [('Front', 0), ('Close', 0), ('Side', 0), ('Front', 3)]:
            label = 'Unity_' + identifier + '_' + view + '_L' + str(sun)
            code = 'var path = CloudTransferStudy.CloudTransferEditor.RequestCapture(' + ','.join(
                json.dumps(value) for value in [identifier, view]) + ',' + str(sun) + ',' + json.dumps(label) + ');\n'
            code += 'return new { path = path, frame = UnityEngine.Time.frameCount };'
            requested = unwrap(client.call('execute_code', dict(action='execute', code=code)))
            image = Path(requested['path'])
            evidence_file = image.with_suffix('.json')
            deadline = time.monotonic() + 180
            evidence = None
            while time.monotonic() < deadline:
                if image.exists() and evidence_file.exists():
                    try:
                        candidate = json.loads(evidence_file.read_text())
                        if candidate['frame'] > requested['frame'] and candidate['samples'] >= 128:
                            evidence = candidate
                            break
                    except json.JSONDecodeError:
                        pass
                time.sleep(.25)
            if evidence is None:
                raise RuntimeError('Fresh settled game frame timed out: ' + label)
            row = dict(id=identifier, view=view, sun=sun, file=str(image),
                       request_frame=requested['frame'], captured=evidence)
            records.append(row)
            (ROOT / '05_Validation/play_capture_progress.json').write_text(json.dumps(records, indent=2))
            print('ACTUAL_PLAY_CAPTURE', label, 'frames', requested['frame'], evidence['frame'], flush=True)
    (ROOT / '05_Validation/play_capture_batch.json').write_text(json.dumps(records, indent=2))


if __name__ == '__main__':
    capture()
