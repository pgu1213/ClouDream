"""blender -b --factory-startup --python measure_unity.py
The same ruler on the Unity captures -> Docs/CloudArtStyle/measured_unity.json"""
import numpy as np,sys,json,os
HERE=os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0,HERE); sys.dont_write_bytecode=True
import oklab as K
from measure import load,stats
# CLOUD_CAPTURES / CLOUD_MEASURE_OUT measure another capture folder (Screenshots/LayeredClouds_Large).
S=os.path.abspath(os.environ.get("CLOUD_CAPTURES") or os.path.join(HERE,"..","..","Screenshots","LayeredClouds"))
TREE=json.load(open(os.path.join(HERE,"..","..","Docs","CloudArtStyle","measured.json")))
# view, box x0 y0 x1 y1, size divisor; towers and rafts are cut out of the A6 sky by chroma
REGION=dict(tower=("x_tower",690,310,1320,700,1),raft=("deck",1440,440,1920,650,1),sea=("hor",0,560,1920,1080,3),high=("x_can",0,420,1920,1080,3),highpose=("high",0,420,1920,1080,3))
J=os.environ.get("CLOUD_MEASURE_OUT") or os.path.join(HERE,"..","..","Docs","CloudArtStyle","measured_unity.json")
out=json.load(open(J)) if os.path.exists(J) else {}   # views that are not captured any more keep their old numbers
for k,(v,x0,y0,x1,y1,f) in REGION.items():
    if not os.path.exists(f"{S}/a6_{v}.png"): print("skip",k,v); continue
    a=load(f"{S}/a6_{v}.png")[y0:y1,x0:x1,:3]; lab=K.lab(a.reshape(-1,3)).reshape(a.shape)
    m=np.hypot(lab[...,1],lab[...,2])<.085
    if f!=1: m[:]=True
    # erode: keep the rim out
    for _ in range(3): m[1:-1,1:-1]&=m[:-2,1:-1]&m[2:,1:-1]&m[1:-1,:-2]&m[1:-1,2:]
    for th in("A6","D1","D2","D3","D4","D5"):
        c=load(f"{S}/{th.lower()}_{v}.png")[y0:y1,x0:x1,:3]; d=stats(c,m,np.sqrt(m.sum())/f); t=TREE[f"O4 {th}"]
        d["ratio"]=round(d["dL"]/t["dL"],2); d["treeMid"]=t["mid"]; d["shadeMinusTree"]=round(d["shade"][0]-t["shade"][0],3); out[f"{k} {th}"]=d
        b=d["bands"]; print("R",k,th,"ratio",d["ratio"],"mid",d["mid"],"tree",t["mid"],"lit",d["litShare"],"shade",d["shade"],"hue",d["shade"][2],"lift",d["shadeMinusTree"],"big/small",round(b[-1]/max(b[0],1e-4),2))
json.dump(out,open(J,"w"),indent=1)
