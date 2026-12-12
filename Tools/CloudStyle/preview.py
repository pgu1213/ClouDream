"""blender -b --factory-startup --python preview.py -- <out> <theme> [tower|sea|isle] : contact sheet of the Unity library (tree_forms.py --preview) in the style renderer"""
import sys,os; sys.path.insert(0,os.path.dirname(os.path.abspath(__file__)))
import render as RD
from render import *

A=sys.argv[sys.argv.index("--")+1:]; out,th=A[0],A[1]; what=A[2:] or ["tower","sea","isle"]
names=["tower","isle","sea"]; TEX.clear(); META.clear(); NS=[]
for n in names:
    z=np.load(os.path.join(HERE,"_build",f"u_{n}.npz")); v=z["v"].astype(np.float32); N,d,h,w,_=v.shape; NS.append(N)
    v=v.reshape(N*d,h,w,4); TEX.append(gpu.types.GPUTexture((w,h,N*d),format="RGBA16F",data=gpu.types.Buffer("FLOAT",v.size,v.ravel())))
    TEX[-1].filter_mode(True)
    try: TEX[-1].extend_mode("EXTEND")
    except Exception: pass
    META.append((z["lo"],z["hi"]))
src=open(os.path.join(HERE,"march.frag")).read()
for k in NS: src=src.replace("float n=3.;",f"float n={k}.0;",1)
src=src.replace("bool sea=I(i,1).z==2.;","bool sea=I(i,1).z==2.||(I(i,1).z==1.&&I(i,1).w>2.5);")
inf=gpu.types.GPUShaderCreateInfo()
for i,(n,ty) in enumerate((("tTower","FLOAT_3D"),("tRaft","FLOAT_3D"),("tShoal","FLOAT_3D"),("tRamp","FLOAT_2D"),("params","FLOAT_2D"),("insts","FLOAT_2D"))): inf.sampler(i,ty,n)
inf.vertex_in(0,"VEC2","pos"); inf.fragment_out(0,"VEC4","outC"); inf.vertex_source("void main(){gl_Position=vec4(pos,0,1);}"); inf.fragment_source(src)
RD.SH=gpu.shader.create_from_info(inf); RD.BT=batch_for_shader(RD.SH,"TRI_STRIP",{"pos":[(-1,-1),(1,-1),(-1,1),(1,1)]})
for n in what:
    lib=names.index(n); cols=dict(tower=4,isle=3,sea=3)[n]; rows=-(-NS[lib]//cols); W,H=640,560; S=np.zeros((rows*H,cols*W,4),np.float32)
    for i in range(NS[lib]):
        cam=dict(pos=(0,-30,3.6 if n=="tower" else 4.5),tan=.21 if n=="tower" else .20,shift=0,pitch=0 if n=="tower" else -6)
        a=render(th,cam,[(0,0,0,1,0.0,lib,i,1)],W,H,2,dict(fogd=1e6)); r=rows-1-i//cols; S[r*H:(r+1)*H,(i%cols)*W:(i%cols+1)*W]=a
    save(S,f"{out}_{n}_{th}.png"); print("DONE",n,flush=True)
