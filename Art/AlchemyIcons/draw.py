"""The drawn sheets: OUT/tex_<kind>-<grade>.png, used by model.py. Our own drawings: python draw.py OUT"""
import sys,math,random
import numpy as np
from PIL import Image,ImageDraw,ImageFilter
from scipy import ndimage as nd
out=sys.argv[1]; N=512
INK={'whetstone-oil':(110,24,10),'hilt-wax':(110,24,10),'fencing-polish':(110,24,10),'quilted-lining':(18,42,104),'leather-backing':(18,42,104),'porters-seam':(18,42,104),'padded-hatband':(14,76,34),'linen-cap-lining':(14,76,34)}
def draw(kind,d,w,ink):   # big and plain: read at 20 pixels. y down, the drawing takes the upper two thirds
    L=lambda p,k=13:d.line(p,fill=ink,width=k,joint='curve'); P=lambda p,f:(d.polygon(p,fill=f),L(p+[p[0],p[1]]))
    steel,skin,cloth,wax=(176,182,186),(168,98,46),(232,214,172),(214,140,40)
    if kind=='whetstone-oil':
        P([(70,250),(330,250),(430,190),(170,190)],(120,116,108)); P([(70,250),(330,250),(330,310),(70,310)],(142,136,124)); P([(330,250),(430,190),(430,250),(330,310)],(98,94,88))
        P([(60,170),(360,60),(470,40),(380,104),(84,206)],steel)
    elif kind=='hilt-wax':
        P([(216,150),(296,150),(290,290),(222,290)],skin); [L([(218,170+i*32),(294,158+i*32)],9) for i in range(4)]
        P([(110,112),(400,112),(400,152),(110,152)],wax); P([(226,40),(286,40),(286,112),(226,112)],steel); d.ellipse((206,284,306,352),fill=wax,outline=ink,width=13)
    elif kind=='fencing-polish':
        for s in(1,-1):
            f=lambda p:[(256+s*(x-256),y) for x,y in p]; P(f([(80,60),(112,50),(372,296),(348,320)]),steel); L(f([(330,344),(398,270)]),20); L(f([(364,310),(424,360)]),26)
    elif kind=='quilted-lining':
        P([(120,50),(392,50),(392,330),(120,330)],(120,146,190))
        for i in range(-3,5): L([(max(120,120+i*68),50+max(0,-i*68)),(min(392,120+i*68+280),min(330,330-max(0,(i*68+280-272))))],8); L([(min(392,392-i*68),50+max(0,-i*68)),(max(120,392-i*68-280),min(330,330-max(0,(i*68+280-272))))],8)
        L([(120,50),(392,50),(392,330),(120,330),(120,50)],16)
    elif kind=='leather-backing':
        P([(150,60),(210,92),(300,92),(362,60),(386,120),(340,160),(344,230),(398,300),(330,334),(256,300),(184,334),(114,300),(170,230),(172,160),(126,120)],skin); L([(214,250),(256,130),(298,250)],8)
    elif kind=='porters-seam':
        P([(70,70),(256,70),(256,320),(70,320)],(110,136,180)); P([(256,70),(442,70),(442,320),(256,320)],(160,178,206))
        for y in(95,160,225,290): L([(206,y-24),(306,y+24)],20); L([(306,y-24),(206,y+24)],20)
    elif kind=='padded-hatband':
        d.ellipse((40,210,472,330),fill=(104,84,58),outline=ink,width=13); P([(150,262),(164,80),(210,56),(302,56),(348,80),(362,262),(256,288)],(128,104,72)); P([(152,214),(256,238),(360,214),(362,262),(256,288),(150,262)],(70,160,90))
    else:
        P([(96,280),(104,170),(160,84),(256,56),(352,84),(408,170),(416,280),(256,306)],cloth); P([(84,270),(256,300),(428,270),(428,322),(256,352),(84,322)],(250,240,212)); L([(256,58),(256,300)],8); L([(160,92),(176,286)],8); L([(352,92),(336,286)],8)
for kind in INK:
    for grade in range(1,6):
        rng=np.random.default_rng(grade*7); random.seed(kind+str(grade)); g=(grade-1)/4
        base=np.array([178,128,74])*(1-g)+np.array([246,224,170])*g      # rough brown paper to fine pale paper
        Y,X=np.mgrid[0:N,0:N]; n=nd.gaussian_filter(rng.standard_normal((N,N)),9); n/=n.std(); f=nd.gaussian_filter(rng.standard_normal((N,N)),(1,5)); f/=f.std()
        e=np.minimum(np.minimum(X,N-1-X),np.minimum(Y,N-1-Y))/N; t=(1+(.055-.03*g)*n+(.05-.03*g)*f)*(.58+.42*np.clip(e*8+.06*n,0,1)); im=np.clip(base*t[...,None],0,255)
        lay=Image.new('RGBA',(N,N),(0,0,0,0)); d=ImageDraw.Draw(lay); draw(kind,d,None,INK[kind]+(255,))
        for r in range(2):
            y=392+r*40; x=62
            while x<440: l=random.randint(24,62); d.line((x,y+random.randint(-3,3),min(450,x+l),y+random.randint(-3,3)),fill=INK[kind]+(235,),width=13); x+=l+22
        a=np.asarray(lay.filter(ImageFilter.GaussianBlur(1.2))).astype(float); k=a[...,3:]/255*np.clip(.9+.08*n,0,1)[...,None]; im=im*(1-k)+a[...,:3]*k*np.clip(.9+.1*t,0,1.1)[...,None]
        Image.fromarray(np.clip(im,0,255).astype('uint8')).save(f'{out}/tex_{kind}-{grade}.png')
