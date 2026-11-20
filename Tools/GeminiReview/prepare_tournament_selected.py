"""Submit the reopened selected asset and additional camera/light evidence to subscription Gemini."""

from pathlib import Path
import json
from PIL import Image, ImageDraw, ImageFont
import review

ROOT = Path('D:/AI/Codex/CloudMethodTournament_2026-11-07')


def prepare():
    """Close the missing selected-side evidence without turning orbit samples into a temporal pass."""
    board = Image.new('RGB',(1600,760),'#111b27')
    draw = ImageDraw.Draw(board)
    font = ImageFont.truetype('C:/Windows/Fonts/arial.ttf',20)
    draw.text((16,10),'SELECTED C R1 / eight separate orbit samples / fixed world-space fields',font=font,fill='white')
    for index in range(8):
        path = ROOT/'02_Renders/FinalCandidate'/('C_TrueVolume_Orbit_'+str(index).zfill(2)+'.png')
        image = Image.open(path).convert('RGB')
        image.thumbnail((395,320),Image.Resampling.LANCZOS)
        x = index%4*400
        y = index//4*355+45
        board.paste(image,(x,y))
        draw.text((x+10,y+320),str(index*45)+' degrees',font=font,fill='#c6d9ed')
    board_path = ROOT/'06_Final/Orbit_Contact_Sheet.jpg'
    board.save(board_path,quality=95)
    request = json.loads((ROOT/'03_Evaluation/request_R3.json').read_text(encoding='utf-8'))
    request['revision'] = 'selected-C-R1-native-reopen-and-extra-views'
    request['capture_conditions']['native_validation'] = 'GPT removed all other scenes/objects, saved ONE Cloud_Selected scene withone VOLUME/twolights/camera, no mesh core/cards. Relative VDB62,397,185bytes resolved after reopening. Reopened Front equals submitted valid C R1 Front pixel-for-pixel (mean/max0). Three cache presets and eight separated orbit poses actually rendered; not continuous temporal evaluation.'
    paths = [
        ('Reference-original',ROOT/'01_Reference/Reference_original.png','primary-user-reference'),
        ('lower-emphasis',ROOT/'01_Reference/lower-emphasis.png','primary-reference-crop'),
        ('Selected-Reopened-Front',ROOT/'06_Final/Reopened_Front.png','actual-native-reopened'),
        ('Selected-Close',ROOT/'02_Renders/R1/C_TrueVolume_Close_L0.png','selected-registered-close'),
        ('Selected-Side',ROOT/'02_Renders/FinalCandidate/C_TrueVolume_Side_L0.png','selected-side-not-R3'),
        ('Selected-Sun1',ROOT/'02_Renders/FinalCandidate/C_TrueVolume_Front_L1.png','actual-light-preset1'),
        ('Selected-Sun2',ROOT/'02_Renders/FinalCandidate/C_TrueVolume_Front_L2.png','actual-light-preset2'),
        ('Selected-Orbit8',board_path,'eight-separated-camera-poses'),
    ]
    request['images'] = [{'id':identifier,'path':str(path),'role':role,'view':identifier} for identifier,path,role in paths]
    request['question'] = '''한국어 최종 선별본의 추가 증거 확인. GPT는 앞선 R3의 다섯 실제 방식 및 C대조29장 평가를 읽고 C-control-R1을 상대최선으로 선별했다. B는 붓면2위였지만가시/교차로제외, C R2/R3는블러퇴행이라채택하지않았다. 완성판정은아니다. 실제 최종.blend에는C_R1한개씬/한개진짜볼륨만남겨저장후재개방했고Front는선별PNG와픽셀완전일치. Gemini는시각평가만한다.
8개이미지를실제읽어라. 이전F7의C_R1 Side미제공한계는이번Selected-Side로보충한다. 캐시3태양방향의명암위계와8개분리회전표본에서큰조형/기하단면/격자/볼륨파편실패가있는지, 근접은여전히구슬점묘/붓단차미달인지엄격히확인. 8궤도는연속시간/TAA/무미끄러짐/성능합격을뜻하지않는다. 이전순위를다시발명하지말고한개선별본으로보존할수있는지와남은시각적차이2개를짧게정리. 품질완성/Unity준비라하지말고needs_revision도허용. findings3개이내로집중하고시각과메타데이터근거를구분하라.'''
    path = ROOT/'03_Evaluation/request_selected.json'
    path.write_text(json.dumps(request,ensure_ascii=False,indent=2),encoding='utf-8')
    packet = review.prepare(ROOT/'03_Evaluation',path)
    (ROOT/'03_Evaluation/selected_packet.txt').write_text(str(packet))
    print(packet)


if __name__=='__main__':
    prepare()
