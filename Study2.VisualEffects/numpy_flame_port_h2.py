import numpy as np
from PIL import Image
from scipy import ndimage as ndi
KIT='/tmp/claude-0/-home-claude/4b9dd8a8-1a28-5130-8664-65f64fecfd99/scratchpad/kit/heat_mask_kit/'
def mod289(x): return x-np.floor(x*(1/289.0))*289.0
def permute(x): return mod289(x*x*34.0+x)
def snoise(vx,vy):
    C=(0.211324865405187,0.366025403784439,-0.577350269189626,0.024390243902439)
    s=(vx+vy)*C[1]; ix=np.floor(vx+s); iy=np.floor(vy+s); t=(ix+iy)*C[0]; x0x=vx-ix+t; x0y=vy-iy+t
    gt=x0x>x0y; i1x=np.where(gt,1.0,0.0); i1y=np.where(gt,0.0,1.0)
    x1x=x0x+C[0]-i1x; x1y=x0y+C[0]-i1y; x2x=x0x+C[2]; x2y=x0y+C[2]; ix=mod289(ix); iy=mod289(iy)
    p0=permute(permute(iy+0)+ix+0); p1=permute(permute(iy+i1y)+ix+i1x); p2=permute(permute(iy+1)+ix+1)
    g=0
    for p,xx,xy in zip((p0,p1,p2),(x0x,x1x,x2x),(x0y,x1y,x2y)):
        q=np.maximum(0.5-(xx*xx+xy*xy),0)**4; x=2*(p*C[3]-np.floor(p*C[3]))-1; h=np.abs(x)-0.5; a0=x-np.floor(x+0.5)
        g=g+q*(1.79284291400159-0.85373472095314*(a0*a0+h*h))*(a0*xx+h*xy)
    return 130*g
def getNoise(u,v,t,P):
    u=u*P['nsx']; v=v*P['nsy']; t=t*P['nst']+40
    n=snoise(u*P['n1'],v*P['n1']+t)*0.75+snoise(u*P['n2']+t,v*P['n2'])*0.25; return n*0.25+0.75
DEF=dict(nsx=1.2,nsy=1.75,nst=3.0,n1=2.0,n2=4.0)
COLS=np.array([[242,67,36],[255,131,62],[255,203,93],[255,255,129]])/255.0
STEPS=3; BG=np.array([112,128,144])/255
def bsamp(M,u,v):
    H_,W_=M.shape[:2]; x=np.clip(u*W_-0.5,0,W_-1); y=np.clip(v*H_-0.5,0,H_-1)
    x0=np.floor(x).astype(int); y0=np.floor(y).astype(int); x1=np.minimum(x0+1,W_-1); y1=np.minimum(y0+1,H_-1); fx=(x-x0)[...,None]; fy=(y-y0)[...,None]
    return M[y0,x0]*(1-fx)*(1-fy)+M[y0,x1]*fx*(1-fy)+M[y1,x0]*(1-fx)*fy+M[y1,x1]*fx*fy
def remap(M,fu,fv,v0):
    H_,W_=M.shape[:2]; xs=(np.arange(W_)+0.5)/W_; ys=(np.arange(H_)+0.5)/H_; u,v=np.meshgrid(xs,ys)
    us=0.5+(u-0.5)/fu; vs=(v-v0)/fv; out=bsamp(M,np.clip(us,0,1),np.clip(vs,0,1)); out[(us<0)|(us>1)|(vs<0)|(vs>1)]=0; return out
def load_base():
    flat=np.array(Image.open(KIT+'fireball_mask_packed.png').convert('RGB')).astype(np.float32)/255
    return remap(flat,0.6,0.88,0.06)
PN=dict(DEF); PN['nsx']=2.0; PN['nsy']=1.75/0.88
def sm(x): x=np.clip(x,0,1); return x*x*(3-2*x)
def looseness(shape,pin,free,kind='smooth'):
    H_,W_=shape; v=((np.arange(H_)+0.5)/H_)[:,None]*np.ones((1,W_)); x=(pin-v)/(pin-free)
    return sm(x) if kind=='smooth' else np.clip(x,0,1)
def pack(M,L):
    o=M.copy(); o[...,2]=L; return o
def render(M,t,strength,turb=0.4,scale=0.35,speed=0.3,W=171,H=300,P=PN):
    xs=(np.arange(W)+0.5)/W; ys=(np.arange(H)+0.5)/H; u,v=np.meshgrid(xs,ys)
    px=u*P['nsx']*scale; py=v*P['nsy']*scale; tt=t*speed+40.0
    nx=np.clip(snoise(px,py+tt),-1,1); ny=np.clip(snoise(px+17.3,py+tt*1.1+5.1),-1,1)
    L=bsamp(M,u,v)[...,2]; mu=u+strength[0]*L*nx; mv=v+strength[1]*L*ny
    m=bsamp(M,mu,mv); cut=1-m[...,0]; n=getNoise(u,v,t,P); keep=(n-cut)>=0
    d=np.clip((n-cut)/np.maximum(1-cut,1e-4),0,1)
    band=np.clip(np.floor(STEPS*(m[...,1]+turb*d*d)),0,STEPS).astype(int)
    img=np.zeros((H,W,4),np.float32); img[...,:3]=COLS[band]; img[...,3]=keep
    return img,(mu,mv),bsamp(M,u,v)[...,0]
def comx(k,r0,r1,H):
    sub=k[int(H*r0):int(H*r1)]; return (sub*np.arange(k.shape[1])[None,:]).sum()/max(sub.sum(),1)/k.shape[1]
def evaluate(M,strength,frames=50,H=300,cardw=2.0):
    W=int(round(H*cardw/3.5)); tails=[];sh=[];sm_=[];fold=[];front=[]
    for i in range(frames):
        img,(mu,mv),R0=render(M,i/25.0*10,strength,W=W,H=H); k=img[...,3]>.5
        tails.append(comx(k,0,0.45,H))
        thin=k&~ndi.binary_opening(k,structure=np.ones((3,3)))
        sh.append(thin[int(H*0.70):].sum()); sm_.append(thin[int(H*0.45):int(H*0.70)].sum())
        rows=np.where(k.any(1))[0]; front.append(rows.max()/H if len(rows) else 0)
        zone=(R0>0.01)&(R0<0.99); zone[:int(H*0.45)]=False
        det=np.gradient(mu,axis=1)*W*np.gradient(mv,axis=0)*H-np.gradient(mu,axis=0)*H*np.gradient(mv,axis=1)*W
        fold.append((det[zone]<0.1).mean() if zone.any() else 0)
    return dict(wander=100*np.std(tails)*cardw/1.2,head=np.mean(sh),mid=np.mean(sm_),fold=100*np.mean(fold),front=np.array(front))
