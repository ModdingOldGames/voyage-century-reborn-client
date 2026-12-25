
from gen import *
OV=30   # overhang around the window in ref px
def compose(name,w,h,C,base,ba,seed,gain=1.):
    rgb,m=carved(C,seed,gain=gain); sh=shadow(m,4,6,4,.8); b,a=over(base,ba,np.zeros_like(base),sh*np.clip(ba+.55,0,1)); b,a=over(b,a,rgb,m); save(name,b,a)
def embed(rgb,a,w,h,part):   # a frame part on the overhang canvas
    R=np.zeros((int(h*K),int(w*K),3)); Al=np.zeros(R.shape[:2]); return R,Al
R_IRON=look(R_GOLD*np.array([.60,.62,.80])*.7+20,np.linspace(0,1,64))
def shell(C,x,y,ang,ln,w,n=7,spread=78,lift=1.):   # scallop: round-ended rays, a scroll at each side
    for i in sorted(range(n),key=lambda i:-abs(i-(n-1)/2)):
        f=(i-(n-1)/2)/((n-1)/2); a=np.radians(ang+f*spread); l=ln*(1-.30*abs(f)**1.6); p=[(x+l*t*np.cos(a),y+l*t*np.sin(a)) for t in np.linspace(.12,1,40)]
        C.strand(p,np.linspace(w*.22,w*(1-.22*abs(f)),40),3,lift+(1-abs(f))*w*.35,.8)
def clamp(R,Al,y,h,s):
    n=int(h*K); 
    for left in(True,False):
        w=RAIL+1.5; W=int(w*K); yy,xx=np.mgrid[:n,:W]/K+.5/K; q=xx if left else w-xx
        hh=(np.interp(q,[0,1.5,5,11,14,18.5],[0,2.4,3.6,2.8,2.,1.2])+np.interp(np.minimum(yy,h-yy),[0,.8,1.6,2.3],[0,1.3,1.4,.7]))*K; nail=np.clip(1-((q-7)**2+(yy-h/2)**2)/2.4,0,1); hh+=np.sqrt(nail)*1.5*K
        d,sp=light(hh+.15*noise(n,W,4,4,70),.9); rgb=look(R_IRON,.05+.75*d+.35*sp-.3*ao(hh,4)); t=np.minimum(np.minimum(yy,h-yy),q); rgb*=np.clip(t/.5,0,1)[...,None]
        x0=int((OV-1)*K) if left else int((OV+W0+1)*K)-W; Y0=int(y*K); 
        for dy in range(1,9):
            yy2=Y0+n+dy-1
            if yy2<R.shape[0]: R[yy2,x0:x0+W]*=.45+.06*dy
        R[Y0:Y0+n,x0:x0+W]=rgb; Al[Y0:Y0+n,x0:x0+W]=1
def cap(v,bottom=False,H=150,middle=True):
    # a cap = the whole top (or bottom) end of the window: corners and centre piece at fixed size
    full,fa,t=frame(W0,400,3 if not bottom else 5); n=int((H-OV)*K); fr=full[:n] if not bottom else full[-n:]; fa=fa[:n] if not bottom else fa[-n:]
    R=np.zeros((H*K,(W0+2*OV)*K,3)); Al=np.zeros(R.shape[:2]); y0=OV*K if not bottom else 0
    R[y0:y0+n,OV*K:(OV+W0)*K]=fr; Al[y0:y0+n,OV*K:(OV+W0)*K]=fa
    clamp(R,Al,(H-10 if not bottom else 1),9,1)
    C=Carve(W0+2*OV,H); x=OV; 
    def Y(y): return OV+y if not bottom else H-OV-y
    s=1 if not bottom else -1
    def vol(st,c1,cx,cy,R_,a0,turns,dr,w,**k): volute(C,(x+st[0],Y(st[1])),(x+c1[0],Y(c1[1])),x+cx,Y(cy),R_,a0*s,turns,dr*s,w,**k)
    def lf(px,py,ang,*a,**k): leaf(C,x+px,Y(py),ang*s,*a,**k)
    mid=W0/2
    if v=='plain':
        vol((7,40),(5,20),19,14,10,180,1.35,1,2.6); vol((9,58),(9,48),7,38,5.5,20,1.1,-1,1.8)
        vol((52,6),(40,3),30,8,6.5,-60,1.2,1,2.0,lift=.3); lf(8,8,-135+0,9,2.6,n=3,spread=50,lift=1)
        for px in((mid,) if middle else ()): 
            vol((px-3,8),(px-14,2),px-24,8,6,-70,1.2,-1,2.1); vol((px-20,12),(px-34,14),px-42,8,4.2,60,1.1,1,1.6)
            if not bottom: shell(C,x+px,Y(13),-90,14,3.0,n=7,spread=78,lift=1.2)
            else: shell(C,x+px,Y(3),90,8,2.0,n=5,spread=70,lift=1)
    else:
        # corner: big outward volute, runner along the rail, runner down the side, acanthus over the joint
        z=1. if not bottom else .74
        vol((74,9),(52,-6*z),18,5+4*(1-z),17*z,-20,1.55,-1,4.6*z,lift=.6)
        vol((9,86),(-7,60),5,30,13*z,75,1.5,1,3.9,lift=.4)
        vol((60,10),(82,20),98,8,8.5,95,1.35,-1,2.9); vol((92,3),(116,-6),128,8,6,-95,1.25,1,2.2); vol((122,12),(142,18),152,9,4.4,95,1.1,-1,1.6)
        vol((10,72),(20,92),8,106,8,-5,1.35,1,2.8)
        shell(C,x+25,Y(25),-135*s,30*z,6.0*z,n=7,spread=70,lift=2.4); lf(64,9,8,24,3.6,n=5,spread=42,curl=40,lift=1.5); lf(9,76,96 if not bottom else 96,20,3.3,n=5,spread=42,curl=40,lift=1.5)
        C.ball(x+24,Y(24),4.4,5.5)
        # centre piece
        b=1. if not bottom else .62
        vol((mid-6,10),(mid-30,-10*b),mid-38,4,13*b,-55,1.5,-1,4.0*b,lift=.8); vol((mid-34,14),(mid-62,22),mid-72,8,8*b+1,85,1.35,1,2.9*b); vol((mid-66,3),(mid-88,-3),mid-98,9,5.5,-80,1.2,-1,2.0)
        lf(mid-50,9,186,24*b,3.4*b,n=5,spread=40,curl=40,lift=1.4)
        shell(C,x+mid,Y(15),-90*s,38*b,6.6*b,n=9,spread=82,lift=3.0); C.ball(x+mid,Y(14),4.6*b,6.5)
    C.mirror(); compose(('bot_' if bottom else 'top_')+v+('' if middle else 'b'),0,0,C,R,Al,60,gain=1.0)
def side(v,h=192):
    rgb,a,t=frame(W0,h,3,verttile=h); C=Carve(W0,h*3); n=48 if v=='plain' else 48
    y0=h
    if v!='plain':
        ts=np.linspace(-h/n,2*h/n+2,900); C.strand(np.stack([6.6+2.9*np.sin(ts*2*np.pi),h+ts*n],1),np.full(900,1.5),0,0,.8)
        for i in range(-2,int(2*h/n)+2):
            y=h+i*n
            for q,sx in((.25,-1),(.75,1)):
                cy=y+q*n+6; cx=6.6+sx*1.3; volute(C,(6.6-sx*2.5,cy-13),(6.6-sx*5,cy-6),cx,cy,3.6,90-sx*90 if 0 else (180 if sx>0 else 0),1.0,-sx,1.35,ribs=0); leaf(C,6.6-sx*1.0,cy+5,90+sx*28,8.5,1.7,n=3,spread=36,lift=.3)
    H=C.H[h*K:2*h*K]; C2=Carve(W0,h); C2.H=np.maximum(H,H[:,::-1])
    if v!='plain':
        rg,m=carved(C2,61); 
        sh=shadow(m,3,4,3,.75); rgb=rgb*(1-sh*a)[...,None]; rgb,a=over(rgb,a,rg,m*a)
    else:
        # engraved line with a small lozenge every 48
        yy,xx=np.mgrid[:rgb.shape[0],:rgb.shape[1]]/K; q=np.minimum(xx,W0-xx); g=np.exp(-((q-6.6)/.35)**2)*(np.abs((yy%n)-n/2)>5); z=np.abs(q-6.6)/2.4+np.abs((yy%n)-n/2)/4.2; e=np.exp(-((z-1)/.16)**2)+g; rgb=rgb*(1-.55*np.clip(e,0,1))[...,None]+18*np.clip(np.roll(np.roll(e,3,0),3,1)-e,0,1)[...,None]*np.array([1.6,1.2,.7])
    save('side_'+v,rgb,a)
def name(v,w=356,h=46):
    H=int(h*K);W=int(w*K); yy,xx=np.mgrid[:H,:W]/K+.5/K; e=np.minimum(xx,w-xx); ry=h/2-3-(3.2*np.clip(1-e/26,0,1)**2 if v=='plain' else 0); t=np.minimum(ry-np.abs(yy-h/2),e-(3 if v=='plain' else 12)); g=grain(H,W,41)
    hh=np.interp(t,[0,.8,2.2,3,3.8,5,8],[0,1.6,2.4,2.2,1.2,2.2,2.6])*K; d,sp=light(hh+.3*g,.9); rgb=look(R_BEAM,.16+.62*d+.14*g-.3*ao(hh,5)); ln=np.exp(-((t-3.7)/.5)**2); rgb=rgb*(1-ln[...,None])+look(R_GOLD,.2+.7*d)*ln[...,None]
    a=np.clip(t*K/1.2+.4,0,1); rgb*=np.clip(t/.7,0,1)[...,None]
    C=Carve(w,h); 
    if v=='rich':
        volute(C,(30,h-5),(18,h-1),12,h-15,9,60,1.35,1,3.0,lift=1.2); volute(C,(30,5),(18,1),12,15,9,-60,1.35,-1,3.0,lift=1.2); shell(C,18,h/2,0,19,3.9,n=5,spread=46,lift=1.6); C.ball(16,h/2,2.8,3)
    else:
        for x0 in(9,): C.ball(x0,h/2,2.2,1)
    C.mirror(); r2,m=carved(C,42); sh=shadow(m,3,5,3,.8); b,a2=over(rgb,a,np.zeros_like(rgb),sh*np.clip(a+.4,0,1)); b,a2=over(b,a2,r2,m); save('name_'+v,b,a2)
def gilt():
    C=Carve(40,40); volute(C,(39,2.6),(26,1),12,8.5,6,-70,1.3,-1,1.7); volute(C,(2.6,39),(1,26),8.5,12,6,160,1.3,1,1.7); leaf(C,3,3,45,14,2.2,n=3,spread=40,lift=.8); r2,m=carved(C,43,R_GOLD*.93); sh=shadow(m,2,3,2,.5); b,a=over(np.zeros_like(r2),sh,r2,m); save('gilt',b,a)
def run():
    name('plain');name('rich');gilt()
    for v in('plain','rich'): cap(v); cap(v,True); side(v)
