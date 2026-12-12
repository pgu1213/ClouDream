import json,sys
pal=json.load(open('pal.json'))
def v(x): return ','.join('%.4f'%a for a in x)
def sc(x,k): return [a*k for a in x]
G="GLOBAL _Sigma=40;_Soft=0.05;_MaxSteps=256;_MinStep=0.03;_AmbK=1.5;_FlipY=-1;_G=0.6;_Cell=90;_Occupancy=0.55;_SMin=1.6;_SMax=3.2;_SeaScale=40;_SeaCov=0.33;_SeaZ=0;_SeaAmp=9;_SeaPuff=1.0;_PuffSize=4.5;_PuffSize2=1.2;_BelowK=0.6;_SeaMode=1;_SeaCell=20;_SeaStretch=1.5;_SeaSquash=0.45;_UseSea=1;_UseTowers=1;_LodDist=60;_FarT=900;_Seed=0.31;_SunTaps=6;_Floor=1;_FloorZ=-10;_TanHalf=0.62;_ExtRGB=1,1,1"
TOD={
 'sunset':dict(sun='20,7',SunC=sc([1,0.62,0.30],16),AmbUp=sc(pal['Sunset']['sky_top']['lin'],1.2),AmbDn=sc([0.9,0.45,0.30],0.45),SkySun=[1,0.55,0.2],Exp=-0.6),
 'day':dict(sun='35,40',SunC=sc([1,0.96,0.88],16),AmbUp=sc(pal['Day']['sky_top']['lin'],1.6),AmbDn=sc([0.6,0.68,0.68],0.6),SkySun=[0.6,0.6,0.5],Exp=-0.6),
 'night':dict(sun='20,9',SunC=sc([0.55,0.72,1.0],5),AmbUp=sc(pal['Night']['sky_top']['lin'],1.0),AmbDn=sc([0.05,0.08,0.3],0.5),SkySun=[0.3,0.45,0.8],Exp=-0.6),
}
KEY={'sunset':'Sunset','day':'Day','night':'Night'}
VIEWS={'hor':'3.1,0,14,0,-4','among':'20,-30,10,15,5','high':'3.1,0,45,0,-16'}
def job(name,tod,view,mode=0,W=1280,H=720,extra=''):
    t=TOD[tod]; p=pal[KEY[tod]]; z=p['zones']
    s=f"name={name};view={VIEWS[view]};sun={t['sun']};W={W};H={H};_Mode={mode};_SunC={v(t['SunC'])};_AmbUp={v(t['AmbUp'])};_AmbDn={v(t['AmbDn'])};_SkyZen={v(p['sky_top']['lin'])};_SkyHor={v(p['sky_horizon']['lin'])};_SkySun={v(t['SkySun'])};_Exposure={t['Exp']}"
    s+=f";_P0={v(z['shadow_0_10']['lin'])};_P1={v(z['mid_30_50']['lin'])};_P2={v(z['light_70_90']['lin'])};_P3={v(z['lit_90_100']['lin'])};_PPos=0.1,0.4,0.8,0.97"
    if mode==2: s+=f";_Mode=1;_Ramp6=1;rampAuto=1;_P0={v(z['shadow_0_10']['lin'])};_P1={v(z['shade_10_30']['lin'])};_P2={v(z['mid_30_50']['lin'])};_P3={v(z['mid_50_70']['lin'])};_P4={v(z['light_70_90']['lin'])};_P5={v(z['lit_90_100']['lin'])}"
    else: s+=";_Ramp6=0"
    if mode==1: s+=";rampAuto=1"
    return s+(';'+extra if extra else '')
out=[G]
for a in sys.argv[1:]:
    parts=a.split(':'); name,tod,view,mode=parts[:4]; extra=parts[4] if len(parts)>4 else ''
    out.append(job(name,tod,view,int(mode),extra=extra))
open('field_jobs.txt','w').write('\n'.join(out)+'\n')
