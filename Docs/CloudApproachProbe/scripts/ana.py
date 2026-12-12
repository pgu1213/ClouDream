import bpy, numpy as np, sys, json, os
args=sys.argv[sys.argv.index('--')+1:]
def load(p):
    im=bpy.data.images.load(p); w,h=im.size
    a=np.array(im.pixels[:],dtype=np.float32).reshape(h,w,4)[::-1,:,:3]  # top-down
    if im.colorspace_settings.name!='sRGB': pass
    # bpy pixels are linear for sRGB images? images loaded as sRGB give linear float in pixels for float buffers only; for byte images pixels are sRGB-encoded values
    return a
def resize(a,W=1024):
    h,w,_=a.shape; H=int(h*W/w); ys=(np.arange(H)*h/H).astype(int); xs=(np.arange(W)*w/W).astype(int); return a[ys][:,xs]
def srgb2lin(c): return np.where(c<=0.04045,c/12.92,((c+0.055)/1.055)**2.4)
def lab(c):
    l=srgb2lin(np.clip(c,0,1)); M=np.array([[0.4124,0.3576,0.1805],[0.2126,0.7152,0.0722],[0.0193,0.1192,0.9505]])
    xyz=l@M.T/np.array([0.95047,1.0,1.08883]); f=np.where(xyz>0.008856,np.cbrt(xyz),7.787*xyz+16/116)
    return np.stack([116*f[...,1]-16,500*(f[...,0]-f[...,1]),200*(f[...,1]-f[...,2])],-1)
def gblur(x,s):
    h,w=x.shape; fy=np.fft.fftfreq(h)[:,None]; fx=np.fft.fftfreq(w)[None,:]
    return np.real(np.fft.ifft2(np.fft.fft2(x)*np.exp(-2*(np.pi*s)**2*(fx**2+fy**2))))
out={}
for p in args:
    bg=None
    if '|' in p: p,bgp=p.split('|'); bg=resize(load(bgp))
    a=resize(load(p)); L=lab(a); Lst=L[...,0]; C=np.hypot(L[...,1],L[...,2]); hue=(np.degrees(np.arctan2(L[...,2],L[...,1]))+360)%360
    # sky = bluish & (b* strongly negative) with relatively low lightness variance; cloud=rest
    sky=(L[...,2]< -18)&(Lst<75) if 'ref' in os.path.basename(p) else (L[...,2]< -22)
    cloud=~sky
    if bg is not None: cloud=np.abs(a-bg).sum(-1)>0.06; sky=~cloud
    # erode-ish interior: blur mask
    m=gblur(cloud.astype(np.float32),4)>0.98
    r={}
    r['cloud_frac']=float(cloud.mean())
    cl=L[m]; lum=cl[:,0]
    q=np.percentile(lum,[5,25,50,75,95]); r['cloud_L_pct5_25_50_75_95']=[round(float(v),1) for v in q]
    lit=cl[lum>=np.percentile(lum,90)]; sh=cl[lum<=np.percentile(lum,15)]
    def desc(x): m_=x.mean(0); return {'L':round(float(m_[0]),1),'a':round(float(m_[1]),1),'b':round(float(m_[2]),1),'C':round(float(np.hypot(m_[1],m_[2])),1),'h':round(float((np.degrees(np.arctan2(m_[2],m_[1]))+360)%360),0)}
    r['lit_top10']=desc(lit); r['shadow_bot15']=desc(sh)
    sk=L[sky]; r['sky']=desc(sk) if len(sk) else None
    r['lit_minus_shadow_dL']=round(float(lit[:,0].mean()-sh[:,0].mean()),1)
    # band-pass energy inside cloud interior, per scale (sigma px at 1024 width) -> normalized DoG energy
    g=Lst/100.0; bands={}
    ys=np.where(cloud.mean(1)>0.02)[0]; Hc=float(ys.max()-ys.min()+1); r['cloud_h_px']=Hc
    fr=[0.0025,0.005,0.01,0.02,0.04,0.08]; sig=[max(0.5,f*Hc) for f in fr]
    bl=[g]+[gblur(g,s) for s in sig]
    for i,s in enumerate(sig):
        d=bl[i]-bl[i+1]; bands[f'{fr[i-1]*100 if i else 0:.2g}-{fr[i]*100:.2g}%H']=round(float(np.sqrt((d[m]**2).mean())),4)
    r['bandpass_rms_by_scale']=bands
    # silhouette edge width: gradient magnitude on mask boundary using lightness
    gy,gx=np.gradient(gblur(g,0.5)); gm=np.hypot(gx,gy)
    bd=(gblur(cloud.astype(np.float32),1.5)>0.2)&(gblur(cloud.astype(np.float32),1.5)<0.8)
    r['boundary_grad_p50_p90']=[round(float(np.percentile(gm[bd],50)),4),round(float(np.percentile(gm[bd],90)),4)] if bd.any() else None
    # per-zone detail: band 1-4% of H restricted to lit / shadow halves
    d=bl[3]-bl[5]; med=np.median(Lst[m]); r['detail_1to4pct_lit_vs_shadow']=[round(float(np.sqrt((d[m&(Lst>=med)]**2).mean())),4),round(float(np.sqrt((d[m&(Lst<med)]**2).mean())),4)]
    out[os.path.basename(p)]=r
print('JSON'+json.dumps(out,indent=1))
