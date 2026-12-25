
import struct,os,glob
from PIL import Image,ImageDraw
I=os.environ['VCO_CLIENT_PATH']+'/resource/TEXTURES/interface/';O=(os.environ['CONV_ART_WORK']+'/art/');os.makedirs(O,exist_ok=True)
fm={}
def dec(p):
  b=open(p,'rb').read();w,h,m,f=struct.unpack('<4I',b[4:20]);fm.setdefault(f,[]).append((os.path.basename(p),w,h))
  d=b[24:]
  if f==21:return Image.frombytes('RGBA',(w,h),d[:w*h*4],'raw','BGRA')
  if f==22:return Image.frombytes('RGB',(w,h),d[:w*h*4],'raw','BGRX').convert('RGBA')
  if f==23:return Image.frombytes('RGB',(w,h),d[:w*h*2],'raw','BGR;16').convert('RGBA')
  if f==25:return Image.frombytes('RGBA',(w,h),d[:w*h*2],'raw','BGRA;15')
  if f==26:
    import numpy as np
    a=np.frombuffer(d[:w*h*2],'<u2').reshape(h,w);return Image.fromarray(np.stack([((a>>s)&15)*17 for s in(8,4,0,12)],-1).astype('uint8'),'RGBA')
ims=[]
for p in glob.glob(I+'*.tx'):
  if os.path.getsize(p)<30000:continue
  im=dec(p)
  if im is None:print('skip',p,fm);continue
  n=os.path.basename(p).split('.')[0];im.save(O+n+'.png');ims.append((n,im))
print({k:len(v) for k,v in fm.items()})
ims.sort(key=lambda x:(not x[0].lower().startswith('part'),not x[0] in('main','role','ship','roletop'),x[0].lower()))
per=24;cw=460
for s in range(0,len(ims),per):
  S=Image.new('RGB',(6*cw,4*(cw+18)),(90,110,120));D=ImageDraw.Draw(S)
  for i,(n,im) in enumerate(ims[s:s+per]):
    t=im.copy();t.thumbnail((cw-8,cw-8));x,y=(i%6)*cw,(i//6)*(cw+18);S.paste(t,(x,y+16),t);D.text((x+3,y+2),n+' %dx%d'%im.size,fill=(255,255,0))
  S.save(O+'../sheet%d.png'%(s//per))
print(len(ims))
