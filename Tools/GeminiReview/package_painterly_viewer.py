"""Create an offline, self-contained interactive review page from the GPU trial's actual data."""

import base64
import json
from pathlib import Path
import zlib
import numpy as np

ROOT = Path('D:/AI/Codex/CloudPainterlyTrial_2026-11-05')
HERE = Path(__file__).resolve().parent


def package():
    """Embed exact texture bytes and the shared renderer without network libraries or external assets."""
    data = np.load(ROOT/'02_Data/runtime_fields.npz')
    records = {}
    for name in data.files:
        array = data[name]
        axes = (2,1,0)
        if array.ndim == 4:
            axes = (2,1,0,3)
        raw = np.ascontiguousarray(array.transpose(axes)).tobytes()
        records[name] = {'shape': list(array.shape), 'dtype': str(array.dtype), 'data': base64.b64encode(zlib.compress(raw,9)).decode()}
    metadata = json.loads((ROOT/'02_Data/runtime.json').read_text())
    fragment = (HERE/'painterly_trial.frag').read_text()
    script = (HERE/'painterly_viewer.js').read_text()
    html = '''<!doctype html><html lang="ko"><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
<title>P11 — 회화적 구름 시범 비교</title>
<style>body{background:#101924;color:#e8edf5;font:15px/1.6 system-ui;margin:0;padding:24px}main{max-width:1360px;margin:auto}h1{font-size:28px;margin:0}p{color:#b9c9db}section{display:grid;grid-template-columns:minmax(400px,960px) 300px;gap:20px}canvas{width:100%;aspect-ratio:1.25;background:#53788d;border-radius:12px}aside{background:#1b2939;padding:20px;border-radius:12px}label{display:block;margin-bottom:12px}input[type=range],select{width:100%}select,button{background:#2e4159;color:#fff;border:1px solid #566a82;padding:9px;border-radius:7px}button{margin:4px 2px;cursor:pointer}.note{font-size:13px}.tag{color:#98d4d7}#status{font-size:12px;overflow-wrap:anywhere}@media(max-width:850px){section{display:block}aside{margin-top:15px}}</style>
<main><div class="tag">P11 / 도입 결정 전 비교 시제품</div><h1>같은 밀도, 다른 빛과 붓터치</h1>
<p>기존 P10에서 가져온 3D 밀도를 사용합니다. 회전·조명·내부 비행으로 비교할 수 있습니다. 원본 에셋은 변경하지 않았습니다.</p>
<section><canvas id="cloud" width="960" height="768"></canvas><aside>
<label>비교 방식<select id="variant"><option value="0">A · 기존 베이크 색상</option><option value="1">B · 점묘 강조 없는 동적 조명</option><option value="2">C · 대표 깊이 한 곳의 붓터치</option><option value="3" selected>D · 깊이 두 구간의 붓터치</option><option value="4">E · 매 샘플 붓터치</option></select></label>
<label>태양 방향 <span id="sunValue"></span><input id="sun" type="range" min="0" max="360" step=".1" value="136.22"></label>
<label>붓터치 강도 <span id="paintValue"></span><input id="paint" type="range" min="0" max=".2" step=".005" value=".12"></label>
<label>회전<input id="angle" type="range" min="0" max="360" step=".1" value="0"></label>
<label>높이<input id="elevation" type="range" min="-60" max="70" step=".1" value="10.204"></label>
<label>확대<input id="zoom" type="range" min="4" max="22" step=".1" value="14.2"></label>
<label>진입·통과 <span id="flightValue"></span><input id="flight" type="range" min="0" max="100" step=".1" value="0"></label>
<label><input id="skip" type="checkbox"> 빈 공간 스킵 (비용 비교용)</label><label><input id="alpha" type="checkbox"> 불투명도만 보기</label>
<button id="orbit">회전 재생/정지</button><button id="fly">통과 재생/정지</button><button id="reset">시점 초기화</button>
<p class="note">A는 조명까지 구워진 색상이라 태양 조절에 반응하지 않습니다. B는 붓터치를 쓰지 않습니다. C·D는 광학 가중 대표 위치를 사용하므로 시점 변화에 따른 얼룩 이동 가능성이 있습니다.</p>
<p class="note">이 페이지는 .0495m로 축소한 밀도를 쓰는 별도 GPU 실험입니다. 원본 .0165m 경계를 유지하는 Blender 파일도 함께 제공됩니다. Unity 이식·게임 성능·다중 구름 합성 검증본은 아닙니다.</p><div id="status">압축된 실제 볼륨 데이터를 여는 중…</div></aside></section></main><script>'''
    html += 'const FIELDS='+json.dumps(records,separators=(',',':'))+';\nconst META='+json.dumps(metadata)+';\nconst FRAGMENT='+json.dumps(fragment)+';\n'+script+'</script></html>'
    path = ROOT/'06_Prototype/PainterlyCloudTrial.html'
    path.write_text(html,encoding='utf-8')
    print(path, path.stat().st_size)


if __name__ == '__main__':
    package()
