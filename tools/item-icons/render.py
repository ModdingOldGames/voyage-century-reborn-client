# Pictures of our own models, 256 x 256 with a clear ground, for item_icons.py:  blender -b -P render.py -- jobs.json
import bpy, json, sys, math, os
from mathutils import Vector, Matrix
jobs=json.load(open(sys.argv[sys.argv.index('--')+1],encoding='utf-8'))
def n(v): return Vector(v).normalized()
def basis(a,ua,b,ub):
    """rotation taking model axis a to screen direction ua and b to ub (screen: x right, y up, z towards the eye)"""
    a,b=n(a),n(b); ua=n((*ua,0)); ub=n((*ub,0)); c=a.cross(b); uc=ua.cross(ub)
    return Matrix((ua,ub,uc)).transposed() @ Matrix((a,b,c))
def view(j):
    k=j['view']; X,Y,Z=(1,0,0),(0,1,0),(0,0,1); N=(0,0,-1)
    if k=='blade': return Matrix.Rotation(math.radians(12),3,n((1,1,0))) @ basis(N,(-1,-1),X,(1,-1))
    if k=='axe': return Matrix.Rotation(math.radians(-14),3,n((1,-1,0))) @ basis(N,(-1,1),X,(-1,-1))
    if k=='pistol': return Matrix.Rotation(math.radians(8),3,'Y') @ basis(X,(-.86,-.5),N,(-.5,.86))
    if k=='longgun': return Matrix.Rotation(math.radians(-10),3,n((1,1,0))) @ basis(N,(1,1),X,(1,-1))
    if k=='parasol': return Matrix.Rotation(math.radians(-24),3,n((1,1,0))) @ basis(N,(-1,1),X,(1,1))
    if k=='body': return Matrix.Rotation(math.radians(4),3,'X') @ Matrix.Rotation(math.radians(180-10),3,'Y')
    # hat: glTF front is -Z; turned to look over the left shoulder of the viewer, seen a little from above
    return Matrix.Rotation(math.radians(j.get('pitch',16)),3,'X') @ Matrix.Rotation(math.radians(180+j.get('yaw',-32)),3,'Y')
s=bpy.context.scene; bpy.ops.wm.read_factory_settings(use_empty=True); s=bpy.context.scene
s.render.engine='CYCLES'; s.cycles.device='CPU'; s.cycles.samples=24; s.cycles.use_denoising=False
s.render.threads_mode='FIXED'; s.render.threads=6
s.render.resolution_x=s.render.resolution_y=256; s.render.film_transparent=True; s.view_settings.view_transform='Standard'
s.render.image_settings.file_format='PNG'; s.render.image_settings.color_mode='RGBA'
w=bpy.data.worlds.new('w'); s.world=w; w.use_nodes=True; w.node_tree.nodes['Background'].inputs[0].default_value=(.8,.87,1,1); w.node_tree.nodes['Background'].inputs[1].default_value=.75
cam=bpy.data.objects.new('cam',bpy.data.cameras.new('cam')); s.collection.objects.link(cam); s.camera=cam; cam.data.type='ORTHO'; cam.location=(0,0,5)
for d,e in (((.55,-.75,-.6),3.2),((-.8,-.1,-.5),.9)):
    l=bpy.data.lights.new('sun','SUN'); l.energy=e; l.angle=.15; o=bpy.data.objects.new('sun',l); o.rotation_mode='QUATERNION'; o.rotation_quaternion=Vector(d).to_track_quat('-Z','Y'); s.collection.objects.link(o)
for j in jobs:
    before=set(bpy.data.objects); bpy.ops.import_scene.gltf(filepath=j['glb'], disable_bone_shape=True)
    new=[o for o in bpy.data.objects if o not in before]; mesh=[o for o in new if o.type=='MESH' and not o.name.startswith('Icosphere')]
    B2G=Matrix(((1,0,0),(0,0,1),(0,-1,0)))   # Blender axes back to the file's glTF axes
    R=(view(j) @ B2G).to_4x4(); pts=[]; dg=bpy.context.evaluated_depsgraph_get()
    for o in mesh:
        m=bpy.data.meshes.new_from_object(o.evaluated_get(dg)); m.transform(R @ o.matrix_world); p=bpy.data.objects.new('p',m); s.collection.objects.link(p); o['p']=p.name; pts+=[v.co.copy() for v in m.vertices]
        for mat in m.materials:
            if not mat or not mat.use_nodes: continue
            for nd in mat.node_tree.nodes:
                if nd.type=='TEX_IMAGE' and j.get('tex'): nd.image=bpy.data.images.load(j['tex']); nd.interpolation='Linear'
                if nd.type=='BSDF_PRINCIPLED': nd.inputs['Roughness'].default_value=j.get('rough',.55); nd.inputs['Specular IOR Level'].default_value=.4
    for o in new: o.hide_render=True
    x0,x1=min(p.x for p in pts),max(p.x for p in pts); y0,y1=min(p.y for p in pts),max(p.y for p in pts); full=max(x1-x0,y1-y0)
    pad=1.0+2*j.get('pad',.06); size=full*pad*j.get('zoom',1); cx,cy=(x0+x1)/2,(y0+y1)/2
    if j.get('zoom',1)<1:                      # crop onto one end: 'ur' upper right, 'ul' upper left, 'll' lower left
        a=j['anchor']; h=size/2; e=size*j.get('pad',.06)
        cx = (x0+x1)/2 if a[1]=='c' else x1+e-h if a[1]=='r' else x0-e+h; cy = y1+e-h if a[0]=='u' else y0-e+h
        if j.get('middle'): cy=(y0+y1)/2
    cam.data.ortho_scale=size; cam.location=(cx,cy,5); cam.data.clip_end=20
    s.render.filepath=j['out']; bpy.ops.render.render(write_still=True)
    for o in list(bpy.data.objects):
        if o not in before: bpy.data.objects.remove(o,do_unlink=True)
