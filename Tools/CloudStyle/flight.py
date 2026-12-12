import sys,os; sys.path.insert(0,os.path.dirname(os.path.abspath(__file__)))
from hill import *
def sea2(rng,y0,y1,step,spread,near=0):
    """cloud sea = a calm sheet + pads standing on it in families (one big, some middle, some small), with gaps between the families: how the bushes of a crown are laid out"""
    L=[];y=y0
    while y<y1:
        st=6.6*(1+max(0,y)*.016);x=-(spread*max(y,0)+14)
        while x<spread*max(y,0)+14:
            L.append((x+rng.uniform(-.2,.2)*st,y+rng.uniform(-.2,.2)*st,-.18+.22*math.sin(x*.13+y*.09),st/6.6*1.22,rng.uniform(0,6.28),2,1,.8)); x+=st
        y+=st*.85
    P=[]
    def put(x,y,s,zs=1.0):
        P.append((x,y,s)); L.append((x,y,-.30*s,s,rng.uniform(-.6,.6)+(3.14 if rng.random()<.5 else 0),1,int(rng.integers(0,3)),zs))
    n=0
    while n<900 and len(L)<300:
        n+=1
        y=y0+5+(y1-y0)*rng.random()**1.25; x=rng.uniform(-1,1)*(spread*max(y,0)+11)
        b=math.sin(x*.10+1.1+.8*math.sin(y*.07))+.8*math.sin(y*.13+x*.04+.4)
        k=1+max(0,y)*.010
        if b<.15 or (near and y<near): continue
        s=rng.uniform(1.25,1.95)*k
        if any(math.hypot((x-a)/1.35,y-c)<(s+q)*2.3 for a,c,q in P): continue
        put(x,y,s,rng.uniform(.95,1.25))
        for _ in range(int(rng.integers(2,5))):
            a=rng.uniform(0,6.28);r=s*rng.uniform(2.6,3.9);q=s*rng.choice((.22,.36,.55)); put(x+math.cos(a)*r*1.35,y+math.sin(a)*r,q,rng.uniform(.8,1.1))
    return L
def world(k):
    rng=np.random.default_rng(12)
    if k=="flight":
        L=sea2(rng,-2,130,6.2,.75,20)
        L+=[(-9,46,-.4,1.75,.12,0,0,1.0),(30,66,-.4,1.9,2.9,0,1,1),(-48,80,-.5,2.2,.5,0,1,1),(12,112,-.5,2.4,3.5,0,2,1),(74,120,-.5,2.4,.2,0,0,1)]
        L+=[(7.6,21,6.1,.80,.15,1,0,1),(-13,24,9.2,.62,-.2,1,1,1),(20,44,15,1.0,.1,1,2,1),(-30,56,19,1.2,-.1,1,0,1),(16.5,24,10.2,.26,.4,1,1,1),(1.2,18,5.2,.17,.9,1,2,1),(44,80,27,1.4,.0,1,1,1)]
        C=dict(pos=(0,-6,5.2),tan=.6,shift=0,pitch=-5)
    if k=="high":
        L=sea2(rng,-6,130,6.2,.85)
        L+=[(4,30,-.5,1.35,.12,0,1,1.0),(34,60,-.5,1.9,2.9,0,2,1),(-30,58,-.5,1.9,.5,0,0,1),(66,110,-.5,2.4,.2,0,0,1),(-9,14,4.5,.7,.4,1,0,1),(14,16,6.5,.6,-.3,1,2,1),(-22,40,9,.9,.2,1,2,1)]
        C=dict(pos=(0,-10,15.5),tan=.6,shift=0,pitch=-24)
    if k=="raft": L=[(0,0,0,1,0,1,0,1)];C=dict(pos=(0,-30,.8),tan=.18,shift=0,pitch=0)
    if k=="tower": L=[(0,0,0,1,0,0,0,1)];C=dict(pos=(0,-30,3.6),tan=.24,shift=0,pitch=0)
    if k=="turret": L=[(0,0,0,1,0,0,1,1)];C=dict(pos=(0,-30,3.0),tan=.22,shift=0,pitch=0)
    if k=="seas": L=world("flight")[0];C=dict(pos=(0,-6,5.6),tan=.45,shift=-.18,pitch=-10)
    return L,C
if __name__=="__main__":
    kinds=A[2].split(",")
    for k in kinds:
        L,C=world(k)
        C["yaw"]=float(A[3]) if len(A)>3 else 0
        for t in th:
            solo=k in("raft","tower","turret")
            W,H=(1200,900) if solo else (1920,1080)
            c=render(t,C,L,W,H,2,dict(fogd=1e6) if solo else dict(fogd=120.,foga=.80))
            save(c,f"{out}_{k}_{t}.png")
            if solo: np.save(f"{out}_{k}_{t}_a.npy",c[::-1])
