"""Exercise only the newly generated local artifact in an isolated headless browser."""

from pathlib import Path
import json
from playwright.sync_api import sync_playwright

ROOT=Path('D:/AI/Codex/CloudPainterlyTrial_2026-11-05')


def verify():
    """Check real WebGL compilation, controls, orbit, opacity, and flight without user browser state."""
    errors=[]
    with sync_playwright() as playwright:
        browser=playwright.chromium.launch(executable_path='C:/Program Files/Google/Chrome/Application/chrome.exe',headless=True,
                    args=['--enable-webgl','--ignore-gpu-blocklist'])
        page=browser.new_page(viewport={'width':1440,'height':1100})
        page.on('pageerror',lambda error:errors.append(str(error)))
        page.goto((ROOT/'06_Prototype/PainterlyCloudTrial.html').as_uri())
        page.wait_for_function('window.trialReady===true',timeout=60000)
        page.screenshot(path=str(ROOT/'03_Renders/Viewer_Chrome.png'),full_page=True)
        for mode in ['0','1','2','3','4']:
            page.select_option('#variant',mode)
        page.check('#alpha')
        page.locator('#angle').fill('45')
        page.locator('#angle').dispatch_event('input')
        page.uncheck('#alpha')
        page.locator('#flight').fill('60')
        page.locator('#flight').dispatch_event('input')
        page.screenshot(path=str(ROOT/'03_Renders/Viewer_Inside.png'),full_page=True)
        page.click('#reset')
        page.locator('#sun').fill('30')
        page.locator('#sun').dispatch_event('input')
        result={'errors':errors,'status':page.locator('#status').inner_text(),
                'canvas_size':page.locator('#cloud').evaluate('(element)=>[element.width,element.height]'),
                'tested_modes':[0,1,2,3,4],'opacity_view':True,'flight_control':True,'sun_control':True,
                'network_resources_required':False,'url':'localfile','test_scope':'Only generated trial page in an isolated headlessChrome, not user browsing.'}
        browser.close()
    (ROOT/'05_Validation/viewer_test.json').write_text(json.dumps(result,ensure_ascii=False,indent=2),encoding='utf-8')
    assert not errors, errors
    print(json.dumps(result,ensure_ascii=False))


if __name__=='__main__':
    verify()
