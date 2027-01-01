"""Pictures of our own for the potions, buffs, ink and sheets of the next major version (owner, 2027-01-01: "make cool icons for
the new potions and buff icons, make sure they match in game style"). Everything is modelled and painted by these two scripts;
no picture of 0.70 or BBO is read, traced or copied.

    python draw.py OUT
    blender -b --factory-startup -P model.py -- OUT [name ...]     (processor only, about 3 s a picture)
    python paint.py OUT                                            (OUT/out: 128, 64 and 32 pixels)

What makes the original's pictures (looked at beside each other, measured on the 32 pixel files):
- 32 x 32 pixels, shown at that size in bag and buff bar.
- Bag: dark navy ground, about (5,18,68) at the top, greyer and lighter below, about (50,60,95). The newer bottles throw a coloured
  spot of light to the lower right.
- Light from the upper left: one hard white gleam. Deep dark edges, strong colours, a thin dark outline, pale blue necks.
- The bottle fills the height; grade shows in handles, gold and the number of bottles.
- Buffs: one large thing, strokes of light behind it, the ground in one strong colour, often a thin gold frame.

Two commands of ours, Swift Stride and Workshop, are made here too (OWN): the owner found the old ones too smooth beside the
original. They were 64 pixels, shown smaller through smoothing copies (mipmaps); now 32 like the original, without.

Ours: round bottle = battle, square = guard, corded flask = journey, broad ship's decanter = sea. Colour and medal = effect.
Steps: fuller, and cork, then wax, then a gold stopper with handles. Buff frame: bronze = battle, silver = guard, straw = journey,
sea green = sea. Ink, paper: plain things, no glow.
"""
import sys,os,math
import numpy as np
from PIL import Image,ImageFilter,ImageDraw
from scipy import ndimage as nd
A=sys.argv[1];N=128
rng=np.random.default_rng(7)
def noise(s,ax=(1,1)):
    n=nd.gaussian_filter(rng.standard_normal((N,N)),(s*ax[0],s*ax[1]),mode='wrap'); return n/n.std()
Y,X=np.mgrid[0:N,0:N]/(N-1)
COL={'attack':(230,62,20),'accuracy':(244,178,24),'critical':(150,45,215),'defence':(30,92,225),'dodge':(176,206,226),'health':(150,48,28),'poison-ward':(52,150,40),
 'hp-recovery':(168,200,40),'sp-recovery':(236,112,140),'load':(150,88,36),'walking':(60,160,236),'gathering':(26,96,48),'crafting':(112,98,90),
 'sailors':(238,212,160),'reload':(64,128,150),'turning':(36,52,150),'sight':(130,220,214),'healing':(214,20,26),'sp':(30,180,140)}
KIND=lambda n:n[5:] if n.startswith('buff-') else n.rsplit('-',1)[0]
def load(f,scale=1,dx=0,dy=0):
    a=Image.open(f).convert('RGBA'); s=int(N*scale); a=a.resize((s,s),Image.LANCZOS); c=Image.new('RGBA',(N,N),(0,0,0,0)); c.paste(a,((N-s)//2+dx,(N-s)//2+dy)); a=np.asarray(c).astype(float)/255
    return a[...,:3],a[...,3]
def brush(rgb,al,k=.5):   # a dabbed look: small strokes that follow the form, harder lights and darks
    lum=rgb@[.3,.59,.11]; gy,gx=np.gradient(nd.gaussian_filter(lum,2)); o=rgb.copy()
    med=np.stack([nd.median_filter(rgb[...,i],size=5) for i in range(3)],-1); o=o*(1-k)+med*k
    st=noise(1.5,(1,1)); ed=nd.gaussian_filter(al,5); o*=(1+.05*st)[...,None]*(1-.38*np.clip(1-ed,0,.5)*2*al)[...,None]
    l=(o@[.3,.59,.11])[...,None]; o=l+(o-l)*1.18                       # colour
    o=np.clip(o,0,1); o=o*.55+(o*o*(3-2*o))*.45                          # contrast
    b=np.stack([nd.gaussian_filter(o[...,i],1.6) for i in range(3)],-1); return np.clip(o+(o-b)*.9,0,1)
def over(bg,rgb,al): return bg*(1-al[...,None])+rgb*al[...,None]
def bag(name):
    rgb,al=load(f'{A}/r_{name}.png',1.0); c=COL.get(KIND(name)); rgb=brush(rgb,al)
    t=Y[...,None]; top,mid,bot=np.array([5,17,68.]),np.array([12,27,78.]),np.array([58,66,104.]); g=np.where(t<.45,top+(mid-top)*t/.45,mid+(bot-mid)*np.clip((t-.45)/.55,0,1)**1.25)/255
    g*=(1+.035*noise(2.2,(1,2.5))+.02*noise(.7))[...,None]
    sh=np.exp(-(((X-.58)/.36)**2+((Y-.945)/.05)**2)); g*=1-.62*sh[...,None]   # it stands on something
    if c is not None:                                                     # light through the bottle falls to the lower right
        sp=np.exp(-(((X-.83-(Y-.9)*.5)/.17)**2+((Y-.925)/.045)**2))*.6*(1+.12*noise(1.5,(1,3))); g=g+np.clip(sp,0,1)[...,None]*np.array(c)/255*.8
    ol=np.clip(nd.gaussian_filter(nd.grey_dilation(al,size=(5,5)),1.0)*1.1,0,1); g=g*(1-.72*ol[...,None])+np.array([6,5,26])/255*.72*ol[...,None]
    return over(np.clip(g,0,1),rgb,al)
RIM={'battle':((255,176,84),(128,40,14)),'guard':((214,226,244),(58,74,110)),'journey':((226,214,120),(70,84,24)),'sea':((130,226,222),(14,74,92))}
PL={k:pl for pl,l in {'battle':'attack accuracy critical','guard':'defence dodge health poison-ward','journey':'hp-recovery sp-recovery load walking gathering crafting','sea':'sailors reload turning sight'}.items() for k in l.split()}
def buff(k):
    rgb,al=load(f'{A}/r_buff-{k}.png',.92); rgb=brush(rgb,al,.6); c=np.array(COL[k])/255
    cx,cy=.42,.40; r=np.hypot(X-cx,Y-cy); a=np.arctan2(Y-cy,X-cx)
    h=rng.standard_normal(360); h=nd.gaussian_filter1d(h,2.2,mode='wrap'); h/=h.std(); ray=h[(np.degrees(a)%360).astype(int)]
    v=np.clip(1.05-r*1.35+.16*ray*np.clip(r*2.4,0,1)+.06*noise(1.4,(1,2)),.05,1.1)[...,None]
    warm=np.clip(c*1.15+.16,0,1); g=np.where(v<.55,c*.10+(c*.72-c*.10)*(v/.55),c*.72+(warm-c*.72)*((v-.55)/.55))
    if k in('defence','load','poison-ward','gathering','turning'): g=g*.62                            # the sign has the ground's colour: a darker ground
    ol=np.clip(nd.gaussian_filter(nd.grey_dilation(al,size=(7,7)),1.2)*1.1,0,1)[...,None]; g=g*(1-.85*ol)+np.array([10,4,8])/255*.85*ol
    o=over(np.clip(g,0,1),rgb,al); hi,lo=[np.array(x)/255 for x in RIM[PL[k]]]
    d=np.minimum(np.minimum(X,Y),np.minimum(1-X,1-Y))*N; lt=np.clip(1-(X+Y)*.5,0,1)[...,None]; f=lo+(hi-lo)*np.clip(lt*1.5-.1,0,1)
    o=np.where(d[...,None]<2,np.array([8,6,12])/255,o); o=np.where((d[...,None]>=2)&(d[...,None]<6.5),f,o); return np.where((d[...,None]>=6.5)&(d[...,None]<9),o*.35,o)
def over_ground(name,g,frame,scale=1.,dx=0,dy=0):   # a command's picture: its own ground, dark edges, a frame as the original's commands have it
    rgb,al=load(f'{A}/r_{name}.png',scale,dx,dy); rgb=brush(rgb,al,.6); ol=np.clip(nd.gaussian_filter(nd.grey_dilation(al,size=(7,7)),1.2)*1.1,0,1)[...,None]
    o=over(np.clip(g*(1-.85*ol)+np.array([6,5,12])/255*.85*ol,0,1),rgb,al); d=(np.minimum(np.minimum(X,Y),np.minimum(1-X,1-Y))*N)[...,None]
    if frame is None: return o
    hi,lo=[np.array(x)/255 for x in frame]; f=lo+(hi-lo)*np.clip((1-(X+Y)*.5)*1.5-.1,0,1)[...,None]; return np.where(d<4,f,np.where(d<7,o*.4,o))
def stride():      # blue ground, orange streaks of speed from the toe to the heel
    g=np.array([10,26,84.])/255+(np.array([40,92,190.])-np.array([10,26,84.]))/255*np.clip(1.1-np.hypot(X-.55,Y-.45)*1.5,0,1)[...,None]; h=np.zeros((N,N))
    for y,w,x0,x1,a in((.20,.030,.0,.95,.8),(.36,.045,.0,1,1.),(.52,.032,.0,1,.75),(.66,.050,.0,1,1.),(.82,.034,.1,1,.8),(.93,.022,.0,.8,.6)):
        yy=Y-(y+.10*(.5-X)); h=np.maximum(h,a*np.exp(-(yy/w)**4)*np.clip((X-x0)*5,0,1)*np.clip((x1-X)*5+.2,0,1))
    h=np.clip(h*1.3*(1+.25*noise(1.2,(.6,5))),0,1)[...,None]; c=np.array([216,84,12.])/255+(np.array([255,214,96.])-np.array([216,84,12.]))/255*np.clip(h*1.9-1,0,1)
    return over_ground('swift-stride',g*(1-h)+c*h,((255,206,96),(120,66,14)),1.0,0,2)
def workshop():    # the smith's fire behind the anvil
    v=np.clip(1.15-np.hypot(X-.42,Y-.45)*1.7+.10*noise(3,(1,1.5)),0,1)[...,None]; v=np.clip(v*1.15-.12,0,1)*(1+.22*noise(3,(2,.9)))[...,None]; v=np.clip(v,0,1); g=np.array([30,26,20.])/255+(np.array([236,92,10.])-np.array([30,26,20.]))/255*v**1.6
    for a in(-160,-140,-118): 
        r=(X-.34)*math.cos(math.radians(a))+(Y-.5)*math.sin(math.radians(a)); s=abs(-(X-.34)*math.sin(math.radians(a))+(Y-.5)*math.cos(math.radians(a))); k=(np.exp(-(s/.014)**2)*((r>.14)&(r<.34)))[...,None]; g=g*(1-k)+np.array([255,232,140])/255*k
    return over_ground('workshop',g,None,1.06)
OWN={'swift-stride':stride,'workshop':workshop}
def small(im,n,own=False):
    if own: return im.resize((n,n),Image.LANCZOS).filter(ImageFilter.UnsharpMask(.8,150,0))   # as crisp as the original's commands
    a=im.resize((n,n),Image.BOX if n==32 else Image.LANCZOS); return a.filter(ImageFilter.UnsharpMask(.7,70,0))
os.makedirs(A+'/out',exist_ok=True)
for f in sorted(os.listdir(A)):
    if f.startswith('r_') and f.endswith('.png'):
        n=f[2:-4]; im=Image.fromarray((np.clip(OWN[n]() if n in OWN else buff(n[5:]) if n.startswith('buff-') else bag(n),0,1)*255+.5).astype('uint8'))
        im.save(f'{A}/out/{n}.png'); small(im,64,n in OWN).save(f'{A}/out/{n}_64.png'); small(im,32,n in OWN).save(f'{A}/out/{n}_32.png')
