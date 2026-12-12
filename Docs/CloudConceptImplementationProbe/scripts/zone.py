import bpy, numpy as np, sys, json, os
def load(p):
    im=bpy.data.images.load(p); w,h=im.size; return np.array(im.pixels[:],dtype=np.float32).reshape(h,w,4)[::-1,:,:3]
def srgb2lin(c): return np.where(c <= 0.04045, c / 12.92, ((c + 0.055) / 1.055) ** 2.4)
def lab(c):
    l = srgb2lin(np.clip(c, 0, 1)); M = np.array([[0.4124, 0.3576, 0.1805], [0.2126, 0.7152, 0.0722], [0.0193, 0.1192, 0.9505]])
    xyz = l @ M.T / np.array([0.95047, 1.0, 1.08883]); f = np.where(xyz > 0.008856, np.cbrt(xyz), 7.787 * xyz + 16 / 116)
    return np.stack([116 * f[..., 1] - 16, 500 * (f[..., 0] - f[..., 1]), 200 * (f[..., 1] - f[..., 2])], -1)
d=sys.argv[sys.argv.index('--')+1]; pal=json.load(open(d+'/pal.json'))
names=['shadow_0_10','shade_10_30','mid_30_50','mid_50_70','light_70_90','lit_90_100']
res={}
for f,key in [(a.split('=')[0],a.split('=')[1]) for a in sys.argv[sys.argv.index('--')+2:]]:
    L=lab(load(d+'/fx/'+f+'.png')); A=load(d+'/fx/'+f+'_a.png')[...,0]
    cl=L[A>0.9]; lum=cl[:,0]; qs=np.percentile(lum,[0,10,30,50,70,90,100]); row={}
    des=[]
    for i,n in enumerate(names):
        z=cl[(lum>=qs[i])&(lum<=qs[i+1])].mean(0); c=pal[key]['zones'][n]; ref=np.array([c['L'],c['a'],c['b']])
        de=float(np.linalg.norm(z-ref)); des.append(de)
        row[n]=dict(L=round(float(z[0]),1),a=round(float(z[1]),1),b=round(float(z[2]),1),h=round(float((np.degrees(np.arctan2(z[2],z[1]))+360)%360)),ref=[c['L'],c['a'],c['b']],dE=round(de,1))
    zl=[row[n]['L'] for n in names]
    res[f]=dict(zones=row,meanDE=round(float(np.mean(des)),1),dL_lit_shadow=round(zl[-1]-zl[0],1),ref_dL=pal[key]['lit_minus_shadow_dL'])
print('JSON'+json.dumps(res))
