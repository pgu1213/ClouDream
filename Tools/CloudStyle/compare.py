"""blender -b --factory-startup --python compare.py   (after hill.py / flight.py / trees.py)
before pictures (trees in front of today's captures), value pictures, three-tone pictures of a tree and a cloud -> _build/cmp_*.png"""
import bpy,numpy as np,os,sys
HERE=os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0,HERE); import oklab as K
B=os.path.join(HERE,"_build"); S=os.path.join(HERE,"..","..","Screenshots","LayeredClouds")
def load(p):
    im=bpy.data.images.load(os.path.abspath(p)); im.colorspace_settings.name="Non-Color"; im.alpha_mode="CHANNEL_PACKED"
    w,h=im.size; a=np.array(im.pixels[:],np.float32).reshape(h,w,4).copy(); bpy.data.images.remove(im); return a
def save(a,p):
    H,W=a.shape[:2]; q=np.ones((H,W,4),np.float32); q[...,:3]=np.clip(a[...,:3],0,1)
    im=bpy.data.images.new("o",W,H,alpha=False); im.colorspace_settings.name="Non-Color"; im.pixels.foreach_set(q.ravel()); im.filepath_raw=os.path.join(B,p); im.file_format="PNG"; im.save(); bpy.data.images.remove(im)
def value(a): L=K.lab(a[...,:3])[...,:1]; return K.to_srgb(np.repeat(np.clip(L,0,1)**3,3,-1))
for t,th in(("day","A6"),("sunset","D1"),("night","D4")):
    a=load(os.path.join(S,f"{t}_among.png")); f=load(os.path.join(B,"tree",f"hill_{th}.png")); c=a[...,:3]*(1-f[...,3:])+f[...,:3]*f[...,3:]
    save(c,f"cmp_before_{th}.png"); save(value(c),f"cmp_before_v_{th}.png"); save(value(load(os.path.join(B,f"hill_{th}.png"))),f"cmp_after_v_{th}.png")
def three(rgb,m,bg):
    lab=K.lab(rgb); L=lab[...,0]; v=L[m]; c=np.percentile(v,(10,40,90))
    for _ in range(40):
        k=np.abs(v[:,None]-c).argmin(1); c=np.array([v[k==i].mean() if (k==i).any() else c[i] for i in range(3)])
    o=np.tile(np.array(bg,np.float32),(*m.shape,1)); k=np.abs(L[...,None]-c).argmin(-1)
    for i in range(3): o[m&(k==i)]=K.rgb(np.median(lab[m&(k==i)],0))
    return o,[round(float((k[m]==i).mean()),2) for i in range(3)]
for n,p in(("tree","m_O1_A6_0.png"),("tree2","m_O1_D1_0.png")):
    q=os.path.join(B,"tree",p)
    if os.path.exists(q):
        a=load(q); m=a[...,3]>.6; bg=a[...,:3]*0+.82; save(np.where(a[...,3:]>0,a[...,:3]*a[...,3:]+.82*(1-a[...,3:]),bg),f"cmp_{n}.png"); o,s=three(a[...,:3],m,(.82,)*3); save(o,f"cmp_{n}_3.png"); print("SHARE",n,s)
for n,p in(("cloud","view_tower_A6"),("cloud2","view_tower_D1")):
    a=np.load(os.path.join(B,p+"_a.npy"))[::-1]; m=a[...,3]>.6; im=load(os.path.join(B,p+".png")); H,W=m.shape; x=(W-H)//2
    o,s=three(np.clip(a[...,:3],0,1),m,(.30,.33,.38)); save(o[:,x:x+H],f"cmp_{n}_3.png"); save(im[:,x:x+H],f"cmp_{n}.png"); print("SHARE",n,s)
