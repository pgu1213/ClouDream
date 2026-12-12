import sys,os; sys.path.insert(0,os.path.dirname(os.path.abspath(__file__)))
from render import *
A=sys.argv[sys.argv.index("--")+1:]; out=A[0]; th=A[1].split(","); ss=2
def sea(rng,y0,y1,step,spread,zt=0.,xc=0.):
    L=[];y=y0
    while y<y1:
        st=step*(1+max(0,y)*.016)
        x=-(spread*y+9)
        while x<spread*y+9:
            xx,yy=x+rng.uniform(-.35,.35)*st,y+rng.uniform(-.35,.35)*st
            bank=math.sin(xx*.11+1.3)+math.sin(yy*.13+xx*.05)+.7*math.sin(xx*.23-yy*.17+2)
            calm=bank<-.2
            s=st/4.4*(rng.uniform(.95,1.1) if calm else rng.uniform(.95,1.3))
            L.append((xx,yy,zt-.75*s+(0 if calm else .42*bank*s*.6),s,rng.uniform(0,6.28),2,1 if calm else (0 if rng.random()<.5 else 2),.62 if calm else 1.05))
            x+=st
        y+=st*.82
    return L
def scene():
    rng=np.random.default_rng(3); L=sea(rng,22,125,5.0,.64,zt=-4.2)
    L+=[(3.5,58,-5.5,2.55,.12,0,0,1.05),(-34,78,-5.5,2.6,.5,0,1,1),(47,84,-5.5,2.2,2.6,0,2,1),(20,120,-5.5,2.9,3.6,0,1,1),(-80,130,-5.5,3.2,.2,0,2,1)]
    L+=[(-21,46,16.5,1.25,.12,1,0,1),(26,48,13.5,1.05,.25,1,1,1),(-46,80,28,1.7,-.1,1,2,1),(21,86,36,1.6,.2,1,2,.9),(60,95,32,2.0,.1,1,0,1),(17.5,40,15.6,.40,.4,1,1,1),(-12,40,15.6,.33,.9,1,2,1)]
    return L
CAM=dict(pos=(0,0,3.0),tan=.6,shift=.10,pitch=0)
def load(p):
    im=bpy.data.images.load(p); im.colorspace_settings.name="Non-Color"; im.alpha_mode="CHANNEL_PACKED"
    w,h=im.size; a=np.array(im.pixels[:],np.float32).reshape(h,w,4).copy(); bpy.data.images.remove(im); return a
if __name__=="__main__":
    L=scene();print("N",len(L))
    for t in th:
        t0=time.time();c=render(t,CAM,L,1920,1080,ss,dict(fogd=230.,foga=.80))
        save(c,f"{out}_sky_{t}.png")
        f=load(os.path.join(HERE,"_build","tree",f"hill_{t}.png")); c[...,:3]=c[...,:3]*(1-f[...,3:])+f[...,:3]*f[...,3:]
        save(c,f"{out}_{t}.png");print("DONE",t,round(time.time()-t0,1),flush=True)
