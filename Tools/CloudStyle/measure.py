"""blender -b --factory-startup --python measure.py
OKLab ruler for the finished trees, today's clouds and the new clouds -> Docs/CloudArtStyle/measured.json"""
import bpy,numpy as np,sys,json,os
HERE=os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0,HERE); sys.dont_write_bytecode=True
import oklab as K
BD=os.path.join(HERE,"_build")
def load(p):
    im=bpy.data.images.load(p); im.colorspace_settings.name="Non-Color"; im.alpha_mode="CHANNEL_PACKED"
    w,h=im.size; a=np.array(im.pixels[:],np.float32).reshape(h,w,4)[::-1].copy(); bpy.data.images.remove(im); return a
def otsu(v,n=128):
    h,e=np.histogram(v,n); c=(e[1:]+e[:-1])/2; w=np.cumsum(h); m=np.cumsum(h*c); t=m[-1]; W=w[-1]
    s=(t*w/W-m)**2/(w*(W-w)+1e-9); return c[np.argmax(s[:-1])]
def lch(l): return [round(float(l[0]),3),round(float(np.hypot(l[1],l[2])),3),round(float(np.degrees(np.arctan2(l[2],l[1]))%360))]
def blur(a,m,s):
    # masked gaussian, separable
    r=min(int(np.ceil(2.5*s)),(min(a.shape)-1)//2); x=np.arange(-r,r+1); k=np.exp(-x*x/(2*s*s)); k/=k.sum()
    def c(z):
        z=np.apply_along_axis(lambda v:np.convolve(v,k,"same"),0,z); return np.apply_along_axis(lambda v:np.convolve(v,k,"same"),1,z)
    return c(a*m)/np.maximum(c(m),1e-4)
def stats(a,m,size):
    """a HxWx3 sRGB, m bool mask, size = object size px (sqrt area)"""
    lab=K.lab(a.reshape(-1,3)).reshape(a.shape); L=lab[...,0]
    v=L[m]; t=otsu(v); lo,hi=lab[m&(L<t)],lab[m&(L>=t)]
    s,b=np.median(lo,0),np.median(hi,0); u=(v-s[0])/(b[0]-s[0])
    d=dict(shade=lch(s),shadeHex=K.hexa(K.rgb(s)),lit=lch(b),litHex=K.hexa(K.rgb(b)),dL=round(float(b[0]-s[0]),3),
      dist=round(float(np.linalg.norm(b-s)),3),litShare=round(len(hi)/len(v),2),mid=round(float(((u>.3)&(u<.7)).mean()),2),
      sShade=round(float(np.std(lo[:,0])),3),sLit=round(float(np.std(hi[:,0])),3))
    # octave bands of L relative to object size
    M=m.astype(float); prev=np.where(m,L,0); bands=[]
    for f in(.006,.0125,.025,.05,.1,.2):
        g=blur(L,M,f*size); bands.append(round(float(np.std((prev-g)[m])),4)); prev=g
    d["bands"]=bands
    return d
out={}
if __name__=="__main__":
    for k in("O4","O1","B5","B1"):
        for th in("A6","D1","D2","D3","D4","D5"):
            a=load(f"{BD}/tree/m_{k}_{th}_0.png"); w=load(f"{BD}/tree/w_{k}_{th}_0.png")
            al=a[...,3]>.98; wd=w[...,3]>.02; leaf=al&~wd
            # drop trunk ivy for leaf
            if k in("O4","O1"): leaf[int(.62*900):]=False
            out[f"{k} {th}"]=stats(a[...,:3],leaf,np.sqrt(leaf.sum()))
            if k[0]=="B":
                wm=w[...,3]>.98; wm[:int(.42*900)]=False; wm[int(.88*900):]=False
                px=w[wm][:,:3]; l=K.lab(px); o=np.argsort(l[:,0])
                q=lambda p:K.hexa(K.rgb(np.median(l[o[int(max(0,p-.05)*len(o)):int(min(1,p+.05)*len(o))+1]],0)))
                out[f"bark {k} {th}"]=dict(n=int(wm.sum()),p10=q(.1),p25=q(.25),p50=q(.5),p75=q(.75),p90=q(.9),p97=q(.97),shade=lch(K.lab(K.unhex(q(.3)))),lit=lch(K.lab(K.unhex(q(.97)))))
    for k in("tower","raft"):
        for th in("A6","D1","D2","D3","D4","D5"):
            c=np.load(os.path.join(BD,f"view_{k}_{th}_a.npy")); m=c[...,3]>.97; out[f"new {k} {th}"]=stats(np.clip(c[...,:3],0,1),m,np.sqrt(m.sum()))
    S=os.path.join(HERE,"..","..","Screenshots","LayeredClouds")
    for t in("day","sunset","night"):
        a=load(os.path.abspath(os.path.join(S,f"{t}_among.png")))[...,:3]; mk=load(os.path.abspath(os.path.join(S,f"{t}_among_mask.png")))[...,0]
        print("SHAPE",a.shape,mk.shape)
        f=a.shape[1]/760
        x0,x1,y0,y1=[int(v*f) for v in(308,550,62,196)]
        c=a[y0:y1,x0:x1];m=mk[y0:y1,x0:x1]>.95; out[f"cur raft {t}"]=stats(c,m,np.sqrt(m.sum()))
        x0,x1,y0,y1=[int(v*f) for v in(0,760,300,428)]
        c=a[y0:y1,x0:x1];m=np.ones(c.shape[:2],bool); out[f"cur sea {t}"]=stats(c,m,np.sqrt(m.sum())/3)
    for th in("A6","D1","D4"):
        for v in("flight","high"):
            a=load(os.path.join(BD,f"view_{v}_{th}.png"))[...,:3]; c=a[int(.55*1080):]; m=np.ones(c.shape[:2],bool); out[f"new sea {v} {th}"]=stats(c,m,np.sqrt(m.sum())/3)
    for k,v in out.items(): print("R",k,{q:v.get(q) for q in("shade","lit","dL","litShare","mid","bands")})
    json.dump(out,open(os.path.join(HERE,"..","..","Docs","CloudArtStyle","measured.json"),"w"),indent=1)
