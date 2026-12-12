"""blender -b <ghibli_tree>/review/step09_palette.blend --python trees.py -- hill|measure
Renders the finished trees without their backdrop (sky, hills, clouds are hidden). The tree project is only read, never saved."""
import bpy,sys,math,os
G=r"D:\Dev\PP_Web\blender\ghibli_tree"
sys.path.insert(0,G); sys.dont_write_bytecode=True
from gt import config as C, palette as PL, lookdev as L, backdrop as BD, shaders as SH
OUT=os.path.join(os.path.dirname(os.path.abspath(__file__)),"_build","tree"); os.makedirs(OUT,exist_ok=True)
sc=bpy.context.scene
colls={c["gt_variant"]:c for c in bpy.data.collections if c.get("gt_variant") and c["gt_variant"][0] in "OB"}
print("COLLS",sorted(colls))
for c in bpy.data.collections:
    if c.get("gt_variant","O")[0]=="K" or c.get("gt_lods"): c.hide_render=True
for o in bpy.data.objects:
    if o.get("gt_env") or o.name in("GT_Human","GT_ThinTree","GT_RefBoard","GT_Knoll"): o.hide_render=True
sc.render.film_transparent=True
sc.render.image_settings.color_mode="RGBA"
def show(c,human=False):
    on={"final":True,"wood":True,"ivy":True,"human":human}
    for o in c.objects: o.hide_render=not on.get(o.get("gt_part"),False)
def only(*ks):
    for k,c in colls.items(): c.hide_render=k not in ks
def place(k,x=0,y=0,rot=0):
    for o in colls[k].objects:
        if o.get("gt_part")!="human":
            o.scale=(o["gt_k"],)*3; o.rotation_euler=(0,0,rot); o.location=(x,y,0)
def look(th):
    q=PL.theme(th,1,3); PL.apply(q,colls.values()); return q
def rend(n,w,h):
    sc.render.resolution_x,sc.render.resolution_y,sc.render.resolution_percentage=w,h,100
    sc.render.filepath=os.path.join(OUT,n); bpy.ops.render.render(write_still=True)
cam=bpy.data.objects.new("XCam",bpy.data.cameras.new("XCam")); sc.collection.objects.link(cam); sc.camera=cam; cam.data.clip_end=2000
THS=list(PL.THEMES)
sc.eevee.taa_render_samples=24
mode=sys.argv[sys.argv.index("--")+1]
if mode=="measure":
    for k,asp in(("O4",1),("O1",1),("B5",1),("B1",1)):
        only(k); place(k); show(colls[k])
        o=next(x for x in colls[k].objects if x.get("gt_part")=="final")
        bb=[o.matrix_world@__import__("mathutils").Vector(v) for v in o.bound_box]
        hi=max(v.z for v in bb); r=max(max(abs(v.x),abs(v.y)) for v in bb)
        hi={"O4":13.2,"O1":15.6,"B5":12.6,"B1":10.6}[k]; r={"O4":5.2,"O1":9.5,"B5":4.6,"B1":6}[k]; print("SIZE",k,hi,r)
        cam.data.type="ORTHO"; cam.data.ortho_scale=max(hi,2*r)*1.06
        for az in(0,90,180,270):
            a=math.radians(az); cam.location=(120*math.sin(a),-120*math.cos(a),hi*.5); cam.rotation_euler=(math.radians(90),0,a)
            for th in THS:
                if az and th not in("A6",): continue
                look(th); rend(f"m_{k}_{th}_{az}.png",900,900)
                if az==0:
                    f=[x for x in colls[k].objects if x.get("gt_part") in("final","ivy")]
                    for x in f:x.is_holdout=True
                    rend(f"w_{k}_{th}_{az}.png",900,900)
                    for x in f:x.is_holdout=False

if mode=="hill":
    import numpy as np
    n,m=64,48; R=30.0; vs=[(0,0,0.0)];fs=[]
    for j in range(1,m+1):
        r=R*j/m
        for i in range(n):
            a=2*math.pi*i/n; x,y=r*math.cos(a)*1.5,r*math.sin(a)*.62
            z=-.0105*r*r*1.0-.0000062*r**4+.16*math.sin(x*.31+1)*math.cos(y*.43)+.10*math.sin(x*.8+y*.6)
            vs.append((x,y,z))
    for i in range(n): fs.append((0,1+i,1+(i+1)%n))
    for j in range(m-1):
        for i in range(n):
            a=1+j*n+i;b=1+j*n+(i+1)%n; fs.append((a,a+n,b+n,b))
    me=bpy.data.meshes.new("XHill");me.from_pydata(vs,[],fs);me.shade_smooth()
    h=bpy.data.objects.new("XHill",me);sc.collection.objects.link(h)
    me.materials.append(BD.ground_material())
    Z=lambda x,y:(lambda r:-.0105*r*r-.0000062*r**4)(math.hypot(x/1.5,y/.62))
    P={"O1":(-13.5,1.5,.4),"B5":(-3.6,-1.5,.2),"B1":(16.5,2.5,0),"O4":(8.2,0.5,.6),"B9":(-8,-6.2,.9),"B11":(3.2,-5.2,.6),"B10":(21.5,-3.5,.1),"B7":(-22.5,-1.5,.6)}
    only(*P)
    for k,(x,y,r) in P.items():
        place(k,x,y,r); show(colls[k])
        for o in colls[k].objects: o.location.z=Z(x,y)-.12
    cam.location=(0,-40,6.2);cam.rotation_euler=(math.radians(90),0,0);cam.data.lens=30;cam.data.shift_y=.10
    W,H=(1920,1080)
    for th in THS: look(th); rend(f"hill_{th}.png",W,H)
