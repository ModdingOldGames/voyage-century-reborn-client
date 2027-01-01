# Our own 17th-century bottles, signs, ink and paper, modelled by script and rendered with Cycles on the processor.
import bpy, math, sys, os, random
from mathutils import Vector, Matrix
out=sys.argv[sys.argv.index('--')+1]; only=sys.argv[sys.argv.index('--')+2:]
bpy.ops.wm.read_factory_settings(use_empty=True)
sc=bpy.context.scene
R=sc.render; R.engine='CYCLES'; sc.cycles.device='CPU'; R.threads_mode='FIXED'; R.threads=int(os.environ.get('ICON_THREADS','3'))
sc.cycles.samples=96; sc.cycles.use_denoising=True; sc.cycles.max_bounces=14; sc.cycles.transmission_bounces=12; sc.cycles.transparent_max_bounces=12
sc.cycles.caustics_refractive=True; sc.cycles.sample_clamp_indirect=6
R.resolution_x=R.resolution_y=384; R.film_transparent=True; R.image_settings.file_format='PNG'; R.image_settings.color_mode='RGBA'
sc.view_settings.view_transform='Standard'
w=bpy.data.worlds.new('w'); sc.world=w; w.use_nodes=True; bg=w.node_tree.nodes.get('Background') or w.node_tree.nodes.new('ShaderNodeBackground')
bg.inputs[0].default_value=(.10,.14,.30,1); bg.inputs[1].default_value=.55

def mat(name,color,rough=.4,metal=0,trans=0,ior=1.45,emit=0,coat=0,bump=0,bscale=8):
    m=bpy.data.materials.new(name); m.use_nodes=True; n=m.node_tree.nodes; b=next(x for x in n if x.type=='BSDF_PRINCIPLED')
    b.inputs['Base Color'].default_value=(*color,1); b.inputs['Roughness'].default_value=rough; b.inputs['Metallic'].default_value=metal
    b.inputs['Transmission Weight'].default_value=trans; b.inputs['IOR'].default_value=ior; b.inputs['Coat Weight'].default_value=coat
    if emit: b.inputs['Emission Color'].default_value=(*color,1); b.inputs['Emission Strength'].default_value=emit
    if bump:
        t=n.new('ShaderNodeTexNoise'); t.inputs['Scale'].default_value=bscale; t.inputs['Detail'].default_value=5
        u=n.new('ShaderNodeBump'); u.inputs['Strength'].default_value=bump; u.inputs['Distance'].default_value=.08
        m.node_tree.links.new(t.outputs[0],u.inputs['Height']); m.node_tree.links.new(u.outputs[0],b.inputs['Normal'])
        r=n.new('ShaderNodeMixRGB'); r.blend_type='MULTIPLY'; r.inputs[0].default_value=.75; r.inputs[1].default_value=(*color,1)
        m.node_tree.links.new(t.outputs[0],r.inputs[2]); m.node_tree.links.new(r.outputs[0],b.inputs['Base Color'])
    return m
INLAY=mat('inlay',(1,.80,.42),.45,.2,emit=.28); DARKIN=mat('darkin',(.10,.05,.02),.5)
GLASS=mat('glass',(.80,.92,1),.02,0,1,1.45)
GOLD=mat('gold',(1,.62,.16),.22,1); BRASS=mat('brass',(.72,.42,.14),.32,1); STEEL=mat('steel',(.86,.9,1),.34,.85); IRON=mat('iron',(.16,.17,.2),.33,.9,bump=.3,bscale=14)
CORK=mat('cork',(.62,.36,.16),.85,bump=.7,bscale=16); WAX=mat('wax',(.20,.022,.014),.42,coat=.25,bump=.25,bscale=6); ROPE=mat('rope',(.72,.5,.25),.85,bump=.6,bscale=20)
LEATHER=mat('leather',(.34,.15,.06),.45,coat=.2,bump=.35,bscale=9); CANVAS=mat('canvas',(.8,.56,.3),.85,bump=.5,bscale=11); PAPER=mat('paper',(.93,.78,.52),.8); FEATHER=mat('feather',(.9,.9,.86),.7)
def liquid(c,top=1.2):   # light gathers low in the liquid, towards the side away from the window; the rest is deep
    m=mat('liq',c,.03,0,.9,1.33,.012); nt=m.node_tree; b=next(x for x in nt.nodes if x.type=='BSDF_PRINCIPLED')
    t=nt.nodes.new('ShaderNodeTexCoord'); d=nt.nodes.new('ShaderNodeVectorMath'); d.operation='DISTANCE'; d.inputs[1].default_value=(.3,-.6,top*.30)
    n=nt.nodes.new('ShaderNodeTexNoise'); n.inputs['Scale'].default_value=2.2; a=nt.nodes.new('ShaderNodeMath'); a.operation='MULTIPLY_ADD'; a.inputs[1].default_value=.35
    r=nt.nodes.new('ShaderNodeValToRGB'); e=r.color_ramp.elements; e[0].position=.30; e[1].position=1.0
    e[0].color=(*[min(1,x*1.15+.10) for x in c],1); e[1].color=(*[x*.10 for x in c],1); k=e.new(.58); k.color=(*[x*.85 for x in c],1)
    nt.links.new(t.outputs['Object'],d.inputs[0]); nt.links.new(n.outputs[0],a.inputs[0]); nt.links.new(d.outputs['Value'],a.inputs[2])
    s=nt.nodes.new('ShaderNodeMath'); s.operation='MULTIPLY'; s.inputs[1].default_value=.66; nt.links.new(a.outputs[0],s.inputs[0]); nt.links.new(s.outputs[0],r.inputs[0]); nt.links.new(r.outputs[0],b.inputs['Base Color']); return m

def add(verts,faces,m,name='o',smooth=True,loc=(0,0,0),rot=(0,0,0),scale=(1,1,1)):
    me=bpy.data.meshes.new(name); me.from_pydata(verts,[],faces); me.validate(); me.update()
    import bmesh
    b=bmesh.new(); b.from_mesh(me); bmesh.ops.recalc_face_normals(b,faces=b.faces); b.to_mesh(me); b.free()
    o=bpy.data.objects.new(name,me); sc.collection.objects.link(o); o.data.materials.append(m)
    if smooth:
        for p in me.polygons: p.use_smooth=True
    o.location=loc; o.rotation_euler=rot; o.scale=scale; GROUP.append(o); return o
def curve(pts,n=10):
    r=[]; P=[pts[0]]+list(pts)+[pts[-1]]
    for i in range(1,len(P)-2):
        for k in range(n):
            t=k/n; r.append(tuple(.5*(2*b+(c-a)*t+(2*a-5*b+4*c-d)*t*t+(3*b-a-3*c+d)*t**3) for a,b,c,d in zip(P[i-1],P[i],P[i+1],P[i+2])))
    return r+[pts[-1]]
def shape(r,z,a,sq,zs,flat):
    k=0
    if sq: k=sq*max(0,min(1,(zs-z)/.3))
    c,s=math.cos(a),math.sin(a); e=2+6*k
    q=r/((abs(c)**e+abs(s)**e)**(1/e)) if k else r
    return (q*c,q*s*flat,z)
def lathe(prof,m,sq=0,zs=1.4,flat=1,turn=0,seg=72,**k):
    v=[];f=[]
    for r,z in prof:
        for i in range(seg): v.append(shape(max(r,1e-4),z,2*math.pi*i/seg+turn,0,zs,flat) if not sq else shape(max(r,1e-4),z,2*math.pi*i/seg,sq,zs,flat))
    for j in range(len(prof)-1):
        for i in range(seg): a=j*seg+i;b=j*seg+(i+1)%seg; f.append((a,b,b+seg,a+seg))
    return add(v,f,m,**k)
def torus(R0,r,z,m,sq=0,zs=1.4,flat=1,**k):
    return lathe([(R0+r*math.cos(t*math.pi/8),z+r*math.sin(t*math.pi/8)) for t in range(17)],m,sq,zs,flat,**k)
def tube(pts,r,m,seg=12,**k):
    v=[];f=[];P=[Vector(p) for p in pts]
    for i,p in enumerate(P):
        d=(P[min(i+1,len(P)-1)]-P[max(i-1,0)]).normalized(); u=d.cross(Vector((0,1,0.01))).normalized(); w2=d.cross(u); rr=r(i/(len(P)-1)) if callable(r) else r
        for s in range(seg): a=2*math.pi*s/seg; v.append(tuple(p+u*rr*math.cos(a)+w2*rr*math.sin(a)))
    for i in range(len(P)-1):
        for s in range(seg): a=i*seg+s;b=i*seg+(s+1)%seg; f.append((a,b,b+seg,a+seg))
    f+= [tuple(range(seg)),tuple(range(len(v)-seg,len(v)))]
    return add(v,f,m,**k)
def dome(outline,h,m,rim=None,rimw=.16,puff=2.2,**k):   # an outline in x,z blown up towards the viewer (-y)
    n=len(outline); v=[];f=[];steps=12
    for j in range(steps+1):
        t=1-j/steps; y=-h*(1-t**puff)
        for x,z in outline: v.append((x*t,y,z*t))
    for j in range(steps):
        for i in range(n): a=j*n+i;b=j*n+(i+1)%n; f.append((a,b,b+n,a+n))
    o=add(v,f,m,**k)
    if rim: tube([(x,-.02,z) for x,z in outline+outline[:2]],rimw,rim,**k)
    return o
# ---- signs: in the x,z plane, about 1 in radius, facing -y
def sword(a=-45,thin=1.,blade=STEEL,hilt=GOLD,y=0,cup=False):
    g=len(GROUP); w_=.17*thin; L=1.28
    v=[(-w_,0,-.42),(0,-.1,-.42),(w_,0,-.42),(0,.1,-.42),(-w_*.8,0,.85),(0,-.09,.85),(w_*.8,0,.85),(0,.09,.85),(0,0,L)]
    add(v,[(0,1,5,4),(1,2,6,5),(2,3,7,6),(3,0,4,7),(4,5,8),(5,6,8),(6,7,8),(7,4,8),(0,1,2,3)],blade,smooth=False)
    tube([(-.44,0,-.36),(-.3,0,-.46),(0,0,-.47),(.3,0,-.46),(.44,0,-.36)],.085,hilt)
    if cup: lathe(curve([(.02,-.62),(.24,-.5),(.33,-.34)],6),hilt)
    tube([(0,0,-.45),(0,0,-.98)],.085,LEATHER); lathe(curve([(.01,-1.22),(.14,-1.1),(.1,-.97),(.01,-.94)],6),hilt)
    M=Matrix.Translation((0,y,0))@Matrix.Rotation(math.radians(-a),4,'Y')@Matrix.Translation((0,0,-.02))
    for o in GROUP[g:]: o.matrix_world=M@o.matrix_basis
def shield(c):
    o=[];
    for x,z in curve([(0,.86),(.42,.8),(.8,.9),(.83,.35),(.66,-.3),(.36,-.76),(0,-1.08)],8): o.append((x,z))
    out=o+[(-x,z) for x,z in reversed(o[1:-1])]
    dome(out,.34,mat('field',c,.3,.25,coat=.8),STEEL,.095)
    tube([(0,-.36+.33*abs(t)**2.2,.78*t if t>0 else .98*t) for t in [x/10 for x in range(-10,11)]],.085,GOLD)
    tube([(.8*t,-.36+.33*abs(t)**2.2,.16) for t in [x/10 for x in range(-10,11)]],.085,GOLD)
    lathe([(.26*math.cos(t*math.pi/16),.2*math.sin(t*math.pi/16)) for t in range(9)],GOLD,loc=(0,-.34,.16),rot=(math.pi/2,0,0))
def heart(c):
    o=[(.062*16*math.sin(t)**3,.062*(13*math.cos(t)-5*math.cos(2*t)-2*math.cos(3*t)-math.cos(4*t))+.1) for t in [2*math.pi*i/90 for i in range(90)]]
    dome(o,.55,mat('heart',tuple(x*.62 for x in c),.42,0,coat=.35,bump=.35,bscale=3),None,puff=3.2)
def leaf(c,L=1.05,w_=.62,rib=True):
    o=[(w_*math.sin(t)*abs(math.sin(t/2))**.35*(1+.07*math.cos(t*13)),-L*math.cos(t)) for t in [2*math.pi*i/104 for i in range(104)]]
    dome(o,.22,mat('leaf',c,.45,0,coat=.3),None,puff=1.5)
    d=DARKIN if MEDAL else mat('rib',tuple(min(1,x*1.3+.22) for x in c),.5)
    if rib:
        tube([(0,-.17,.9),(0,-.27,.2),(0,-.24,-.7),(.03,-.02,-1.32)],.05 if MEDAL else .032,d)
        for z in(-.5,-.1,.3):
            for s in(-1,1): tube([(0,-.25,z-.12),(s*w_*.45,-.2,z+.12),(s*w_*.72,-.1,z+.34)],.03 if MEDAL else .018,d)
def spin(g,a,loc=(0,0,0),s=1):
    M=Matrix.Translation(loc)@Matrix.Rotation(math.radians(a),4,'Y')@Matrix.Scale(s,4)
    for o in GROUP[g:]: o.matrix_world=M@(o.matrix_basis.copy())
def target(c):
    if MEDAL:
        torus(.88,.13,0,STEEL,rot=(math.pi/2,0,0)); torus(.5,.11,0,STEEL,rot=(math.pi/2,0,0)); lathe([(.24*math.cos(t*math.pi/16),.1*math.sin(t*math.pi/16)) for t in range(9)],STEEL,rot=(math.pi/2,0,0)); return
    W_=mat('white',(.9,.82,.62),.7,bump=.2); K=mat('ring',(.05,.03,.03),.6)
    for i,(r,mm) in enumerate(((1.0,K),(.8,W_),(.58,K),(.38,W_),(.17,mat('bull',(.8,.03,.01),.5)))): lathe([(.001,.1+.02*i),(r,.1+.02*i),(r,-.05)],mm,rot=(math.pi/2,0,0))
    torus(1.0,.07,0,LEATHER,rot=(math.pi/2,0,0))
    tube([(.03,-.2,.02),(.95,-1.1,.72)],.05,CANVAS); 
    for a_ in(0,1.57): add([(.72-.13*math.cos(a_),-.87,.54+.16*math.cos(a_)),(.72+.13*math.cos(a_),-.87-.1*math.sin(a_),.54-.16*math.cos(a_)),(1.02+.13*math.cos(a_),-1.17,.78-.16*math.cos(a_)),(1.02-.13*math.cos(a_),-1.17+.1*math.sin(a_),.78+.16*math.cos(a_))],[(0,1,2,3)],WAX,smooth=False)
def feather(c,fm=None):
    fm=fm or mat('down',(.93,.95,.98),.6); random.seed(3); P=curve([(-.95,0,-1.05),(-.45,0,-.35),(.15,0,.45),(.95,0,1.02)],12); v=[];f=[]
    for i,p in enumerate(P):
        t=i/(len(P)-1); d=(Vector(P[min(i+1,len(P)-1)])-Vector(P[max(0,i-1)])).normalized(); u=Vector((-d.z,0,d.x)); wd=.46*max(0,math.sin(math.pi*min(1,max(0,t-.16)/.84*.93+.05)))**.55 if t>.16 else .01
        j=(.72 if i in(17,26) else 1)*(1+random.uniform(-.05,.05)); q=Vector(p); v+=[tuple(q+u*wd*j-d*.2+Vector((0,.05,0))),tuple(q+Vector((0,-.1,0))),tuple(q-u*wd*.8*j-d*.2+Vector((0,.05,0)))]
    for i in range(len(P)-1): a=i*3; f+=[(a,a+1,a+4,a+3),(a+1,a+2,a+5,a+4)]
    o=add(v,f,fm,smooth=False); s=o.modifiers.new('s','SOLIDIFY'); s.thickness=.05
    tube([(x,y-.13,z) for x,y,z in P],lambda t:.06*(1-.75*t)+.01,DARKIN if MEDAL else mat('quillrib',(.62,.45,.22),.5))
def snake(c):
    k=mat('scales',c,.3,0,coat=.5,bump=.55,bscale=9)
    P=curve([(.62,0,-1.0),(-.1,0,-1.02),(-.66,0,-.8),(-.55,0,-.38),(.15,0,-.22),(.66,0,.1),(.45,0,.55),(-.1,0,.55),(-.42,0,.72),(-.32,-.05,1.02)],9)
    g=len(GROUP)
    tube(P,lambda t:.03+.19*min(1,t*3.2)*(1-.25*t),k,seg=16); lathe(curve([(.01,-.3),(.2,-.18),(.27,.02),(.16,.26),(.01,.34)],6),k,flat=.7,loc=(-.16,-.08,1.06),rot=(0,math.radians(72),0))
    if not MEDAL:
        lathe([(.045*math.sin(t*math.pi/8),-.045*math.cos(t*math.pi/8)) for t in range(9)],GOLD,loc=(-.12,-.27,1.13)); tube([(.14,-.1,1.03),(.36,-.14,1.0),(.5,-.14,1.1)],.022,WAX); tube([(.36,-.14,1.0),(.52,-.14,.94)],.02,WAX)
    spin(g,0,(0,0,-.1),.86)
def cup(c):
    p=curve([(.02,-.95),(.52,-.95),(.6,-.86),(.56,-.3),(.64,.18),(.66,.3)],7); k=mat('pewter',(.9,.74,.62),.35,.3,bump=.15)
    lathe(p+[(.56,.3),(.5,.1),(.001,.08)],k); torus(.6,.05,-.72,BRASS); torus(.64,.05,.1,BRASS)
    lathe([(.001,.16),(.57,.16)],mat('drink',c,.15,coat=1)); tube(curve([(.58,0,.08),(.98,0,.08),(1.02,0,-.38),(.56,0,-.62)],8),.085,k)
    for x,h in((-.3,.95),(.02,1.12),(.34,.95)): tube(curve([(x,-.1,.42),(x+.13,-.1,.42+(h-.42)*.35),(x-.12,-.1,.42+(h-.42)*.7),(x+.06,-.1,h)],8),lambda t:.075*(1-.55*t),mat('steam',(.95,.93,.9),.9,emit=.12))
def boot(c):
    k=mat('bootleather',(.30,.12,.04),.38,coat=.5,bump=.2)
    tube(curve([(-.3,0,.72),(-.3,0,.1),(-.26,0,-.4),(.02,0,-.66),(.45,0,-.72),(.78,0,-.76)],10),lambda t:.36-.09*min(1,t*2)+.03*max(0,t-.5) if t<.86 else .285*math.sqrt(max(.02,1-((t-.86)/.14)**2)),k,seg=24)
    lathe(curve([(.33,.62),(.47,.72),(.56,1.02),(.5,1.06),(.42,.95),(.3,.9)],6),mat('cuff',(.62,.33,.13),.55,bump=.2),loc=(-.3,0,0),flat=.85)
    add([(x,y,z) for z in(-1.12,-.94) for x,y in((-.58,-.24),(1.02,-.24),(1.02,.24),(-.58,.24))],[(0,1,2,3),(4,5,6,7),(0,1,5,4),(1,2,6,5),(2,3,7,6),(3,0,4,7)],DARKIN,smooth=False)
    add([(x,y,z) for z in(-1.3,-1.1) for x,y in((-.6,-.25),(-.12,-.25),(-.12,.25),(-.6,.25))],[(0,1,2,3),(4,5,6,7),(0,1,5,4),(1,2,6,5),(2,3,7,6),(3,0,4,7)],DARKIN,smooth=False)
    if not MEDAL: tube([(-.6,-.1,-.42),(-.2,-.34,-.34),(.14,-.24,-.5)],.055,DARKIN); torus(.1,.035,0,GOLD,loc=(-.14,-.36,-.36),rot=(math.pi/2,0,0))
def sickle(c):
    n=34; v=[];f=[]
    for i in range(n):
        t=i/(n-1); a=math.radians(-62+t*238); w_=.02+.34*math.sin(math.pi*min(1,(1-t)*.62+.02))**.8*(1 if t<.97 else .4); R0=.78
        for r,y in((R0,-.05),(R0-w_*.45,-.1),(R0-w_,0),(R0-w_*.45,.05)): v.append((.12+r*math.cos(a),y,.22+r*math.sin(a)))
    for i in range(n-1):
        for s in range(4): a=i*4+s;b=i*4+(s+1)%4; f.append((a,b,b+4,a+4))
    add(v,f,STEEL,smooth=False); x,z=.12+.7*math.cos(math.radians(-62)),.22+.7*math.sin(math.radians(-62))
    tube([(x+.03,0,z+.02),(x-.28,0,z-.24),(x-.72,0,z-.62)],lambda t:.1+.04*math.sin(t*math.pi),LEATHER); torus(.11,.04,0,GOLD,loc=(x-.02,0,z-.02),rot=(0,math.radians(50),0))
def box(x0,x1,z0,z1,d,mm,bev=.05):
    o=add([(x,y,z) for z in(z0,z1) for x,y in((x0,-d),(x1,-d),(x1,d),(x0,d))],[(0,1,2,3),(4,5,6,7),(0,1,5,4),(1,2,6,5),(2,3,7,6),(3,0,4,7)],mm,smooth=False); b=o.modifiers.new('b','BEVEL'); b.width=bev; b.segments=3; return o
def hammer(c):
    g=len(GROUP); tube([(0,0,.7),(0,0,-.3),(0,0,-1.25)],lambda t:.1+.035*t,mat('ash',(.66,.38,.15),.55,bump=.4,bscale=5)); box(-.68,.42,.42,.92,.24,IRON if not MEDAL else STEEL); box(-.82,-.62,.36,.98,.3,STEEL); 
    add([(.4,-.24,.46),(.4,.24,.46),(.4,.24,.88),(.4,-.24,.88),(.92,-.2,.5),(.92,.2,.5)],[(0,1,2,3),(0,1,5,4),(2,3,4,5),(0,3,4),(1,2,5)],STEEL,smooth=False); spin(g,30,(-.16,0,-.02),.9)
def anchor(c):
    k=STEEL; tube([(0,0,.72),(0,0,-.9)],.11,k); torus(.2,.075,0,k,loc=(0,0,.93),rot=(math.pi/2,0,0)); tube([(-.56,0,.5),(0,0,.52),(.56,0,.5)],lambda t:.1-.03*abs(t-.5),mat('stock',(.45,.24,.09),.6,bump=.3))
    tube(curve([(-.9,0,-.12),(-.72,0,-.62),(0,0,-.98),(.72,0,-.62),(.9,0,-.12)],10),lambda t:.13-.05*abs(t-.5)*2,k)
    for s in(-1,1): add([(s*1.1,-.03,-.3),(s*.52,-.03,-.2),(s*.95,-.03,.26),(s*.86,-.16,-.16),(s*.86,.1,-.16)],[(0,1,3),(1,2,3),(2,0,3),(0,1,4),(1,2,4),(2,0,4)],k,smooth=False)
    if not MEDAL: tube(curve([(.05,-.1,1.05),(.4,-.2,.75),(.1,-.24,.3),(-.3,-.2,-.05),(.02,-.24,-.42),(.42,-.15,-.55)],9),.06,ROPE)
def wheel(c):
    k=mat('wheelwood',(.52,.24,.07),.4,coat=.4,bump=.25); torus(.7,.115 if not MEDAL else .13,0,k,rot=(math.pi/2,0,0)); n=8 if not MEDAL else 6
    if not MEDAL: torus(.7,.03,.11,GOLD,rot=(math.pi/2,0,0))
    for i in range(n): a=2*math.pi*i/n+.2; tube([(.1*math.cos(a),0,.1*math.sin(a)),(.75*math.cos(a),0,.75*math.sin(a)),(.84*math.cos(a),0,.84*math.sin(a)),(.95*math.cos(a),0,.95*math.sin(a)),(1.1*math.cos(a),0,1.1*math.sin(a))],lambda t:.055 if t<.45 else .09 if t<.9 else .06,k)
    lathe([(.26*math.cos(t*math.pi/16),.2*math.sin(t*math.pi/16)) for t in range(9)],GOLD,rot=(math.pi/2,0,0))
def spyglass(c):
    g=len(GROUP); k=mat('tubeleather',(.16,.05,.03),.4,coat=.5,bump=.2)
    lathe([(.001,1.18),(.34,1.18),(.42,1.2),(.42,1.02),(.37,1.0),(.37,.2)],BRASS); lathe([(.375,.98),(.38,.96),(.38,.26),(.375,.24)],k); lathe([(.39,.24),(.39,.14),(.27,.12)],GOLD)
    lathe([(.27,.16),(.27,-.5)],BRASS); lathe([(.3,-.42),(.3,-.54),(.19,-.56)],GOLD); lathe([(.19,-.5),(.19,-1.06),(.27,-1.1),(.27,-1.22),(.001,-1.22)],BRASS)
    if not MEDAL: lathe([(.001,1.24),(.2,1.23),(.33,1.19)],mat('lens',(.45,.8,.95),.05,coat=1,emit=.25))
    M=Matrix.Translation((0,0,0))@Matrix.Rotation(math.radians(-52),4,'Y')@Matrix.Rotation(math.radians(24),4,'X')
    for o in GROUP[g:]: o.matrix_world=M@o.matrix_basis.copy()
def mortar(c):
    k=mat('stone',(.8,.78,.72),.5,bump=.25); lathe(curve([(.02,-.95),(.5,-.95),(.52,-.8),(.3,-.66),(.5,-.45),(.76,.0),(.8,.22)],7)+[(.68,.22),(.5,-.05),(.001,-.1)],k); tube([(.1,-.1,-.05),(.72,-.1,.95)],lambda t:.17-.07*t,k)
def mint(c):
    for a,s,z in((-48,.72,-.12),(48,.72,-.12),(0,.86,.38)):
        g=len(GROUP); leaf(c); spin(g,a,(.58*math.sin(math.radians(a)),-.1*(a==0),z),s)
    tube([(0,.05,-.2),(.04,0,-1.15)],.06,DARKIN if MEDAL else mat('stem',c,.5))
def sack():
    lathe(curve([(.02,-.95),(.62,-.92),(.86,-.55),(.8,-.05),(.5,.38),(.2,.56),(.24,.68),(.42,.92),(.3,.98),(.02,.84)],8),CANVAS,flat=.8)
    torus(.23,.085,.58,ROPE,flat=.85); torus(.26,.06,.69,ROPE,flat=.85)
    tube(curve([(.18,-.2,.58),(.34,-.5,.36),(.3,-.66,.1)],8),.05,ROPE)
    for x in(-.35,.1,.45): tube(curve([(x*.35,-.3,.38),(x*.9,-.63,.0),(x,-.72,-.5)],8),.016,LEATHER)
def cannon():
    g=len(GROUP)
    if MEDAL:   # short and thick, with one ball
        lathe([(.01,-1.0),(.2,-.98),(.2,-.82),(.5,-.74),(.52,-.3),(.42,.5),(.5,.58),(.5,.86),(.3,.86),(.3,.6),(.001,.6)],BRASS)
        for o in GROUP[g:]: o.matrix_world=Matrix.Translation((-.06,0,.3))@Matrix.Rotation(math.radians(62),4,'Y')@o.matrix_basis.copy()
        lathe([(.42*math.sin(t*math.pi/16),-.42*math.cos(t*math.pi/16)) for t in range(17)],IRON,loc=(.3,-.3,-.62)); return
    lathe([(.01,-1.24),(.1,-1.2),(.12,-1.1),(.07,-1.02),(.36,-.95),(.42,-.9),(.42,-.8),(.35,-.77),(.34,-.3),(.38,-.27),(.38,-.18),(.32,-.15),(.27,.6),(.33,.66),(.37,.76),(.37,.88),(.3,.94),(.18,.94),(.18,.3),(.0,.3)],BRASS)
    M=Matrix.Translation((.02,0,.12))@Matrix.Rotation(math.radians(56),4,'Y')@Matrix.Rotation(math.radians(20),4,'X')
    for o in GROUP[g:]: o.matrix_world=M@o.matrix_basis
    for x,y,z in((-.1,-.5,-.66),(.42,-.55,-.7),(.16,-.62,-.32)): lathe([(.27*math.sin(t*math.pi/16),-.27*math.cos(t*math.pi/16)) for t in range(17)],IRON,loc=(x,y,z))
SIGN={'attack':lambda c:sword(45,1.9 if MEDAL else 1.),'accuracy':target,'critical':lambda c:(sword(45,1.35 if MEDAL else .72,y=.06),sword(-45,1.35 if MEDAL else .72,y=-.12)),
 'defence':shield,'dodge':feather,'health':heart,'poison-ward':snake,'hp-recovery':leaf,'sp-recovery':cup,'load':lambda c:sack(),'walking':boot,'gathering':sickle,'crafting':hammer,
 'sailors':anchor,'reload':lambda c:cannon(),'turning':wheel,'sight':spyglass,'healing':mortar,'sp':mint}
MEDAL=False
COL={'attack':(.95,.045,.008),'accuracy':(1,.47,.012),'critical':(.42,.02,.62),
 'defence':(.02,.14,.85),'dodge':(.62,.80,.92),'health':(.40,.035,.018),'poison-ward':(.03,.42,.05),
 'hp-recovery':(.50,.72,.05),'sp-recovery':(.95,.25,.38),'load':(.40,.125,.02),'walking':(.06,.50,.90),'gathering':(.02,.22,.06),'crafting':(.17,.13,.12),
 'sailors':(1,.70,.28),'reload':(.03,.27,.34),'turning':(.03,.07,.42),'sight':(.35,.85,.80),'healing':(.72,.008,.02),'sp':(.02,.55,.42)}
def medal(kind,y,z,r,c,metal):
    lathe([(.001,0),(r*.98,0),(r,.05),(r*.98,.1),(r*.86,.1),(r*.82,.06),(.001,.06)],metal,loc=(0,y,z),rot=(math.pi/2,0,0))
    lathe([(.001,.075),(r*.84,.075)],mat('enamel',tuple(x*.05+.002 for x in c),.9),loc=(0,y,z),rot=(math.pi/2,0,0))
    global MEDAL
    g=len(GROUP); MEDAL=True; SIGN[kind]((1,.75,.3)); MEDAL=False
    for i,o in enumerate(GROUP[g:]):
        if o.data.materials[0]!=DARKIN: o.data.materials[0]=DARKIN if (kind=='defence' and i==2) else INLAY
    if kind=='defence':
        for o in (GROUP[g+3],GROUP[g+4]): o.hide_render=True
    M=Matrix.Translation((0,y-.1,z))@Matrix.Diagonal((r*.70,r*.34,r*.70,1))
    for o in GROUP[g:]: o.matrix_world=M@o.matrix_world if o.matrix_world!=Matrix() else M@o.matrix_basis
BODY={ # radius, height; neck z; medal z; square; flat
 'battle':dict(p=[(.02,.06),(.42,.03),(.62,.1),(.86,.42),(.92,.74),(.74,1.1),(.38,1.36),(.25,1.56),(.22,1.9),(.22,2.1)],lip=2.12,medal=.68,r=.43,sq=0,flat=1,front=.9),
 'guard':dict(p=[(.02,.05),(.6,.03),(.74,.1),(.76,.4),(.78,1.1),(.72,1.36),(.42,1.52),(.27,1.64),(.25,1.84),(.25,1.96)],lip=1.98,medal=.70,r=.385,sq=1,flat=.85,front=.69),
 'journey':dict(p=[(.02,.06),(.34,.03),(.44,.1),(.78,.34),(1.0,.8),(.86,1.24),(.46,1.55),(.25,1.68),(.22,1.9),(.22,2.0)],lip=2.02,medal=.8,r=.45,sq=0,flat=.6,front=.62),
 'none':dict(p=[(.02,.05),(.56,.03),(.66,.1),(.66,.5),(.66,1.15),(.62,1.38),(.38,1.55),(.27,1.66),(.25,1.86),(.25,1.98)],lip=2.0,medal=.72,r=.43,sq=0,flat=1,front=.68),
 'sea':dict(p=[(.02,.05),(.93,.05),(1.03,.12),(1.01,.3),(.8,.62),(.5,1.0),(.31,1.34),(.24,1.6),(.23,1.86),(.23,2.0)],lip=2.02,medal=.58,r=.38,sq=0,flat=1,front=.90)}
def bottle(kind,place,step,steps):
    b=BODY[place]; t=(step-1)/(steps-1); c=COL[kind]; tier={3:(0,2,5),4:(0,2,4,5),5:(0,1,2,4,5),6:(0,1,2,3,4,5)}[steps][step-1]
    prof=curve(b['p'],8); a=dict(sq=b['sq'],zs=1.5,flat=b['flat'])
    inner=[(max(r-.055,.01),z+.05 if i<8 else z) for i,(r,z) in enumerate(prof)]
    lathe(prof+[(r,z) for r,z in reversed(inner)],GLASS,**a)
    body=b['p'][5][1]; top=.72+t*(b['p'][7][1]-.72)+.1
    liq=[(max(r-.05,.01),z) for r,z in inner if z<top]; r0=liq[-1][0]
    lathe(liq+[(r0,top),(.001,top)],liquid(c,top),**a)
    L=b['lip']; nr=b['p'][-1][0]; metal=GOLD if tier>3 else BRASS
    torus(nr+.03,.055,L,GLASS if tier<2 else metal)
    if tier<2:
        lathe([(.001,L-.2),(nr-.06,L-.2),(nr-.02,L+.2),(nr-.05,L+.24),(.001,L+.24)],CORK)
        if tier==1:   # a cloth tied over the cork
            lathe(curve([(.01,L+.3),(nr+.02,L+.26),(nr+.09,L+.05),(nr+.07,L-.14),(nr+.22,L-.3),(nr+.2,L-.32)],6),mat('cloth',(.82,.72,.52),.85,bump=.4)); torus(nr+.07,.055,L-.13,WAX)
    elif tier<4:
        lathe(curve([(nr+.06,L-.12),(nr+.07,L+.02),(nr+.02,L+.2),(nr-.06,L+.3),(.01,L+.33)],6),WAX); torus(nr+.05,.05,L-.16,ROPE)
        if tier==3: torus(b['p'][6][0]+.05,.06,b['p'][6][1],BRASS,sq=b['sq'],zs=1.5,flat=b['flat'] if place=='journey' else 1); torus(b['p'][2][0]+.02,.05,.12,BRASS,sq=b['sq'],zs=1.5,flat=b['flat'])
    else:
        lathe(curve([(.001,L),(nr-.03,L+.02),(nr+.1,L+.1),(nr+.07,L+.16),(.1,L+.22),(.2,L+.36),(.19,L+.48),(.07,L+.58),(.001,L+.6)],7),GOLD)
        torus(nr+.06,.05,b['p'][7][1]+.02,GOLD)
        for s in(-1,1) if tier==5 else (): tube(curve([(s*(nr+.05),0,L-.12),(s*(nr+.34),0,L-.06),(s*(nr+.42),0,L-.34),(s*(nr+.2),0,L-.5),(s*(b['p'][6][0]+.02),0,b['p'][6][1]+.03)],8),.05,GOLD)
    if place=='journey':   # a traveller's flask: cord through two lugs
        for s in(-1,1): torus(.1,.045,0,BRASS,loc=(s*.72,0,1.42),rot=(math.pi/2,0,0))
        tube(curve([(-.74,-.02,1.46),(-.9,-.1,1.05),(-.95,-.2,.5),(-.7,-.25,.12)],8),.055,LEATHER); tube(curve([(.74,-.02,1.46),(.9,-.1,1.05),(.95,-.2,.5),(.7,-.25,.12)],8),.055,LEATHER)
    if place=='sea':
        for k in range(3): torus(.3+.03*k,.05,1.42-.09*k,ROPE)
    if place=='guard' and tier>=2: torus(.77,.045,.14,metal,sq=1,zs=1.5,flat=.85); torus(.79,.045,1.24,metal,sq=1,zs=1.5,flat=.85)
    medal(kind,-b['front'],b['medal'],b['r']*1.2,c,metal)
    nk=add([(-.3,.5,L-.62),(.3,.5,L-.62),(.3,.5,L),(-.3,.5,L)],[(0,1,2,3)],mat('neck',(.55,.78,1),1,emit=.55),'nk',False)
    nk.visible_camera=nk.visible_shadow=nk.visible_diffuse=nk.visible_glossy=False
    card.scale=(b['p'][4][0]*.72,1,(top-.1)*.52); card.location=(.12,1.15,top*.34)
def image_paper(kind):   # drawn by draw.py
    im=bpy.data.images.load(f'{out}/tex_{kind}.png'); m=bpy.data.materials.new('sheet'); m.use_nodes=True; nt=m.node_tree; b=next(x for x in nt.nodes if x.type=='BSDF_PRINCIPLED'); t=nt.nodes.new('ShaderNodeTexImage'); t.image=im
    nt.links.new(t.outputs[0],b.inputs['Base Color']); b.inputs['Roughness'].default_value=.85; return m
def scroll(kind,grade):
    m=image_paper(f'{kind}-{grade}'); pts=[]   # side view in y,z: a roll at the bottom, the sheet standing, a smaller curl at the top
    pts=[(-.30+.24*math.cos(a)*(.55+.45*i/35),.30+.24*math.sin(a)*(.55+.45*i/35)) for i,a in enumerate([math.pi*(-3.0+3.0*i/35) for i in range(36)])]
    y0,z0=pts[-1]; pts+=[(y0+.10*math.sin(math.pi*i/20)+.10*i/20,z0+1.72*i/20) for i in range(1,21)]
    y1,z1=pts[-1]; pts+=[(y1-.17+.17*math.cos(a)*(1-.35*i/20),z1+.17*math.sin(a)*(1-.35*i/20)) for i,a in enumerate([math.pi*2.2*i/20 for i in range(1,21)])]
    v=[];f=[];nx=10;N=len(pts)
    for i,(y,z) in enumerate(pts):
        for j in range(nx+1): x=(j/nx-.5)*1.72; v.append((x+.02*math.sin(i*.9)*(1 if j in(0,nx) else 0),y-.05*(2*j/nx-1)**2,z))
    for i in range(N-1):
        for j in range(nx): a=i*(nx+1)+j; f.append((a,a+1,a+nx+2,a+nx+1))
    o=add(v,f,m); uv=o.data.uv_layers.new(); 
    for l in o.data.loops: i,j=divmod(l.vertex_index,nx+1); uv.data[l.index].uv=(j/nx,(min(1,max(0,(i-36)/20)))*.98+.01)
    s=o.modifiers.new('s','SOLIDIFY'); s.thickness=.025
    seal=mat('seal',(.62,.015,.01),.28,coat=.8)   # as many drops of wax as the grade
    for i in range(grade): x=(i-(grade-1)/2)*.345; lathe([(.15*math.cos(t*math.pi/16),.07*math.sin(t*math.pi/16)) for t in range(9)],seal,loc=(x,-.60,.28),rot=(math.pi/2,0,0))
    if grade>3:
        for s in(-1,1): tube([(s*.93,-.30,.30),(s*1.04,-.30,.30)],.13,BRASS if grade==4 else GOLD); tube([(s*.93,y1-.1,z1),(s*1.04,y1-.1,z1)],.11,BRASS if grade==4 else GOLD)
    for o in GROUP: o.matrix_world=Matrix.Translation((0,0,.12))@Matrix.Rotation(math.radians(-16),4,'Z')@Matrix.Rotation(math.radians(7),4,'Y')@o.matrix_basis
def paper():
    random.seed(5)
    for k in range(4):
        o=[];n=26
        for (ax,az),(bx,bz) in zip([(-.78,-.98),(.78,-.98),(.78,.98),(-.78,.98)],[(.78,-.98),(.78,.98),(-.78,.98),(-.78,-.98)]):
            o+=[(ax+(bx-ax)*i/n+random.uniform(-.02,.02),az+(bz-az)*i/n+random.uniform(-.02,.02)) for i in range(n)]
        v=[(x,-.07*math.sin(x*2.2+k)-.05*(z>.6)*(z-.6)*8*(x>.2),z) for x,z in o]; f=[tuple(range(len(v)))]
        p=add(v,f,mat('rag',(.86-.05*(k%2),.70-.05*(k%2),.46-.05*(k%2)),.9,bump=.35,bscale=4),smooth=False); s=p.modifiers.new('s','SOLIDIFY'); s.thickness=.035
        p.matrix_world=Matrix.Translation((.07*k-.1,-.13*k,1.16-.03*k))@Matrix.Rotation(math.radians((-15,9,-3,5)[k]),4,'Y')
    tube([(-.84,-.56,1.02),(0,-.62,1.0),(.86,-.56,1.06)],.045,ROPE); torus(.1,.035,0,ROPE,loc=(-.02,-.67,1.1),rot=(math.pi/2,0,0)); torus(.1,.035,0,ROPE,loc=(.16,-.67,1.1),rot=(math.pi/2,0,0))
def inkpot(grade):
    prof=curve([(.02,.05),(.7,.03),(.84,.12),(.86,.5),(.78,.72),(.46,.9),(.33,.98),(.33,1.12),(.46,1.18),(.44,1.24)],8)
    lathe(prof+[(r-.06,z+.04 if i<8 else z) for i,(r,z) in reversed(list(enumerate(prof)))],GLASS if grade!=2 else mat('stoneware',(.42,.27,.16),.4,coat=.5,bump=.5,bscale=7))
    lathe([(max(.01,r-.1),z+.05 if i<8 else z) for i,(r,z) in enumerate(prof) if z<.84]+[(.001,.84)],mat('ink',((.045,.07,.22),(.02,.02,.022),(.62,.22,.025),(.20,.075,.02),(.74,.72,.68))[grade-1],.1 if grade<5 else .3,.15 if grade==5 else 0,coat=1))
    torus(.38,.05,1.02,(ROPE,ROPE,BRASS,BRASS,GOLD)[grade-1])
    if grade>3: torus(.86,.05,.16,BRASS if grade==4 else GOLD); torus(.46,.05,1.2,BRASS if grade==4 else GOLD)
    card.scale=(1.15,1,.75); card.location=(.1,1.3,.75)
    pts=curve([(0,0,.5),(.12,0,1.1),(.42,0,1.75),(.92,0,2.35)],8); tube(pts,lambda t:.045*(1-.7*t)+.008,mat('quill',(.85,.72,.45),.5))
    v=[];f=[];random.seed(2); P=pts[9:]
    for i,p in enumerate(P):
        t=i/(len(P)-1); d=(Vector(P[min(i+1,len(P)-1)])-Vector(P[max(0,i-1)])).normalized(); u=Vector((d.z,0,-d.x)); wd=.34*math.sin(math.pi*min(1,t*.9+.08))**.6
        q=Vector(p); v+=[tuple(q-u*wd*(1+random.uniform(-.1,.06))-d*.16+Vector((0,-.07,0))),tuple(q),tuple(q+u*wd*.6*(1+random.uniform(-.12,.08))-d*.16+Vector((0,-.07,0)))]
    for i in range(len(P)-1): a=i*3; f+=[(a,a+1,a+4,a+3),(a+1,a+2,a+5,a+4)]
    add(v,f,mat('goose',((.9,.9,.86),(.30,.30,.33),(.62,.34,.13),(.88,.66,.36),(.95,.96,1))[grade-1],.7),smooth=False)
# ---- light: a window from upper left front, a cool rim from the right, a card behind that only the glass sees
def area(loc,size,e,col,to=(0,0,1),sizey=None):
    l=bpy.data.lights.new('a','AREA'); l.energy=e; l.color=col; l.size=size
    if sizey: l.shape='RECTANGLE'; l.size_y=sizey
    o=bpy.data.objects.new('a',l); sc.collection.objects.link(o); o.location=loc; o.rotation_euler=(Vector(to)-Vector(loc)).to_track_quat('-Z','Y').to_euler(); return o
area((-3.2,-4,4.4),1.1,520,(1,.95,.86),sizey=2.2); area((3.6,-.6,2.2),.9,230,(.55,.72,1),sizey=2.6); area((0,-5,.3),3,60,(1,1,1)).visible_glossy=False   # else the square bottles mirror it
GROUP=[]
cm=mat('card',(1,1,1),1,emit=1); nt=cm.node_tree; tc=nt.nodes.new('ShaderNodeTexCoord'); gr=nt.nodes.new('ShaderNodeTexGradient'); gr.gradient_type='SPHERICAL'; mu=nt.nodes.new('ShaderNodeMath'); mu.operation='MULTIPLY'; mu.inputs[1].default_value=4.6
nt.links.new(tc.outputs['Object'],gr.inputs[0]); nt.links.new(gr.outputs[1],mu.inputs[0]); nt.links.new(mu.outputs[0],next(x for x in nt.nodes if x.type=='BSDF_PRINCIPLED').inputs['Emission Strength'])
card=add([(-1,0,-1),(1,0,-1),(1,0,1),(-1,0,1)],[(0,1,2,3)],cm,'card',False); CARDY=1.05; card.visible_camera=False; card.visible_shadow=False; card.visible_diffuse=False; card.visible_glossy=False
cam=bpy.data.cameras.new('c'); cam.type='ORTHO'; co=bpy.data.objects.new('c',cam); sc.collection.objects.link(co); sc.camera=co
def look(h,scale,el):
    cam.ortho_scale=scale; a=math.radians(el); co.location=(0,-8*math.cos(a),h+8*math.sin(a)); co.rotation_euler=(math.pi/2-a,0,0)
JOBS={}
PL={'attack':('battle',6),'accuracy':('battle',5),'critical':('battle',3),'defence':('guard',6),'dodge':('guard',5),'health':('guard',5),'poison-ward':('guard',3),
 'hp-recovery':('journey',4),'sp-recovery':('journey',4),'load':('journey',4),'walking':('journey',3),'gathering':('journey',3),'crafting':('journey',3),
 'sailors':('sea',3),'reload':('sea',3),'turning':('sea',3),'sight':('sea',3),'healing':('none',3),'sp':('none',3)}
def J(n,f,h,s,e,c): JOBS[n]=(f,h,s,e,c)
for k,(pl,n) in PL.items():
    for st in range(1,n+1): J(f'{k}-{st}',lambda k=k,pl=pl,st=st,n=n:bottle(k,pl,st,n),1.27,2.72,9,True)
    if pl!='none': J('buff-'+k,lambda k=k:SIGN[k](COL[k]),0,2.3 if k not in('dodge','walking','poison-ward','hp-recovery','sailors') else 2.5,4,False)
for k in('whetstone-oil','hilt-wax','fencing-polish','quilted-lining','leather-backing','porters-seam','padded-hatband','linen-cap-lining'):
    for g_ in range(1,6): J(f'sheet-{k}-{g_}',lambda k=k,g_=g_:scroll(k,g_),1.2,2.62,12,False)
for g_ in range(1,6): J(f'ink-{g_}',lambda g_=g_:inkpot(g_),1.18,2.75,12,True)
J('paper',paper,1.14,2.45,6,False)
def stride():   # Swift Stride: the dark boot with a tan cuff, a brass buckle and a white wing at the heel
    g0=len(GROUP)
    k=mat('dark',(.14,.05,.018),.3,coat=.7,bump=.15)
    tube(curve([(-.02,0,1.3),(-.08,0,.4),(-.06,0,-.3),(.2,0,-.62),(.62,0,-.74),(1.0,0,-.8)],10),lambda t:.42-.1*min(1,t*2)+.03*max(0,t-.5) if t<.86 else .30*math.sqrt(max(.02,1-((t-.86)/.14)**2)),k,seg=24)
    lathe(curve([(.4,.66),(.5,.72),(.56,1.14),(.5,1.2),(.42,1.1)],6),mat('tan',(.80,.50,.22),.5,bump=.15),loc=(-.04,0,0),flat=.85)
    box(-.36,1.2,-1.2,-1.02,.3,DARKIN); box(-.38,.12,-1.38,-1.15,.3,DARKIN)
    tube([(-.34,-.12,-.22),(.06,-.42,-.12),(.42,-.3,-.34)],.08,LEATHER); torus(.15,.055,0,GOLD,loc=(.14,-.44,-.16),rot=(math.pi/2,0,0))
    spin(g0,14,(.40,0,-.02),.94)
    for i,(a,l) in enumerate(((-118,.80),(-88,1.0),(-60,1.14),(-34,1.16))):
        o=[(.155*math.sin(t)*(.35+.65*math.sin(t/2))*(1.25-.5*math.cos(t)),.5-.5*math.cos(t)) for t in [2*math.pi*j/40 for j in range(40)]]
        g=len(GROUP); dome([(x,(z-.5)) for x,z in o],.1,mat('white',(.95,.96,1),.6),mat('gap',(.02,.03,.09),.8),.035,puff=1.6); tube([(0,-.1,-.45),(0,-.13,.38)],.022,mat('shaft',(.35,.42,.62),.6))
        M=Matrix.Translation((.16,-.40-.09*i,-.62))@Matrix.Rotation(math.radians(a),4,'Y')@Matrix.Diagonal((l*1.25,1,l*1.0,1))@Matrix.Translation((0,0,.5))
        for q_ in GROUP[g:]: q_.matrix_world=M@q_.matrix_basis.copy()
def workshop():   # Workshop: the hammer over the anvil
    k=mat('anvil',(.34,.36,.42),.38,.75,bump=.15)
    box(-.52,.72,-.18,.14,.3,k); add([(-.5,-.24,-.16),(-.5,.24,-.16),(-.5,.24,.12),(-.5,-.24,.12),(-1.12,0,.1),(-1.12,0,.02)],[(0,1,2,3),(0,1,5),(2,3,4),(0,3,4,5),(1,2,4,5)],k,smooth=False)
    box(-.26,.42,-.72,-.14,.22,k); box(-.5,.66,-1.02,-.7,.32,k)
    g=len(GROUP); tube([(0,-.1,.2),(0,-.1,-1.15)],.095,mat('ash2',(.72,.40,.14),.5,bump=.3,bscale=5)); box(-.46,.46,.0,.44,.24,STEEL); spin(g,-128,(-.12,-.1,.62),.92)
J('swift-stride',stride,0,2.66,4,False); J('workshop',workshop,0,2.3,8,False)
for n,(f,h,s,e,c) in JOBS.items():
    if (only and n not in only) or os.path.exists(f'{out}/r_{n}.png'): continue
    GROUP=[]; f(); card.hide_render=not c; look(h,s,e); R.filepath=f'{out}/r_{n}.png'; bpy.ops.render.render(write_still=True)
    for o in GROUP: bpy.data.objects.remove(o,do_unlink=True)
    print('DONE',n,flush=True)
