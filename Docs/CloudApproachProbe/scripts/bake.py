import numpy as np, sys, time, os
a=sys.argv[sys.argv.index('--')+1:]
pts=np.load(a[0]); out=a[1]; vox=float(a[2]); margin=float(a[3])
lo=(pts[:,:3]-pts[:,3:4]).min(0)-margin; hi=(pts[:,:3]+pts[:,3:4]).max(0)+margin
n=np.ceil((hi-lo)/vox).astype(int)+1; hi=lo+(n-1)*vox
print('dims',n,'bounds',lo,hi,flush=True)
sdf=np.full((n[2],n[1],n[0]),margin,np.float32)   # z,y,x
t=time.time()
order=np.argsort(-pts[:,3])
for i in order:
    c=pts[i,:3]; r=pts[i,3]; R=r+margin
    i0=np.maximum(np.floor((c-R-lo)/vox).astype(int),0); i1=np.minimum(np.ceil((c+R-lo)/vox).astype(int)+1,n)
    xs=lo[0]+np.arange(i0[0],i1[0])*vox-c[0]; ys=lo[1]+np.arange(i0[1],i1[1])*vox-c[1]; zs=lo[2]+np.arange(i0[2],i1[2])*vox-c[2]
    d=np.sqrt(zs[:,None,None]**2+ys[None,:,None]**2+xs[None,None,:]**2)-r
    blk=sdf[i0[2]:i1[2],i0[1]:i1[1],i0[0]:i1[0]]
    np.minimum(blk,d,out=blk)
print('baked',time.time()-t,'s; inside frac',(sdf<0).mean(),flush=True)
with open(out,'wb') as f:
    np.array([n[0],n[1],n[2]],np.int32).tofile(f); np.array([*lo,*hi],np.float32).tofile(f); sdf.astype(np.float16).tofile(f)
print('wrote',out,os.path.getsize(out))
