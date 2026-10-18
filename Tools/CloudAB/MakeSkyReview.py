"""Create a local same-scenario native/ArtSky comparison without external dependencies."""

import argparse
from pathlib import Path
import shutil


def main():
    """Copy only the three existing captures and generate an offline comparison page."""
    parser = argparse.ArgumentParser()
    parser.add_argument("project", type=Path)
    parser.add_argument("output", type=Path)
    args = parser.parse_args()
    output = args.output
    output.mkdir(parents=True, exist_ok=True)
    root = args.project / "Docs/Validation/CloudSurface"
    for variant, folder in (("native", "Play-SkyBudget"), ("own", "Play-OwnSky")):
        for scene in ("Day", "Sunset", "Night"):
            shutil.copyfile(root / folder / f"{scene}.png", output / f"{variant}-{scene}.png")
    (output / "Sky.html").write_text("""<!doctype html>
<html lang="ko"><meta charset="utf-8"><title>ClouDream 하늘 비교</title>
<style>body{background:#151a23;color:#edf1f9;font:16px system-ui;margin:24px}
button,select,a{font:inherit;color:inherit}select,button{background:#29354a;padding:6px}
.pair{display:grid;grid-template-columns:1fr 1fr;gap:12px}img{width:100%}p{max-width:1000px;line-height:1.6}
@media(max-width:800px){.pair{grid-template-columns:1fr}}</style>
<h1>네이티브 하늘 / 기존 ArtSky 전체 배경</h1>
<p>같은 Play 검사 시나리오의 최종 화면입니다. 구름 설정은 외형 유지 75% / 볼륨 50%입니다.
환경 조명은 양쪽 모두 네이티브 공급자를 사용하고 .5초 갱신 예산을 적용합니다.
시간대/배경의 색감 선택을 위한 비교이며, 움직임 안정성이나 IBL 반사 일치의 합격 검사가 아닙니다.</p>
<label>시간대 <select id="scene"><option>Day</option><option>Sunset</option><option>Night</option></select></label>
<button id="swap">좌우 교환</button>
<div class="pair"><section><h2 id="leftTitle"></h2><img id="left"></section>
<section><h2 id="rightTitle"></h2><img id="right"></section></div>
<p><a href="Review.html">표면/볼륨 Orbit 동기 비교로 이동</a></p>
<script>
let swapped=false;
function update(){const modes=swapped?['own','native']:['native','own'];
 ['left','right'].forEach((side,i)=>{document.getElementById(side).src=modes[i]+'-'+document.getElementById('scene').value+'.png';
 document.getElementById(side+'Title').textContent=modes[i]==='own'?'ArtSky 전체 배경':'네이티브 하늘 + 기존 ArtSky 혼합';});}
document.getElementById('scene').onchange=update;document.getElementById('swap').onclick=()=>{swapped=!swapped;update();};update();
</script></html>""", encoding="utf-8")
    print(output / "Sky.html")


if __name__ == "__main__":
    main()
