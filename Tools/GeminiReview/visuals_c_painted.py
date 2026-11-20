"""Build transparent evidence boards and limited-camera GIFs from actual native C renders."""

from pathlib import Path
from PIL import Image,ImageDraw,ImageFont

ROOT=Path('D:/AI/Codex/CloudC_DeferredPaint_2026-11-07')
PRIOR=Path('D:/AI/Codex/CloudMethodTournament_2026-11-07')


def font(size):
    """Use a consistent local evidence font."""
    return ImageFont.truetype('C:/Windows/Fonts/arial.ttf',size)


def fit(path,width,height):
    """Fit full original captures without cropping away artifacts."""
    image=Image.open(path).convert('RGB')
    image.thumbnail((width,height),Image.Resampling.LANCZOS)
    out=Image.new('RGB',(width,height),'#17212e')
    out.paste(image,((width-image.width)//2,(height-image.height)//2))
    return out


def create():
    """Compare the original, failed additive route, and two final lighting-plane refinements."""
    board=Image.new('RGB',(1800,1240),'#111b27')
    draw=ImageDraw.Draw(board)
    draw.text((18,12),'C VOLUME / original + actual bitmap-driven refinements',font=font(29),fill='white')
    items=[('Original C',PRIOR/'02_Renders/R1','C_TrueVolume'),
           ('Additive brush / rejected',ROOT/'02_Renders/R1','C_DryBrush'),
           ('Painted planes / R3',ROOT/'02_Renders/R3','C_PaintedPlanes'),
           ('Painted planes / R4',ROOT/'02_Renders/R4','C_PaintedPlanes')]
    for column,(label,folder,method) in enumerate(items):
        x=column*450
        draw.text((x+10,65),label,font=font(22),fill='#f2d6a6')
        for row,view in enumerate(['Front','Close','Edge']):
            y=105+row*375
            board.paste(fit(folder/(method+'_'+view+'_L0.png'),440,352),(x+5,y))
            draw.text((x+12,y+353),view,font=font(21),fill='#c6d9ed')
    board.save(ROOT/'08_Record/C_Before_After.jpg',quality=95)
    for kind,count,columns in [('Orbit',8,4),('Arc',12,4)]:
        rows=(count+columns-1)//columns
        contact=Image.new('RGB',(columns*400,50+rows*350),'#111b27')
        cd=ImageDraw.Draw(contact)
        cd.text((15,10),kind+' / offline camera samples; not a real-time stability pass',font=font(20),fill='white')
        frames=[]
        for index in range(count):
            path=ROOT/'02_Renders/Motion'/(kind+'_'+str(index).zfill(2)+'.png')
            thumb=fit(path,395,316)
            x=index%columns*400
            y=index//columns*350+48
            contact.paste(thumb,(x,y))
            cd.text((x+8,y+316),str(index+1),font=font(18),fill='#c6d9ed')
            frames.append(fit(path,800,640))
        contact.save(ROOT/'08_Record'/(kind+'_Contact.jpg'),quality=95)
        duration=400
        if kind=='Arc':duration=125
        frames[0].save(ROOT/'06_Final'/(kind+'_Samples.gif'),save_all=True,append_images=frames[1:],duration=duration,loop=0)
    lighting=Image.new('RGB',(1800,520),'#111b27')
    ld=ImageDraw.Draw(lighting)
    for index in range(3):
        folder=ROOT/'02_Renders/Lighting'
        if index==0:folder=ROOT/'02_Renders/R4'
        lighting.paste(fit(folder/('C_PaintedPlanes_Front_L'+str(index)+'.png'),590,472),(index*600+5,40))
        ld.text((index*600+12,8),'Baked sun preset '+str(index),font=font(23),fill='white')
    lighting.save(ROOT/'08_Record/Three_Lights.jpg',quality=95)
    print('C_COMPARISON_AND_MOTION_BOARDS_READY')


if __name__=='__main__':
    create()
