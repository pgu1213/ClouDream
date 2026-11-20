"""Collect public first-party game imagery and the official Sky art presentation for visual research."""

from concurrent.futures import ThreadPoolExecutor
from datetime import datetime, timezone, timedelta
import hashlib
import json
from pathlib import Path
import urllib.request

ROOT = Path('D:/AI/Codex/CloudSceneResearch_2026-11-11')
PDF_URL = 'https://media.gdcvault.com/gdcsummer2020/presentations/Tanabe-Yuichiro-Art%20of%20Sky_%20Children%20of%20the%20Light.pdf'


def fetch(url):
    """Read a public document/image without account cookies, authentication or API credentials."""
    request = urllib.request.Request(url, headers={'User-Agent': 'Mozilla/5.0 CloudReferenceResearch'})
    with urllib.request.urlopen(request, timeout=90) as response:
        return response.read(), response.geturl()


def store_game(game, appid):
    """Preserve publisher-supplied Steam screenshot bytes and the exact public source URLs."""
    folder = ROOT / '01_References' / game
    folder.mkdir(parents=True, exist_ok=True)
    endpoint = 'https://store.steampowered.com/api/appdetails?appids=' + str(appid) + '&l=english'
    payload, resolved = fetch(endpoint)
    source = json.loads(payload)[str(appid)]['data']
    (folder / 'store_metadata.json').write_bytes(payload)
    records = []
    for index, screenshot in enumerate(source.get('screenshots', [])[:10]):
        image_url = screenshot['path_full']
        image, final = fetch(image_url)
        path = folder / ('Screenshot_' + str(index + 1).zfill(2) + '.jpg')
        path.write_bytes(image)
        records.append(dict(id=game + '-' + str(index + 1).zfill(2), path=str(path), url=image_url,
            resolved_url=final, sha256=hashlib.sha256(image).hexdigest(),
            provenance='Developer/publisher supplied public Steam store screenshot. Capture pipeline not independently verified.'))
    return dict(game=game, title=source['name'], appid=appid,
        page='https://store.steampowered.com/app/' + str(appid) + '/?l=english',
        public_metadata=endpoint, images=records)


def presentation():
    """Keep the primary artist's slides; concept illustrations will not be mislabeled as runtime proof."""
    folder = ROOT / '01_References/Sky_ArtOfSky_GDC2020'
    folder.mkdir(parents=True, exist_ok=True)
    content, final = fetch(PDF_URL)
    path = folder / 'Tanabe_ArtOfSky_2020.pdf'
    path.write_bytes(content)
    return dict(path=str(path), url=PDF_URL, resolved_url=final, sha256=hashlib.sha256(content).hexdigest(),
        author='Yuichiro Tanabe, Lead Artist, thatgamecompany',
        note='Primary art direction presentation. Separate concept art, palette studies and in-game images on inspection.')


if __name__ == '__main__':
    ROOT.mkdir(parents=True, exist_ok=True)
    with ThreadPoolExecutor(max_workers=3) as executor:
        work = [executor.submit(store_game, 'Sky', 2325290), executor.submit(store_game, 'LostSkies', 1931180), executor.submit(presentation)]
        results = [task.result() for task in work]
    manifest = dict(collected_kst=datetime.now(timezone(timedelta(hours=9))).isoformat(), sources=results)
    (ROOT / 'sources.json').write_text(json.dumps(manifest, ensure_ascii=False, indent=2), encoding='utf-8')
    print([(item.get('game', 'Sky art slides'), len(item.get('images', []))) for item in results])
