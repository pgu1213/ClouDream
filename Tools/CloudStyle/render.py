import bpy,gpu,numpy as np,sys,os,math,json,time
from gpu_extras.batch import batch_for_shader
gpu.init()
HERE=os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0,HERE)
import style as S
import oklab as K
LIBS=["tower","raft","shoal"]
TEX=[];META=[]
for n in LIBS:
    z=np.load(os.path.join(HERE,"_build",n+".npz")); v=z["v"].astype(np.float32)/65535; N,d,h,w,_=v.shape
    v=v.reshape(N*d,h,w,4)
    TEX.append(gpu.types.GPUTexture((w,h,N*d),format="RGBA16F",data=gpu.types.Buffer("FLOAT",v.size,v.ravel())))
    META.append((z["lo"],z["hi"]))
    TEX[-1].filter_mode(True) if hasattr(TEX[-1],"filter_mode") else None
    try: TEX[-1].extend_mode("EXTEND")
    except Exception: pass
TH=list(S.T)
R=np.zeros((len(TH),1024,4),np.float32);R[...,3]=1
for i,t in enumerate(TH):
    lab=np.array([K.lab(K.unhex(h)) for h in S.ramp(t)]); x=(np.arange(1024)+.5)/1024
    R[i,:,:3]=K.rgb(np.stack([np.interp(x,S.POS,lab[:,k]) for k in range(3)],1))
tRamp=gpu.types.GPUTexture((1024,len(TH)),format="RGBA16F",data=gpu.types.Buffer("FLOAT",R.size,R.ravel()))
inf=gpu.types.GPUShaderCreateInfo()
for i,(n,ty) in enumerate((("tTower","FLOAT_3D"),("tRaft","FLOAT_3D"),("tShoal","FLOAT_3D"),("tRamp","FLOAT_2D"),("params","FLOAT_2D"),("insts","FLOAT_2D"))): inf.sampler(i,ty,n)
inf.vertex_in(0,"VEC2","pos"); inf.fragment_out(0,"VEC4","outC")
inf.vertex_source("void main(){gl_Position=vec4(pos,0,1);}"); inf.fragment_source(open(os.path.join(HERE,"march.frag")).read())
SH=gpu.shader.create_from_info(inf)
BT=batch_for_shader(SH,"TRI_STRIP",{"pos":[(-1,-1),(1,-1),(-1,1),(1,1)]})
BASE=dict(normals=(.15,1.35,.50,.50),wrap=.55,th=.38,jit=.16,soft=.045,ao=.42,gap=.20,shadow=.86,shsoft=.16,lit0=.58,lit1=.97,litvar=.0,two=.5,sh0=.05,sh1=.36,fill=.10,back=.30,fogd=260.,foga=.72,foot=1.,brush=(1.7,.30,.16,.9),edge=(.035,.20,.55))
def params(W,H,th,cam,jx,jy,o,n):
    p=np.zeros((1,16,4),np.float32); q=dict(BASE);q.update(o)
    sk=[K.unhex(h) for h in S.sky(th)]
    az,el=[math.radians(v) for v in S.SUN[th]]; az+=math.radians(q.get("sunaz",0))
    p[0,0]=(W,H,jx,jy);p[0,1]=(cam["tan"],H/W,cam.get("shift",0),math.radians(cam.get("pitch",0)));p[0,2]=(*cam["pos"],math.radians(cam.get("yaw",0)))
    p[0,3]=(math.sin(az)*math.cos(el),-math.cos(az)*math.cos(el),math.sin(el),n)
    p[0,4,:3]=sk[2];p[0,5,:3]=sk[1];p[0,6,:3]=sk[0]
    p[0,7]=((TH.index(th)+.5)/len(TH),q["fogd"],q["foga"],q["foot"])
    p[0,8]=q["normals"];p[0,9]=(q["wrap"],q["th"],q["jit"],q["soft"]);p[0,10]=(q["lit0"],q["lit1"],q["litvar"],q["two"]);p[0,11]=(q["sh0"],q["sh1"],q["fill"],q["back"])
    p[0,12]=(q["ao"],q["gap"],q["shadow"],q["shsoft"]);p[0,13]=q["brush"];p[0,14,:3]=q["edge"]
    return gpu.types.GPUTexture((16,1),format="RGBA32F",data=gpu.types.Buffer("FLOAT",64,p.ravel()))
def render(th,cam,inst,W,H,ss=2,o={}):
    n=len(inst);a=np.zeros((n,4,4),np.float32)
    for i,(x,y,z,sc,rot,lib,shp,zs) in enumerate(inst):
        lo,hi=META[lib];a[i,0]=(x,y,z,sc);a[i,1]=(math.cos(rot),math.sin(rot),lib,shp);a[i,2]=(*lo,zs);a[i,3]=(*hi,(i*.618)%1)
    it=gpu.types.GPUTexture((4,n),format="RGBA32F",data=gpu.types.Buffer("FLOAT",a.size,a.ravel()))
    acc=np.zeros((H,W,4),np.float32)
    off=gpu.types.GPUOffScreen(W,H,format="RGBA16F")
    for k in range(ss*ss):
        jx,jy=((k%ss)+.5)/ss-.5,((k//ss)+.5)/ss-.5
        pt=params(W,H,th,cam,jx,jy,o,n)
        with off.bind():
            fb=gpu.state.active_framebuffer_get(); fb.clear(color=(0,0,0,0))
            T=270
            for ty in range(0,H,T):
                for tx in range(0,W,T*2):
                    gpu.state.scissor_test_set(True);gpu.state.scissor_set(tx,ty,min(T*2,W-tx),min(T,H-ty))
                    SH.bind()
                    for nme,t in zip(("tTower","tRaft","tShoal"),TEX): SH.uniform_sampler(nme,t)
                    SH.uniform_sampler("tRamp",tRamp);SH.uniform_sampler("params",pt);SH.uniform_sampler("insts",it)
                    BT.draw(SH); fb.read_color(tx,ty,1,1,4,0,"FLOAT")
            gpu.state.scissor_test_set(False)
            b=fb.read_color(0,0,W,H,4,0,"FLOAT"); b.dimensions=W*H*4; acc+=np.array(b,np.float32).reshape(H,W,4)
    off.free(); return acc/(ss*ss)
def save(a,p):
    H,W=a.shape[:2]; q=np.ones((H,W,4),np.float32); q[...,:3]=np.clip(a[...,:3]+(np.random.default_rng(1).random((H,W,1))-.5)/255,0,1)
    im=bpy.data.images.new("o",W,H,alpha=False); im.colorspace_settings.name="Non-Color"; im.pixels.foreach_set(q.ravel()); im.filepath_raw=p; im.file_format="PNG"; im.save(); bpy.data.images.remove(im)
if __name__=="__main__":
    out=sys.argv[sys.argv.index("--")+1]; th=sys.argv[sys.argv.index("--")+2].split(",")
    cam=dict(pos=(0,-34,3.2),tan=.62,shift=.0,pitch=8)
    inst=[(0,0,0,1,0,0,0,1),(15,10,-1,1.0,1.2,0,2,1),(-17,9,0,1,2.1,0,1,1),(7.5,-9,9.5,.8,.4,1,0,1),(-9,-8,3.4,.8,2.6,1,1,1),(17,-4,4.5,.7,.9,1,2,1)]
    for t in th:
        t0=time.time();a=render(t,cam,inst,1280,720,2);save(a,f"{out}_{t}.png");print("DONE",t,round(time.time()-t0,1),flush=True)
