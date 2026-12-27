
# Swift Stride icon, draft 4: render of the right boot of OUR OWN Gun Captain's outfit (OpenVCO-CompanyModels 3490067,
# CC-BY-SA-4.0) repainted dark, a light tan turned-down cuff inside the frame, a brass buckle, a big upward-back wing of four
# feathers, bright orange streaks from right front to left back. No 0.70 material.
from PIL import Image, ImageDraw, ImageFilter, ImageEnhance, ImageChops
import math, random, sys
S=256; random.seed(11)
def lerp(a,b,t): return tuple(int(a[i]+(b[i]-a[i])*t) for i in range(3))
boot=Image.open(sys.argv[1]).convert('RGBA'); boot=boot.crop(boot.getbbox())
h=int(S*0.95); w=int(boot.width*h/boot.height); boot=boot.resize((w,h),Image.LANCZOS)
# repaint: luminance -> near-black brown leather with a hard warm highlight; top band (the cuff) light tan
px=boot.load(); cuffY=int(h*0.19)
for y in range(h):
    for x in range(w):
        r,g,b,a=px[x,y]
        if a==0: continue
        l=(0.3*r+0.59*g+0.11*b)/255
        if y<cuffY:
            c=lerp((120,78,40),(236,196,130),min(1,l*1.9))
        else:
            t=min(1,max(0,(l-0.18)*2.6)); c=lerp((22,11,5),(78,40,18),t)
            if l>0.30: c=lerp(c,(250,180,100),min(1,(l-0.30)*3.5))   # hard warm highlight
            if b>r*0.95 and b>60: c=lerp(c,(120,170,255),0.7)         # the blue rim light
        px[x,y]=c+(a,)
ox,oy=int(S*0.64-w*0.5),int(S*0.02)
bg=Image.new('RGB',(S,S)); bp=bg.load()
for y in range(S):
    for x in range(S):
        r=math.hypot((x-150)/S,(y-120)/S)*1.5
        bp[x,y]=lerp((40,86,160),(4,8,24),min(1,r**1.2))
st=Image.new('L',(S,S),0); d=ImageDraw.Draw(st)
for i in range(14):
    y=random.uniform(70,235); x1=random.uniform(215,270); ln=random.uniform(170,260)
    d.line([(x1,y),(x1-ln,y+ln*0.12)],fill=random.randint(150,255),width=random.choice([4,7,10,14]))
st=st.filter(ImageFilter.GaussianBlur(4))
core=st.filter(ImageFilter.GaussianBlur(1)).point(lambda v: max(0,v-120)*2)
bg=Image.composite(Image.new('RGB',(S,S),(255,132,24)),bg,st)
bg=Image.composite(Image.new('RGB',(S,S),(255,226,140)),bg,core)
img=bg.convert('RGBA')
a=boot.split()[3]; edge=Image.new('L',(S,S),0); edge.paste(a.filter(ImageFilter.MaxFilter(5)),(ox,oy))
img=Image.alpha_composite(img,Image.merge('RGBA',[Image.new('L',(S,S),6)]*3+[edge]))
layer=Image.new('RGBA',(S,S),(0,0,0,0)); layer.paste(boot,(ox,oy),boot); img=Image.alpha_composite(img,layer)
d=ImageDraw.Draw(img)
# cuff edge line and a brass buckle strap at the ankle
ank=(ox+w*0.30,oy+h*0.62)
def rot(p,c,deg):
    a_=math.radians(deg); return (c[0]+(p[0]-c[0])*math.cos(a_)-(p[1]-c[1])*math.sin(a_), c[1]+(p[0]-c[0])*math.sin(a_)+(p[1]-c[1])*math.cos(a_))
strap=[rot(p,ank,20) for p in [(ank[0]-34,ank[1]-6),(ank[0]+34,ank[1]-6),(ank[0]+34,ank[1]+5),(ank[0]-34,ank[1]+5)]]
d.polygon(strap,fill=(104,60,26,255),outline=(20,10,4,255))
bk=[rot(p,ank,20) for p in [(ank[0]+2,ank[1]-10),(ank[0]+20,ank[1]-10),(ank[0]+20,ank[1]+9),(ank[0]+2,ank[1]+9)]]
d.polygon(bk,fill=(255,214,90,255),outline=(90,60,10,255)); d.line([bk[0],bk[1]],fill=(255,248,200,255),width=2)
# wing: four big feathers fanning up and back from the heel
wing=Image.new('RGBA',(S,S),(0,0,0,0))
root=(ox+w*0.16,oy+h*0.78)
for i,(ang,ln,wd_) in enumerate([(212,92,27),(232,104,27),(252,104,26),(272,90,24)]):
    a_=math.radians(ang); n=a_+math.pi/2; pts=[]
    for k in range(13):
        t=k/12; bul=math.sin(math.pi*min(1,t*1.15))**0.7*wd_*(0.6+0.4*t)
        pts.append((root[0]+ln*t*math.cos(a_)+bul*math.cos(n),root[1]+ln*t*math.sin(a_)+bul*math.sin(n)))
    for k in range(12,-1,-1):
        t=k/12; bul=math.sin(math.pi*t)*wd_*0.18
        pts.append((root[0]+ln*t*math.cos(a_)-bul*math.cos(n),root[1]+ln*t*math.sin(a_)-bul*math.sin(n)))
    sh=Image.new('RGBA',(S,S),(0,0,0,0)); ImageDraw.Draw(sh).polygon([(x+3,y+5) for x,y in pts],fill=(10,14,40,190))
    wing=Image.alpha_composite(wing,sh.filter(ImageFilter.GaussianBlur(3)))
    wd=ImageDraw.Draw(wing)
    wd.polygon(pts,fill=lerp((255,255,250),(214,228,252),i/3)+(255,),outline=(14,18,40,255))
    wd.line([root,(root[0]+ln*0.95*math.cos(a_),root[1]+ln*0.95*math.sin(a_))],fill=(150,150,170,255),width=2)
    wd.line(pts[:13],fill=(14,18,40,255),width=3)
img=Image.alpha_composite(img,wing).convert('RGB')
img=ImageEnhance.Contrast(img).enhance(1.2); img=ImageEnhance.Color(img).enhance(1.15)
noise=Image.effect_noise((S,S),20).convert('RGB'); img=Image.blend(img,ImageChops.overlay(img,noise),0.15)
vig=Image.new('L',(S,S),0); ImageDraw.Draw(vig).rectangle([0,0,S-1,S-1],outline=220,width=12); vig=vig.filter(ImageFilter.GaussianBlur(10))
img=Image.composite(Image.new('RGB',(S,S),(0,0,0)),img,vig)
o=sys.argv[2]; img.save(o+'_256.png'); img.resize((32,32),Image.LANCZOS).save(o+'_32.png'); img.resize((36,36),Image.LANCZOS).save(o+'_36.png')
ref=[Image.open(f'D:/VCO-work/handbook/site-rc12/items/i/{k}.webp').convert('RGB') for k in ['US_SPEEDUP','US_CHASE','US_SWORD1','US_HAND3','US_ATTACK']]
row=ref[:2]+[Image.open(o+'_36.png')]+ref[2:]
def strip(z):
    s=Image.new('RGB',(sum(i.width*z+6 for i in row),max(i.height for i in row)*z),(24,24,24)); x=0
    for i in row: s.paste(i.resize((i.width*z,i.height*z),Image.NEAREST),(x,0)); x+=i.width*z+6
    return s
a1=strip(1); b4=strip(4)
sh=Image.new('RGB',(max(b4.width,S*2+20),S+a1.height+b4.height+30),(240,240,240))
sh.paste(img,(0,0)); sh.paste(Image.open(o+'_32.png').resize((S,S),Image.NEAREST),(S+20,0)); sh.paste(a1,(0,S+10)); sh.paste(b4,(0,S+20+a1.height))
sh.save(o+'_sheet.png')
