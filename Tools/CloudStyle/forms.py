"""blender -b --factory-startup --python forms.py   -> _build/*.npz (about 1 min)
Cloud forms of the style study. Hierarchy as the trees have it: formation -> pads (bushes) -> puffs (clusters) -> heads (leaves); calm places and gaps are authored."""
import numpy as np, math, sys, os
HERE=os.path.dirname(os.path.abspath(__file__)); OUT=os.path.join(HERE,"_build"); os.makedirs(OUT,exist_ok=True)
def gblur(a,s):
    r=int(math.ceil(2.6*s)); x=np.arange(-r,r+1); k=np.exp(-x*x/(2*s*s)); k=(k/k.sum()).astype(np.float32)
    for ax in range(3):
        n=a.shape[ax]; pad=[(0,0)]*3; pad[ax]=(r,r); b=np.pad(a,pad,"edge")
        sh=[1,1,1]; N=n+2*r
        fk=np.fft.rfft(k,N+len(k)); sh[ax]=-1
        fb=np.fft.rfft(b,N+len(k),axis=ax)*fk.reshape(sh)
        b=np.fft.irfft(fb,N+len(k),axis=ax).astype(np.float32)
        sl=[slice(None)]*3; sl[ax]=slice(2*r,2*r+n); a=b[tuple(sl)]
    return a
BAND=1.6
def fib(n,rng):
    i=np.arange(n)+.5; z=1-2*i/n; a=math.pi*(1+5**.5)*i+rng.uniform(0,6.28); s=np.sqrt(1-z*z)
    return np.stack([s*np.cos(a),s*np.sin(a),z],1)+rng.normal(0,.10,(n,3))
def kids(parents,allp,rng,ratio,n,push,keep,zmin,up=.35,sep=.80,rest=None):
    """puffs on the open side of their parents, well spaced (no popcorn): the next one keeps `sep` of the sum of radii away"""
    out=[]
    A=np.array(allp); O=np.array(out).reshape(0,4)
    order=np.argsort(-parents[:,3])
    for i in order:
        x,y,z,r=parents[i]; ds=fib(n,rng); rng.shuffle(ds)
        for d in ds:
            d=d+np.array([0,0,up]); d/=np.linalg.norm(d)
            if d[2]<-.30: continue
            q=r*rng.uniform(*ratio)*(1.0+.22*max(d[2],0)); c=np.array([x,y,z])+d*r*rng.uniform(*push)
            if c[2]-q*.25<zmin: continue
            if rest is not None and rest(c)<rng.random()*.9: continue
            if rng.random()>keep: continue
            q*=rng.choice((.72,1.0,1.18),p=(.3,.45,.25))
            dist=np.linalg.norm(A[:,:3]-c,axis=1); o=dist<A[:,3]-q*.45; 
            # parent itself is allowed
            o&=~((np.abs(A[:,:3]-np.array([x,y,z])).sum(1)<1e-6))
            if o.any(): continue
            if len(O) and (np.linalg.norm(O[:,:3]-c,axis=1)<(O[:,3]+q)*sep).any(): continue
            O=np.vstack([O,[*c,q]])
    return O
def formation(seed,roots,zmin,r1=(.34,.56),r2=(.30,.50),heads=.88,scale=1.0):
    rng=np.random.default_rng(seed); P0=np.array(roots,float)
    ph=rng.uniform(0,6.28,6)
    def rest(c):   # low frequency: where the small heads live (about half of the surface), calm elsewhere
        v=math.sin(c[0]*.75+ph[0])+math.sin(c[1]*.8+ph[1])+math.sin(c[2]*.85+ph[2]+c[0]*.3)
        return .5+.42*v
    if heads<.3:
        P1=kids(P0,P0,rng,(.16,.30),10,(.86,.98),.22,zmin,sep=1.4); return np.vstack([P0,P1])*scale
    P1=kids(P0,P0,rng,r1,46,(.80,1.0),.97,zmin,sep=.56)
    P2=kids(P1,np.vstack([P0,P1]),rng,r2,30,(.82,1.02),heads,zmin+.10,up=.45,sep=.58,rest=rest)
    P3=kids(P2,np.vstack([P0,P1,P2]),rng,(.34,.55),16,(.82,1.02),.60,zmin+.2,up=.5,sep=.62,rest=rest)
    P=[P0,P1,P2,P3]
    return np.vstack(P)*scale
TOWERS=[
 # one dominant crown, a lower shoulder on the lee side, a long low foot
 (11,[(-2.6,.1,.9,1.35),(-1.0,.2,1.1,1.75),(.9,-.2,1.1,1.8),(2.7,.2,.95,1.4),(4.2,.1,.6,.95),(-4.0,-.1,.6,.9),(5.3,.1,.35,.55),(-5.0,.1,.35,.5),
      (.0,.9,1.0,1.5),(-1.5,.0,2.5,1.55),(.4,.1,2.8,1.7),(2.4,.2,2.3,1.35),(-1.3,.1,4.0,1.55),(.6,.0,4.2,1.6),(-.7,.0,5.5,1.65),(.9,.1,5.5,1.45),(.1,.0,6.3,1.35),(2.1,.0,4.6,1.0),(-2.4,.1,4.9,.95),(3.6,.0,1.8,.9)]),
 # broad, two crowns
 (23,[(-3.2,.0,.8,1.2),(-1.6,.1,1.1,1.6),(.2,.1,1.1,1.75),(2.0,-.2,1.0,1.55),(3.6,.2,.75,1.1),(4.8,.0,.4,.65),(-4.5,.1,.45,.7),
      (-1.8,.1,2.6,1.4),(-2.3,.2,3.7,1.1),(1.0,.2,2.7,1.6),(.6,.0,4.1,1.5),(1.8,.1,3.9,1.05),(-.4,.6,2.2,1.4)]),
 # slim turret leaning down wind
 (37,[(-2.2,.1,.7,1.1),(-.6,.0,1.0,1.6),(1.1,.1,1.0,1.5),(2.7,-.1,.65,1.0),(3.9,.0,.35,.6),(-3.3,.0,.4,.6),(-.2,.3,2.5,1.6),(.6,.0,3.6,1.45),(.4,.0,5.0,1.5),(1.2,.1,6.3,1.45),(.5,.0,7.3,1.15),(2.0,.1,6.9,.8),(-.9,.1,3.9,.85)]),
]
RAFTS=[
 (41,[(-2.4,.1,.55,1.05),(-.8,-.2,.75,1.35),(.9,.15,.7,1.25),(2.5,-.1,.5,.95),(-3.7,.1,.35,.6),(3.6,.1,.3,.55),(-.4,.5,1.3,.95),(.5,.9,.5,.9),(-1.6,-1.0,.5,.8),(1.6,-.9,.45,.8)]),
 (53,[(-1.4,.0,.6,1.15),(.4,.1,.8,1.4),(1.9,-.1,.5,.95),(-2.7,.1,.4,.7),(3.0,.1,.3,.55),(.1,.7,.6,1.0),(.3,-.7,.6,.9),(.7,.0,1.5,.8)]),
 (67,[(-2.9,.0,.4,.8),(-1.5,.2,.5,1.0),(.0,-.1,.55,1.1),(1.5,.1,.5,.95),(2.8,.0,.35,.7),(3.9,.0,.22,.42),(-4.0,.0,.25,.45),(.4,.8,.4,.75),(-.6,-.8,.4,.75)]),
]
def field(seed,n,R,hump):
    rng=np.random.default_rng(seed); out=[]
    for i in range(n):
        a=i*2.39996+rng.uniform(-.3,.3); r=R*math.sqrt((i+.5)/n); x,y=r*math.cos(a)*1.15,r*math.sin(a)
        h=sum(hh*math.exp(-((x-hx)**2+(y-hy)**2)/(2*s*s)) for hx,hy,hh,s in hump)
        rr=(.72+.48*h)*rng.uniform(.80,1.2); out.append((x,y,-.55+h*1.0,rr))
    return out
SHOALS=[
 (71,field(1,26,3.6,[(-1.0,.4,1.15,1.25),(2.2,-.8,.7,.9)])),
 (83,[(x,y,-2.55+.10*math.sin(x*.9+y*.5)+.08*math.sin(y*1.1-x*.4),2.5) for x in np.arange(-4.5,4.6,.8) for y in np.arange(-4.5,4.6,.8) if math.hypot(x,y)<4.7]),
 (97,field(3,28,3.5,[(-.4,-.4,1.55,1.15),(2.0,1.2,.8,.8),(-2.4,1.2,.6,.7)])),
]
def bake(P,low,dims,vox,base,rb):
    sh=tuple(dims[::-1]); d=np.full(sh,BAND+.5,np.float32); acc=np.zeros(sh,np.float32); rid=np.full(sh,.5,np.float32)
    rng=np.random.default_rng(5); K=.035
    for x,y,z,r in P[np.argsort(-P[:,3])]:
        R=r+BAND; c=np.array([x,y,z])
        a=np.maximum(np.floor((c-R-low)/vox).astype(int),0); b=np.minimum(np.ceil((c+R-low)/vox).astype(int)+1,dims)
        if (b<=a).any(): continue
        X,Y,Z=(low[k]+np.arange(a[k],b[k],dtype=np.float32)*vox-c[k] for k in range(3))
        q=np.sqrt(Z[:,None,None]**2+Y[None,:,None]**2+X[None,None,:]**2)-r
        s=(slice(a[2],b[2]),slice(a[1],b[1]),slice(a[0],b[0]))
        k=K*min(1,r/.5)
        # polynomial smooth min with a small radius: creases between puffs stay readable, not knife sharp
        kk=k*2.2; h=np.maximum(kk-np.abs(d[s]-q),0)/kk
        m=q<d[s]; w=rng.random(); rid[s]=np.where(m,w,rid[s]); d[s]=np.minimum(d[s],q)-h*h*kk*.25
    z=(low[2]+np.arange(dims[2],dtype=np.float32)*vox)[:,None,None]; q=base-z
    h=np.maximum(rb-np.abs(d-q),0)/rb; d=np.maximum(d,q)+h*h*rb*.25
    nz=np.random.default_rng(9)
    for sig,amp in((.30,.035),(.13,.030),(.065,.016)):
        n=gblur(nz.standard_normal(d.shape).astype(np.float32),sig/vox); d=d+n*(amp/n.std())
    d=np.clip(d,-BAND,BAND)
    return d,gblur(d,.15/vox),gblur(d,.60/vox),rid
def lib(name,specs,vox,base,zmin,rb,heads=(.88,)*3):
    sh=[formation(s,r,zmin,heads=h) for (s,r),h in zip(specs,heads)]
    P=np.concatenate(sh); lo=(P[:,:3]-P[:,3:]).min(0)-.7; hi=(P[:,:3]+P[:,3:]).max(0)+.7; lo[2]=base-.7
    dims=np.ceil((hi-lo)/vox).astype(int)+1; hi=lo+(dims-1)*vox; V=[]
    for x in sh:
        d,g,b,r=bake(x,lo,dims,vox,base,rb); V.append(np.stack([d/(2*BAND)+.5,g/(2*BAND)+.5,b/(2*BAND)+.5,r],-1).astype(np.float32))
        print(name,dims,len(x),"solid",round(float((d<0).mean()),3),flush=True)
    np.savez(os.path.join(OUT,name+".npz"),v=(np.clip(np.stack(V),0,1)*65535+.5).astype(np.uint16),lo=lo,hi=hi)
if __name__=="__main__":
    w=sys.argv[sys.argv.index("--")+1:] if "--" in sys.argv else ["tower","raft","shoal"]
    if "tower" in w: lib("tower",TOWERS,.052,0.0,.10,.30)
    if "raft" in w: lib("raft",RAFTS,.045,0.0,.06,.22)
    if "shoal" in w: lib("shoal",SHOALS,.055,-.9,-.6,.2,heads=(.92,.22,.95))
