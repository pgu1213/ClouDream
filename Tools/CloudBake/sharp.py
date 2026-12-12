import bpy, numpy as np, sys, os
argv = sys.argv[sys.argv.index('--')+1:]
dirs = argv
def lum(path):
    im = bpy.data.images.load(path); w,h = im.size
    a = np.array(im.pixels[:], dtype=np.float32).reshape(h,w,4)[::-1,:,:3]
    bpy.data.images.remove(im)
    a = np.where(a<=0.04045, a/12.92, ((a+0.055)/1.055)**2.4) if False else a  # keep display-referred
    return a@np.array([.2126,.7152,.0722],np.float32)
def metrics(L):
    gx = np.abs(np.diff(L,axis=1))[:-1,:]; gy = np.abs(np.diff(L,axis=0))[:,:-1]
    g = np.sqrt(gx*gx+gy*gy)
    lap = np.abs(4*L[1:-1,1:-1]-L[:-2,1:-1]-L[2:,1:-1]-L[1:-1,:-2]-L[1:-1,2:])
    # ratio of 1px detail to 4px detail: blur lowers this
    k=4; Ld = L[:L.shape[0]//k*k,:L.shape[1]//k*k].reshape(L.shape[0]//k,k,L.shape[1]//k,k).mean((1,3))
    gd = np.abs(np.diff(Ld,axis=1)).mean()/k
    return g.mean()*1000, lap.mean()*1000, L.std()*100, g.mean()/max(gd,1e-6)
names = ['day_hor','day_among','day_high','sunset_hor','sunset_among','sunset_high','night_hor','night_among','night_high','sunset_among_motion_a','sunset_among_motion_b']
print('view'.ljust(24), *[ (os.path.basename(d)+' grad lap std acut').ljust(34) for d in dirs])
for n in names:
    row=[]
    for d in dirs:
        L = lum(os.path.join(d,n+'.png'))
        L = L[L.shape[0]//2:,:]   # lower half: the cloud sea
        row.append('%6.1f %6.1f %5.1f %5.2f' % metrics(L))
    print(n.ljust(24), *[r.ljust(34) for r in row])
