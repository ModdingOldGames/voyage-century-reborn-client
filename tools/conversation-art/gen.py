"""The wooden parts of the talk and shop windows, drawn from curves and noise. No 0.70 pixel is in them: only colour ramps
are measured from the player's own 0.70 client.

    VCO_CLIENT_PATH=<0.70 voyage folder> CONV_ART_WORK=<an empty folder outside the repository>
    python read_ramps.py; python gen.py; python carv.py; python plain.py; python export.py

read_ramps.py unpacks interface textures into CONV_ART_WORK: 0.70 material, never commit it. export.py writes
Assets/OpenVCO/Resources/OpenVCO/Conversation (or CONV_ART_OUT). Needs numpy, scipy, Pillow."""
# Draws the wooden window parts from nothing but curves and noise. Only colour ramps are measured from the 0.70 art.
import numpy as np, sys, os
from PIL import Image
from scipy.spatial import cKDTree
from scipy.ndimage import gaussian_filter as G, zoom
K=4; A=(os.environ['CONV_ART_WORK']+'/art/'); O=(os.environ['CONV_ART_WORK']+'/out/'); os.makedirs(O,exist_ok=True)
rng=np.random.default_rng(7)
def ramp(name,box,lo=1,hi=99.5,n=64):
    a=np.asarray(Image.open(A+name+'.png').crop(box)).astype(float).reshape(-1,4); a=a[a[:,3]>200][:,:3]
    l=a@[.3,.59,.11]; q=np.percentile(l,np.linspace(lo,hi,n)); r=[]
    for v in q:
        w=np.exp(-((l-v)/4)**2); r.append((a*w[:,None]).sum(0)/w.sum())
    r=np.array(r); return np.stack([np.convolve(np.pad(r[:,c],3,'edge'),np.ones(7)/7,'valid') for c in range(3)],1)
R_SCROLL=ramp('part003',(18,255,58,292)); R_BEAM=ramp('loginjm2',(500,40,511,460)); R_PLANK=ramp('part1',(372,8,484,36)); R_BEAM=R_BEAM*np.array([1.06,.965,1.02]); R_GOLD=ramp('LoginInServerList',(300,5,500,60),6,99.7)
R_HULL=ramp('main',(355,210,378,254))
def look(r,v):
    v=np.clip(v,0,1)*(len(r)-1); i=np.minimum(v.astype(int),len(r)-2); f=(v-i)[...,None]; return r[i]*(1-f)+r[i+1]*f
def noise(h,w,sx,sy,seed=0,p=1.0):  # periodic, smoothed by sx/sy pixels, unit deviation
    g=np.random.default_rng(seed).normal(size=(h,w)); fy=np.fft.fftfreq(h)[:,None]; fx=np.fft.fftfreq(w)[None]
    f=np.exp(-2*(np.pi**2)*((fx*sx)**2+(fy*sy)**2)); n=np.fft.ifft2(np.fft.fft2(g)*f).real; return n/n.std()
def grain(h,w,seed,vert=False):     # long fibres, darker pores and a few cracks; periodic
    if vert: return grain(w,h,seed).T
    n=.5*noise(h,w,60*K/4,1.1*K/4*1.6,seed)+.45*noise(h,w,110*K/4,5*K/4,seed+1)+.25*noise(h,w,14,.8,seed+2)+.35*noise(h,w,90,16,seed+3)
    c=noise(h,w,52*K/4,1.5,seed+4); n=n+.45*noise(h,w,34,.7,seed+5)-2.3*np.clip(c-1.55,0,1.1)
    wv=(5*noise(h,w,150,26,seed+6)+2.2*noise(h,w,50,14,seed+7)).round().astype(int); yy,xx=np.mgrid[:h,:w]; return n[(yy+wv)%h,xx]   # slightly wavy fibres
L=np.array([-.52,-.66,.54]); L/=np.linalg.norm(L)
def light(H,s=1.0):
    gy,gx=np.gradient(H); n=np.stack([-gx*s,-gy*s,np.ones_like(H)],-1); n/=np.linalg.norm(n,axis=-1,keepdims=True)
    d=np.clip(n@L,0,1); hv=L+np.array([0,0,1]); hv/=np.linalg.norm(hv); return d, np.clip(n@hv,0,1)**22
def ao(H,r=5): return np.clip((G(H,r)-H)/(r*.9),0,1)
def save(n,rgb,a=None):
    rgb=np.clip(rgb,0,255); 
    if a is not None: rgb=np.dstack([rgb,np.clip(a,0,1)*255])
    Image.fromarray(rgb.astype('uint8')).save(O+n+'.png'); print(n,rgb.shape[1]/K,rgb.shape[0]/K)
class Carve:
    def __init__(s,w,h): s.H=np.zeros((int(h*K),int(w*K))); s.h,s.w=s.H.shape; s.id=np.zeros_like(s.H); s.n=0
    def strand(s,p,r,ribs=2,lift=0.,flat=.75):
        p=np.asarray(p,float)*K; r=np.asarray(r,float)*K; s.n+=1
        seg=np.r_[0,np.cumsum(np.hypot(*np.diff(p,axis=0).T))]; m=max(int(seg[-1]/.6),8); t=np.linspace(0,seg[-1],m)
        P=np.stack([np.interp(t,seg,p[:,0]),np.interp(t,seg,p[:,1])],1); Rr=np.interp(t,seg,r); T=np.gradient(P,axis=0); T/=np.linalg.norm(T,axis=1,keepdims=True)+1e-9
        M=Rr.max()+2; x0,y0=np.maximum(np.floor(P.min(0)-M),0).astype(int); x1,y1=np.ceil(P.max(0)+M).astype(int); x1=min(x1,s.w); y1=min(y1,s.h)
        if x1<=x0 or y1<=y0: return
        yy,xx=np.mgrid[y0:y1,x0:x1]; q=np.stack([xx.ravel(),yy.ravel()],1).astype(float); d,i=cKDTree(P).query(q,distance_upper_bound=M); ok=np.isfinite(d); i=np.where(ok,i,0)
        rr=Rr[i]; u=np.where(ok,d/np.maximum(rr,.3),9); v=q-P[i]; sg=np.sign(T[i][:,0]*v[:,1]-T[i][:,1]*v[:,0]); us=u*sg
        dome=np.sqrt(np.clip(1-u*u,0,1)); groove=(np.cos(us*np.pi*ribs*1.0)*.5+.5) if ribs else 1
        if ribs: groove=1-.42*np.abs(np.sin(us*np.pi*ribs/2+(.0 if ribs%2 else np.pi/2)))**6*(rr>1.4*K/2)
        h=(lift*K+rr*flat*dome*groove)*(u<1); h=h.reshape(yy.shape); sub=s.H[y0:y1,x0:x1]; w=h>sub; sub[w]=h[w]; s.id[y0:y1,x0:x1][w]=s.n
    def ball(s,x,y,r,lift=0.):
        yy,xx=np.mgrid[:s.h,:s.w]; d=((xx/K-x)**2+(yy/K-y)**2)/r**2; h=np.where(d<1,lift*K+r*K*.9*np.sqrt(np.clip(1-d,0,1)),0); s.H=np.maximum(s.H,h)
    def mirror(s): s.H=np.maximum(s.H,s.H[:,::-1])
def bez(a,b,c,d,n=60):
    t=np.linspace(0,1,n)[:,None]; a,b,c,d=map(np.array,(a,b,c,d)); return (1-t)**3*a+3*(1-t)**2*t*b+3*(1-t)*t*t*c+t**3*d
def spiral(cx,cy,R,a0,turns,dr,r_end=.16,n=160):
    t=np.linspace(0,1,n); a=np.radians(a0)+dr*t*turns*2*np.pi; r=R*(1-(1-r_end)*t**.82); return np.stack([cx+r*np.cos(a),cy+r*np.sin(a)],1)
def taper(n,a,m,b,k=.35): t=np.linspace(0,1,n); return np.where(t<k,a+(m-a)*np.sin(t/k*np.pi/2),b+(m-b)*np.cos((t-k)/(1-k)*np.pi/2))
def volute(C,start,c1,cx,cy,R,a0,turns,dr,w,lift=0,ribs=3,w0=.5):
    s=spiral(cx,cy,R,a0,turns,dr); d=(s[1]-s[0]); d/=np.linalg.norm(d); L0=np.hypot(s[0][0]-start[0],s[0][1]-start[1])*.45
    lead=bez(start,c1,tuple(s[0]-d*L0),tuple(s[0])); p=np.vstack([lead[:-1],s]); C.strand(p,taper(len(p),w*w0,w,w*.34,.4),ribs,lift); C.ball(*s[-1],w*.95,lift+w*.25)
def leaf(C,x,y,ang,ln,w,n=5,spread=62,curl=30,lift=0,ribs=2):
    o=sorted(range(n),key=lambda i:-abs(i-(n-1)/2))
    for i in o:
        f=(i-(n-1)/2)/((n-1)/2) if n>1 else 0; a=np.radians(ang+f*spread); l=ln*(1-.42*abs(f)**1.3); a2=a+np.radians(curl*f)
        p0=(x,y); p1=(x+l*.35*np.cos(np.radians(ang+f*spread*.4)),y+l*.35*np.sin(np.radians(ang+f*spread*.4))); p2=(x+l*.72*np.cos(a),y+l*.72*np.sin(a)); p3=(p2[0]+l*.32*np.cos(a2),p2[1]+l*.32*np.sin(a2))
        C.strand(bez(p0,p1,p2,p3),taper(60,w*.32,w*(1-.18*abs(f)),w*.5,.7),ribs,lift+(1-abs(f))*w*.7,.8)
def carved(C,seed,rp=R_SCROLL,gain=1.0):   # lit, coloured, worn carving -> rgb, alpha
    H=G(C.H,.7); m=np.clip(G((C.H>.4).astype(float),.8)*1.6-.3,0,1); g=noise(*H.shape,9,3,seed); d,sp=light(H+.25*g,1.15)
    v=.14+.80*d-.55*ao(H,4*K/4)-.35*ao(H,12)+.035*g+.05*noise(*H.shape,30,30,seed+1); v=v*gain+.35*sp
    edge=np.clip(G((C.H>.4).astype(float),2.2),0,1); v*=np.clip(edge*1.55-.45,0.1,1); return look(rp,v),m
def over(b,ba,t,ta): a=ta+ba*(1-ta); return (t*ta[...,None]+b*(ba*(1-ta))[...,None])/np.maximum(a,1e-4)[...,None],a
def shadow(m,dx=5,dy=7,s=5,k=.75): return G(np.roll(np.roll(m,dy,0),dx,1),s)*k
RAIL=17
def rail_profile(t):   # t in ref px from the outer edge -> height, gold mask
    h=np.interp(t,[0,.7,2,5,8.6,10.6,11.1,11.7,12.3,13.4,14,14.4,15.2,16,16.4,17],[0,1.6,3.3,4.3,3.6,2.2,.8,.8,2.2,2.4,1.2,.5,2.0,1.8,.4,0])*K*.8
    return h,(t>14.25)&(t<16.45)
def frame(w,h,seed,verttile=None):
    H=int(h*K);W=int(w*K); yy,xx=np.mgrid[:H,:W]/K+.5/K; dl,dr=xx,w-xx
    dt,db=(yy,h-yy) if verttile is None else (np.full_like(yy,1e3),)*2
    side=np.minimum(dl,dr); tb=np.minimum(dt,db); t=np.minimum(side,tb); vert=side<tb
    gv=grain(H if verttile is None else int(verttile*K),W,seed,True); gv=np.resize(gv,(H,W)) if verttile is None else gv; gh=grain(H,W,seed+9)
    g=np.where(vert,gv,gh); hh,gold=rail_profile(t); wob=.55*K*.25*g; d,sp=light(hh+np.where(gold,0,wob),.9)
    wear=np.clip(noise(H,W,26,26,seed+20)-.3,0,1.5)*np.exp(-((t-3.2)/1.6)**2)
    v=.16+.78*d+.17*g+.24*wear-.3*ao(hh,6); v*=np.clip(t/1.3,0.05,1)
    rgb=look(R_BEAM,v); gn=noise(H,W,10,10,seed+30); go=look(R_GOLD,.15+.72*d+.09*gn+.3*sp); rgb=np.where(gold[...,None],go,rgb)
    inside=t>=RAIL
    # mitre joint
    if verttile is None:
        j=np.exp(-((side-tb)*K/1.6)**2)*(t<14); rgb*=(1-.6*j)[...,None]
    return rgb,np.where(inside,0,1.).astype(float),t
def board(n,w,h,state='n',seed=0,plank=False):
    H=int(h*K);W=int(w*K); yy,xx=np.mgrid[:H,:W]/K+.5/K; cut=4.5
    ed=np.minimum(np.minimum(xx,w-xx),np.minimum(yy,h-yy)); cor=(np.minimum(xx,w-xx)+np.minimum(yy,h-yy)-cut)/1.414; t=np.minimum(ed,cor)
    g=grain(H,W,seed); hh=np.interp(t,[0,.5,1.2,2,2.5,3.1,4.6,6],[0,1.1,1.5,1.1,.5,.5,1.8,2.1])*K; 
    if state=='p': hh=np.interp(t,[0,.5,1.2,2,2.5,4.6,6.5],[0,1.1,1.5,1.1,.7,-.2,-.5])*K
    d,sp=light(hh+.2*g,.85); gold=(t>.45)&(t<2.2); gn=noise(H,W,10,10,seed+3)
    dome=np.exp(-(((xx-w/2)/(w*.44))**4+((yy-h*.5)/(h*.40))**4))
    v={'n':.10+.50*d,'h':.22+.55*d+.30*dome,'p':.08+.45*d+.22*dome,'g':.06+.40*d}[state]+(.085 if state!='g' else .06)*g-.25*ao(hh,5)
    rp=R_BEAM if state in'hp' else R_HULL*.5+R_BEAM*.32; rgb=look(rp,v); go=look(R_GOLD,(.02 if state in'ng' else .28)+.62*d+.1*gn+.25*sp*(state=='h'))
    if state in 'n': go*=.82
    rgb=np.where(gold[...,None],go,rgb)
    if state=='g': l=(rgb@[.3,.59,.11])[...,None]; rgb=(l*.8+rgb*.2)*.72
    a=np.clip(t*K/1.2+.4,0,1); rgb*=np.clip(t/.55,0,1)[...,None]*.95+.05; save(n,rgb,a)
def plate(n,state,s=24):
    W=int(s*K); yy,xx=np.mgrid[:W,:W]/K+.5/K; x=np.abs(xx-s/2);y=np.abs(yy-s/2); t=np.minimum(s/2-np.maximum(x,y),(s/2*1.45-(x+y))/1.414)
    hh=np.interp(t,[0,.8,1.8,2.6,3.4,5],[0,1.5,1.7,.5,.6,.9])*K; g=noise(W,W,7,5,5); d,sp=light(hh+.12*g,1)
    v={'n':.40+.66*d,'h':.50+.76*d,'p':.26+.6*d,'g':.08+.5*d}[state]+.03*g+.3*sp-.3*ao(hh,5); rgb=np.where((t>3)[...,None],look(R_PLANK,.05+.5*d+.04*g+(.25 if state=='h' else 0)),look(R_GOLD if state!='n' else R_GOLD*.6+R_SCROLL*.4,v))
    if state=='g': rgb=(rgb@[.3,.59,.11])[...,None]*np.array([.62,.6,.56])
    for sx in(-1,1):   # two small nails
        dd=np.hypot(xx-s/2-sx*0,yy-s/2-sx*8.6)
    save(n,rgb*np.clip(t/.6,0,1)[...,None],np.clip(t*K/1.2+.3,0,1))
def panel(n,w,h,seed,dark=1.):   # tiling dark planks behind everything
    H=int(h*K);W=int(w*K); g=grain(H,W,seed); y=np.arange(H)/K; ph=h/round(h/21); j=np.minimum(y%ph,ph-y%ph); g=g+np.repeat(np.random.default_rng(seed).normal(0,.35,int(round(h/ph))),int(np.ceil(H/round(h/ph))))[:H,None]
    d,_=light(1.0*g+np.interp(j,[0,1.1],[-3,0])[:,None],.8); v=.05+.5*d+.12*g-.35*np.exp(-(j/.55)**2)[:,None]; save(n,look(R_PLANK,v)*dark)
def paper(n,w,h,seed):   # light, tiles downwards
    H=int(h*K);W=int(w*K); a=noise(H,W,95,95,seed)*.5+noise(H,W,34,34,seed+1)*.3; f=noise(H,W,5,1.2,seed+2)*.5+noise(H,W,1.2,5,seed+3)*.5; f2=noise(H,W,.8,.8,seed+4)
    base=np.array([235,213,168.]); v=1+.022*a+.013*f+.008*f2; rgb=base*v[...,None]; st=np.clip(noise(H,W,60,60,seed+5)-1.3,0,1)*.07; save(n,rgb)
def bar():
    w=13;h=96; H=h*K;W=w*K; xx=(np.mgrid[:H,:W][1]+.5)/K; g=grain(H,400,77,True)[:,:W]; hh=np.interp(np.minimum(xx,w-xx),[0,.7,1.5,2.4,4],[0,1.3,1.2,-.6,-1.2])*K; d,_=light(hh+.2*g,.9); save('track',look(R_PLANK,.05+.55*d+.09*g))
    for h2 in(60,90,120,150):
        H=h2*K;w2=9.5;W=int(w2*K); yy,xx=np.mgrid[:H,:W]/K+.5/K; t=np.minimum(np.minimum(xx,w2-xx),np.minimum(yy,h2-yy)); g=grain(H,400,78,True)[:,40:40+W]; hh=np.interp(t,[0,1,2.6,4.7],[0,1.8,2.9,3.3])*K
        for k in(-1,0,1): hh-=np.exp(-((yy-h2/2-k*4)/.7)**2)*1.1*K*(t>1.5)
        d,sp=light(hh+.25*g,.9); save('thumb%d'%h2,look(R_BEAM,.3+.8*d+.12*g)*np.clip(t/.5,0,1)[...,None],np.clip(t*K+.2,0,1))
def close(n,st):
    s=26; W=s*K; yy,xx=np.mgrid[:W,:W]/K+.5/K; x=np.abs(xx-s/2);y=np.abs(yy-s/2); t=np.minimum(s/2-np.maximum(x,y),(s/2*1.62-(x+y))/1.414); g=grain(W,W,91)
    hh=np.interp(t,[0,.6,1.6,2.4,3,5],[0,1.2,1.7,.8,.6,1.6])*K; d1=np.abs((xx-s/2)-(yy-s/2))/1.414;d2=np.abs((xx-s/2)+(yy-s/2))/1.414; r=np.hypot(xx-s/2,yy-s/2); c=np.minimum(d1,d2); w=1.75*(1-.0*r); X=np.clip(1-(c/w)**2,0,1)*(r<8.2)
    H=hh+np.sqrt(X)*2.2*K; d,sp=light(H+.2*g,.85); rgb=look(R_BEAM,(.05 if st=='n' else .25)+.5*d+.08*g); go=look(R_GOLD,.1+.7*d); rgb=np.where(((t>.5)&(t<2.1))[...,None],go,rgb)
    red=np.array([[70,8,4],[150,28,14],[214,70,30],[255,170,100.]]); rgb=np.where((X>.02)[...,None],look(red,.1+.8*d+.4*sp),rgb*(1-.5*np.exp(-np.clip(c-w,0,9)**2/.8)*(r<8.6))[...,None]); save(n,rgb*np.clip(t/.5,0,1)[...,None],np.clip(t*K+.2,0,1))
W0=496
if __name__=='__main__':
    want=sys.argv[1:]
    def go(n): return not want or n in want
    if go('small'):
        for s in'nhpg':
            board('b_full_'+s,458,34,s,11); board('b_full2_'+s,458,50,s,15); board('b_half_'+s,226,36,s,12); plate('pl_'+s,s)
        panel('panel',462,168,31); paper('paper',462,256,41); bar(); close('close_n','n'); close('close_h','h')
    if go('frame'):
        import carv; carv.run()
