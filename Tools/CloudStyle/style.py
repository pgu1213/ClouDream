"""cloud palettes from the finished trees: the birch bark (the one white object in the tree's light) gives the hue of light and shade of every theme"""
import sys,math,json,os
sys.path.insert(0,os.path.dirname(os.path.abspath(__file__))); sys.dont_write_bytecode=True
import numpy as np
import oklab as K
BARK={"A6":("#55708f","#aebac6","#f6f3e2"),"D1":("#75628c","#c79b90","#ffdcab"),"D2":("#8f9bb8","#c9c9d2","#fffaf0"),"D3":("#6b6783","#b4a49c","#fbe3bf"),"D4":("#3f5690","#7f93ba","#d8dccd"),"D5":("#6e8285","#aab7b2","#f2ecd9")}
NAME={"A6":"맑은 여름","D1":"골든아워","D2":"봄꽃","D3":"초가을","D4":"푸른 밤","D5":"비 온 뒤"}
SUN={"A6":(-100,45),"D1":(-82,24),"D2":(-60,50),"D3":(-78,42),"D4":(-88,46),"D5":(-80,60)}
POS=(.035,.07,.16,.27,.37,.46,.60,.79,.89,.975)
# per theme: ceiling of the lit face, share of the way from bark shade to light for hollow / open shade, chroma gains
T={ # litL: lit face top lightness, kS open shade lift, kH hollow lift, cS chroma of the shade x bark
 "A6":dict(litL=.972,hl=82,cl=.85,kS=.48,kH=.33,cS=1.25,cH=1.30,sky=(.595,.165,.700,.135,.800,.085),hue=254),
 "D1":dict(litL=.915,cl=1.00,kS=.60,kH=.46,cS=1.05,cH=1.10,sky=(.640,.085,.715,.085,.800,.095),hue=None),
 "D2":dict(litL=.978,cl=.95,kS=.57,kH=.43,cS=1.15,cH=1.35,sky=(.700,.120,.785,.095,.860,.060),hue=256),
 "D3":dict(litL=.930,cl=.90,kS=.56,kH=.43,cS=1.60,cH=1.80,sky=(.500,.140,.600,.130,.715,.095),hue=258),
 "D4":dict(litL=.765,cl=1.20,kS=.40,kH=.22,cS=1.15,cH=1.20,sky=(.265,.110,.350,.130,.450,.130),hue=263),
 "D5":dict(litL=.938,hl=80,cl=.95,kS=.63,kH=.51,cS=1.00,cH=1.20,sky=(.730,.028,.775,.024,.860,.028),hue=200),
}
# the same light formula as the trees (gt/normal.py LIGHTS 1, NORMALS 1); numbers that differ are marked in the README
SHADING=dict(normals=dict(raw=.15,puff=1.35,mass=.50,up=.50),wrap=.55,threshold=.38,puff_jitter=.16,border_soft=.045,sky_ao=.42,puff_gap=.20,cast_shadow=.86,shadow_soft=.16,lit=(.58,.97),shade=(.05,.36),shade_two_tone=.5,fill_towards_sun=.10,rim_towards_sun=.30,brush=dict(freq=1.7,coarse=.30,fine=.16,on_shadow=.9),edge=dict(lit_side=.035,shade_side=.20,foot=.55))
def ramp(th):
    s,m,l=[K.lch(h) for h in BARK[th]]; p=T[th]
    L1=p["litL"]; hl,cl=l[2],l[1]*p["cl"]
    hl=p.get('hl',hl); hs=s[2]
    if th=="D3": hs=285
    # lit face: 4 tones, warmer and slightly fuller towards the terminator
    # lit face: the darker it is, the closer to the colour of the half light (cool in daylight, salmon in the golden hour) - as the green of the trees goes from teal to lime
    def toward(w,dl):
        a=K.lab(K.unhex(K.from_lch(L1,cl,hl))); b=K.lab(K.unhex(K.from_lch(L1-.08,m[1]*p.get("cm",1.0),m[2])))
        v=a*(1-w)+b*w; v[0]=L1-dl; return (float(v[0]),float(np.hypot(v[1],v[2])),float(np.degrees(np.arctan2(v[2],v[1]))%360))
    lit=[toward(.62,.070),toward(.28,.034),toward(.05,.012),toward(0,0)]
    if th=="D4": lit=[(L1-.100,.070,266),(L1-.060,.064,264),(L1-.025,.056,262),(L1,.048,258)]
    span=L1-s[0]
    op=s[0]+p["kS"]*span; ho=s[0]+p["kH"]*span
    sh=[(ho-.045,s[1]*p["cH"],hs),(ho,s[1]*p["cH"]*.96,hs),(ho+(op-ho)*.35,s[1]*(p["cH"]*.6+p["cS"]*.4),hs),(op-.01,s[1]*p["cS"],hs),(op+.028,s[1]*p["cS"]*.86,hs+(4 if th!="D1" else 14))]
    # terminator colour (position .46): short warm-cool bridge
    mid=(op+(lit[0][0]-op)*.55,(sh[4][1]+lit[0][1])*.5,m[2])
    r=[K.from_lch(*x) for x in sh]+[K.from_lch(*mid)]+[K.from_lch(*x) for x in lit]
    return r
def sky(th):
    a=T[th]["sky"]; h=T[th]["hue"]
    if th=="D1": return [K.from_lch(a[0],a[1],312),K.from_lch(a[2],a[3],345),K.from_lch(a[4],a[5],48)]
    if th=="D5": return [K.from_lch(a[0],a[1],200),K.from_lch(a[2],a[3],185),K.from_lch(a[4],a[5],90)]
    return [K.from_lch(a[0],a[1],h+2),K.from_lch(a[2],a[3],h),K.from_lch(a[4],a[5],h-(2 if th=="D4" else 8))]
def table():
    out={}
    for th in T:
        r=ramp(th); out[th]=dict(name=NAME[th],sun_az_el=list(SUN[th]),pos=list(POS),cloud=r,sky_top=sky(th)[0],sky_mid=sky(th)[1],sky_low=sky(th)[2],bark=list(BARK[th]))
    return out
def unity():
    """everything a palette asset needs: hex + linear values"""
    L=lambda h:[round(float(v),5) for v in K.to_lin(K.unhex(h))]
    out={}
    for k,v in table().items():
        q=dict(v); q["cloud_linear"]=[L(h) for h in v["cloud"]]
        for n in("sky_top","sky_mid","sky_low"): q[n+"_linear"]=L(v[n])
        out[k]=q
    return out
if __name__=="__main__":
    p=os.path.join(os.path.dirname(os.path.abspath(__file__)),"..","..","Docs","CloudArtStyle","cloud_style.json")
    open(p,"w",encoding="utf-8").write(json.dumps(dict(shading=SHADING,themes=unity()),indent=1,ensure_ascii=False))
    print("wrote",os.path.normpath(p))
