import numpy as np, sys
a=sys.argv[sys.argv.index('--')+1:]; out=a[0]; P=float(a[1]); N=int(a[2]); n=int(a[3]); rmin,rmax=float(a[4]),float(a[5])
rng=np.random.default_rng(3)
c=rng.random((N,3))*P; r=rng.uniform(rmin,rmax,N)
g=(np.arange(n)+0.5)/n*P
X,Y,Z=np.meshgrid(g,g,g,indexing='ij')   # x,y,z
sdf=np.full((n,n,n),1.0,np.float32)
for i in range(N):
    dx=np.abs(X-c[i,0]); dx=np.minimum(dx,P-dx)
    dy=np.abs(Y-c[i,1]); dy=np.minimum(dy,P-dy)
    dz=np.abs(Z-c[i,2]); dz=np.minimum(dz,P-dz)
    np.minimum(sdf,np.sqrt(dx*dx+dy*dy+dz*dz)-r[i],out=sdf)
sdf=np.transpose(sdf,(2,1,0)).copy()   # -> z,y,x
with open(out,'wb') as f:
    np.array([n,n,n],np.int32).tofile(f); np.array([0,0,0,P,P,P],np.float32).tofile(f); sdf.astype(np.float16).tofile(f)
print('tile inside frac',(sdf<0).mean())
