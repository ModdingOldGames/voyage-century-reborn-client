
import os,hashlib,re
from PIL import Image,ImageDraw,ImageFilter
import numpy as np
HERE=os.path.dirname(os.path.abspath(__file__)); SRC=os.environ['CONV_ART_WORK']+'/out/'; OUT=os.environ.get('CONV_ART_OUT',HERE+'/../../Assets/OpenVCO/Resources/OpenVCO/Conversation/').rstrip('/')+'/'; os.makedirs(OUT,exist_ok=True)
T=open(HERE+'/../../Assets/OpenVCO/Resources/OpenVCO/BountyBoard/button.png.meta').read()
K=4;Z=3
def put(n,im,wrap=False):
    im.save(OUT+n+'.png',optimize=True)
    m=re.sub(r'guid: \w+','guid: '+hashlib.md5(('openvco-conversation-'+n).encode()).hexdigest(),T)
    if wrap: m=re.sub(r'wrapU: -?\d','wrapU: 0',m); m=re.sub(r'wrapV: -?\d','wrapV: 0',m)
    open(OUT+n+'.png.meta','w',newline='\n').write(m)
def pm(im,size):
    if im.mode!='RGBA': return im.resize(size,Image.LANCZOS)
    a=np.asarray(im).astype(float); a[...,:3]*=a[...,3:]/255
    r=np.stack([np.asarray(Image.fromarray(a[...,c].astype('float32')).resize(size,Image.LANCZOS)) for c in range(4)],-1)
    r[...,:3]=r[...,:3]*255/np.maximum(r[...,3:],1); return Image.fromarray(np.clip(r,0,255).astype('uint8'))
def cv(n,src,wrap=False,box=None):
    im=Image.open(SRC+src+'.png'); im=im.crop(box) if box else im
    put(n,pm(im,(round(im.width*Z/K),round(im.height*Z/K))),wrap)
cv('top','top_plainb');cv('bottom','bot_plainb')
h=768;cv('side-left','side_plainb',True,(0,0,68,h));cv('side-right','side_plainb',True,(1984-68,0,1984,h))
cv('name','name_plainb');cv('panel','panel',True);cv('paper','paper',True);cv('track','track',True);cv('close','close_n')
for a,b in (('n',''),('h','-lit'),('p','-down'),('g','-off')):
    cv('board'+b,'b_full_'+a);cv('tall'+b,'b_full2_'+a);cv('half'+b,'b_half_'+a);cv('plate'+b,'pl_'+a)
def mark(n,pts,col):
    im=Image.new('RGBA',(448,448),col+(0,)); d=ImageDraw.Draw(im)
    for p in pts: d.line(p,fill=col+(255,),width=64,joint='curve'); [d.ellipse((x-32,y-32,x+32,y+32),fill=col+(255,)) for x,y in p]
    put(n,im.resize((56,56),Image.LANCZOS))
mark('tick',[[(70,240),(180,350),(380,90)]],(32,84,44)); mark('cross',[[(90,90),(358,358)],[(358,90),(90,358)]],(138,28,20))
f=np.zeros((66,8,4),'uint8'); f[...,:3]=(235,213,168); f[...,3]=(np.linspace(0,1,66)[:,None]**1.2*235).astype('uint8'); put('fade',Image.fromarray(f))
n=96; y,x=np.mgrid[:n,:n]+.5; e=np.minimum(np.minimum(x,n-x),np.minimum(y,n-y)); s=np.zeros((n,n,4),'uint8'); s[...,:3]=(84,46,14); s[...,3]=(np.exp(-e/7)*120).astype('uint8'); put('shade',Image.fromarray(s))
print(sum(os.path.getsize(OUT+q) for q in os.listdir(OUT))//1024,'KB',len(os.listdir(OUT)))
