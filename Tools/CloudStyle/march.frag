#define PI 3.14159265
vec4 P(int i){return texelFetch(params,ivec2(i,0),0);}
vec4 I(int i,int k){return texelFetch(insts,ivec2(k,i),0);}
const float BAND=1.6;
vec4 atlas(int lib,int s,vec3 uvw){ // uvw 0..1 in the box
  vec4 a; 
  if(lib==0){float n=3.;float nz=float(textureSize(tTower,0).z)/n;uvw.z=(clamp(uvw.z,.5/nz,1.-.5/nz)+float(s))/n;a=texture(tTower,uvw);} 
  else if(lib==1){float n=3.;float nz=float(textureSize(tRaft,0).z)/n;uvw.z=(clamp(uvw.z,.5/nz,1.-.5/nz)+float(s))/n;a=texture(tRaft,uvw);} 
  else{float n=3.;float nz=float(textureSize(tShoal,0).z)/n;uvw.z=(clamp(uvw.z,.5/nz,1.-.5/nz)+float(s))/n;a=texture(tShoal,uvw);} 
  a.xyz=(a.xyz-.5)*2.*BAND; return a;}
int NI;vec3 Ldir;
// instance: row texels 0: pos xyz, scale ; 1: rot cos,sin, lib, shape ; 2: lo xyz, zscale ; 3: hi xyz, rnd
vec3 toL(int i,vec3 p){vec4 a=I(i,0),b=I(i,1);vec3 q=(p-a.xyz)/a.w;q=vec3(b.x*q.x+b.y*q.y,-b.y*q.x+b.x*q.y,q.z/I(i,2).w);return q;}
vec3 toLd(int i,vec3 d){vec4 a=I(i,0),b=I(i,1);vec3 q=d/a.w;return vec3(b.x*q.x+b.y*q.y,-b.y*q.x+b.x*q.y,q.z/I(i,2).w);}
vec3 toW(int i,vec3 n){vec4 b=I(i,1);n.z/=I(i,2).w;return normalize(vec3(b.x*n.x-b.y*n.y,b.y*n.x+b.x*n.y,n.z));}
vec2 box(vec3 ro,vec3 rd,vec3 lo,vec3 hi){vec3 iv=1./(rd+vec3(equal(rd,vec3(0)))*1e-6);vec3 a=(lo-ro)*iv,b=(hi-ro)*iv;vec3 mn=min(a,b),mx=max(a,b);return vec2(max(max(mn.x,mn.y),mn.z),min(min(mx.x,mx.y),mx.z));}
vec4 smp(int i,vec3 q){vec4 b=I(i,1);vec3 lo=I(i,2).xyz,hi=I(i,3).xyz;return atlas(int(b.z),int(b.w),(q-lo)/(hi-lo));}
float h13(vec3 p){p=fract(p*.1031);p+=dot(p,p.zyx+31.32);return fract((p.x+p.y)*p.z);}
float vn(vec3 p){vec3 i=floor(p),f=fract(p);f=f*f*(3.-2.*f);return mix(mix(mix(h13(i),h13(i+vec3(1,0,0)),f.x),mix(h13(i+vec3(0,1,0)),h13(i+vec3(1,1,0)),f.x),f.y),mix(mix(h13(i+vec3(0,0,1)),h13(i+vec3(1,0,1)),f.x),mix(h13(i+vec3(0,1,1)),h13(i+vec3(1,1,1)),f.x),f.y),f.z);}
float fbm(vec3 p){return vn(p)*.5+vn(p*2.03+7.)*.3+vn(p*4.1+3.)*.2;}
float shadow(vec3 p,int self){ // sun visibility, short penumbra
  float v=1.;
  for(int i=0;i<NI;i++){
    vec3 ro=toL(i,p),rd=toLd(i,Ldir);float k=length(rd);rd/=k;
    vec2 t=box(ro,rd,I(i,2).xyz,I(i,3).xyz);t.x=max(t.x,0.);if(t.x>=t.y)continue;
    float s=t.x+(i==self?.12:.0);
    for(int n=0;n<48&&s<t.y;n++){float d=smp(i,ro+rd*s).x; v=min(v,clamp(.5+d/(.10+.035*s),0.,1.));if(v<.01)return 0.;s+=clamp(d*.8,.06,.8);}
  }
  return v;}
vec3 grad(int i,vec3 q,float e,int ch){vec2 h=vec2(e,0);
  return normalize(vec3(smp(i,q+h.xyy)[ch]-smp(i,q-h.xyy)[ch],smp(i,q+h.yxy)[ch]-smp(i,q-h.yxy)[ch],smp(i,q+h.yyx)[ch]-smp(i,q-h.yyx)[ch])+1e-5);}
vec3 ramp(float x,float row){return texture(tRamp,vec2(clamp(x,.002,.998),row)).rgb;}
vec3 skyc(vec3 rd){float h=rd.z;vec3 c=mix(P(4).rgb,P(5).rgb,smoothstep(-.02,.16,h));c=mix(c,P(6).rgb,smoothstep(.10,.50,h));
  float s=max(dot(rd,Ldir),0.);return c;}

vec4 shade(int i,vec3 q,vec3 p,vec3 rd){
  vec4 a=smp(i,q);vec4 M=P(8),N2=P(9),LT=P(10),SH=P(11),EX=P(12),BR=P(13);
  vec3 np=toW(i,grad(i,q,.08,0)),nt=toW(i,grad(i,q,.12,1)),nm=toW(i,grad(i,q,.25,2));
  float dst=length(p-P(2).xyz);float k=smoothstep(25.,110.,dst);
  vec3 n=normalize(np*M.x+nt*M.y*mix(1.,.40,k)+nm*M.z*mix(1.,2.4,k)+vec3(0,0,M.w));
  float l=clamp((dot(n,Ldir)+N2.x)/(1.+N2.x),0.,1.);
  float tuft=smoothstep(-.10,.16,a.y-a.x);
  float hollow=smoothstep(-.30,.42,a.z-a.x);
  // the border of light and shade is torn along the puffs: own threshold per puff + brush noise (leaf threshold of the trees)
  float br=fbm(q*BR.x+I(i,3).w*11.)-.5,br2=fbm(q*BR.x*3.1+4.)-.5;
  float j=((a.w-.5)*N2.z+br2*BR.z)*mix(1.,.25,k)+br*BR.y*mix(1.,.6,k);N2.w*=mix(1.,2.6,k);EX.w*=mix(1.,1.8,k);EX.y*=1.-.7*k;
  float open=smoothstep(.10,.85,hollow*.55+.45*clamp(nm.z*.5+.5,0.,1.));
  float e=l*mix(1.,open,EX.x)*mix(1.,tuft,EX.y)+j;
  float face=smoothstep(N2.y-N2.w,N2.y+N2.w,e);
  float sh=shadow(p+n*.04,i);sh=smoothstep(.5-EX.w,.5+EX.w,sh+j*BR.w);
  float lit=face*mix(1.,sh,EX.z);
  float TL=mix(LT.x,LT.y,smoothstep(.45,1.,l+ (tuft-.5)*.12+br2*.10));
  float amb=clamp((n.z*.5+.5)*mix(.55,1.,hollow)+j*.35+(tuft-.5)*.08,0.,1.);
  float two=smoothstep(.38,.56,amb);amb=mix(amb,two,LT.w);
  float tow=max(dot(rd,Ldir),0.);
  float TS=mix(SH.x,SH.y,amb)+SH.z*amb*tow;
  float T=mix(TS,TL,lit);
  float fr=pow(1.-abs(dot(nt,rd)),3.);
  T+=SH.w*pow(tow,4.)*fr*(1.-lit);
  return vec4(T,lit,l,amb);}
void main(){
  vec2 uv=(gl_FragCoord.xy+P(0).zw)/P(0).xy;
  vec4 C=P(1);vec4 cp=P(2);
  vec2 s=(uv-.5)*2.;vec3 d=vec3(s.x*C.x,1.,s.y*C.x*C.y+C.z*2.*C.x);
  float sp=sin(C.w),cpz=cos(C.w);d=vec3(d.x,cpz*d.y-sp*d.z,sp*d.y+cpz*d.z);vec3 rd=normalize(d),ro=cp.xyz;
  float yaw=cp.w;rd.xy=vec2(cos(yaw)*rd.x-sin(yaw)*rd.y,sin(yaw)*rd.x+cos(yaw)*rd.y);
  Ldir=normalize(P(3).xyz);NI=int(P(3).w);
  float px=C.x*2./P(0).x;
  int ids[64];float t0s[64],t1s[64];int cnt=0;
  for(int i=0;i<NI&&cnt<64;i++){vec3 lo=toL(i,ro),ld=toLd(i,rd);vec2 t=box(lo,ld,I(i,2).xyz,I(i,3).xyz);t.x=max(t.x,0.);if(t.x<t.y){
     int k=cnt;while(k>0&&t0s[k-1]>t.x){ids[k]=ids[k-1];t0s[k]=t0s[k-1];t1s[k]=t1s[k-1];k--;}
     ids[k]=i;t0s[k]=t.x;t1s[k]=t.y;cnt++;}}
  // per interval: first hit, or the closest pass (feathered rim)
  float ht[64];float hd[64];
  for(int k=0;k<cnt;k++){
    int i=ids[k];vec3 lo=toL(i,ro),ld=toLd(i,rd);float kl=length(ld),t=t0s[k];float bd=1e3,bt=-1.;ht[k]=1e8;hd[k]=1e3;
    for(int n=0;n<180&&t<t1s[k];n++){
      vec3 q=lo+ld*t;float dl=smp(i,q).x;if(dl<bd){bd=dl;bt=t;}
      if(dl/kl<t*px*.3){bd=0.;bt=t;break;}
      t+=clamp(dl/kl*.8,t*px*.3,3.);
    }
    ht[k]=bt;hd[k]=bd;
  }
  vec3 sky=skyc(rd);vec3 col=vec3(0);float Tr=1.;float aout=0.;bool used[64];for(int k=0;k<cnt;k++)used[k]=false;float lit0=0.;
  for(int lay=0;lay<14;lay++){
    int b=-1;float bt=1e8;for(int k=0;k<cnt;k++)if(!used[k]&&hd[k]<.30&&ht[k]<bt&&ht[k]>0.){bt=ht[k];b=k;}
    if(b<0)break;used[b]=true;int i=ids[b];
    vec3 p=ro+rd*bt;vec3 q=toL(i,p);
    float nz=fbm(q*2.6+I(i,3).w*9.),nz2=fbm(q*7.+2.);
    vec3 nm=toW(i,grad(i,q,.25,2));
    float side=smoothstep(.15,-.55,dot(nm,Ldir))*.8+smoothstep(.1,-.7,nm.z)*.6; // shade side and underside lose their edge
    float w=max(mix(P(14).x,P(14).y,clamp(side,0.,1.))*(.25+1.5*nz*nz2*2.),bt*px*.8);
    float al=1.-smoothstep(0.,w,hd[b]);
    if(al<.004)continue;
    vec4 s4=shade(i,q,p,rd);
    vec3 cc=ramp(s4.x,P(7).x);
    // foot: flat base thins out in torn strokes
    bool sea=I(i,1).z==2.;
    if(!sea){float f=smoothstep(P(14).z*-.1,P(14).z,q.z+(nz-.5)*P(14).z*2.2+(nz2-.5)*.25);al*=mix(1.,f,P(7).w);}
    float fog=(1.-exp(-bt/P(7).y))*P(7).z;
    vec3 hz=skyc(normalize(vec3(rd.xy,max(rd.z,0.)*.4+.0)));
    cc=mix(cc,hz,fog);
    col+=Tr*al*cc;Tr*=1.-al;if(Tr<.01)break;
  }
  outC=vec4(col+Tr*sky,1.-Tr);
}
