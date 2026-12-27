
# Blender: renders the right boot of our own Gun Captain's Jerkin model (OpenVCO-CompanyModels 3490067, CC-BY-SA-4.0)
# from the side, warm key light from the front, blue rim light from behind, transparent background.
import bpy, sys, mathutils, math
argv=sys.argv[sys.argv.index('--')+1:]; glb, out = argv[0], argv[1]
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=glb)
for o in list(bpy.context.scene.objects):
    if o.type=='MESH' and o.name.startswith('Icosphere'): bpy.data.objects.remove(o)
meshes=[o for o in bpy.context.scene.objects if o.type=='MESH']
import bmesh
for o in meshes:
    for mod in list(o.modifiers): o.modifiers.remove(mod)   # rest pose: drop the armature
    bm=bmesh.new(); bm.from_mesh(o.data)
    gone=[v for v in bm.verts if (o.matrix_world@v.co).x<0.004 or (o.matrix_world@v.co).z>0.55]
    bmesh.ops.delete(bm,geom=gone,context='VERTS'); bm.to_mesh(o.data); bm.free()
dg=bpy.context.evaluated_depsgraph_get()
pts=[]
for o in meshes:
    e=o.evaluated_get(dg); m=e.to_mesh()
    for v in m.vertices:
        w=o.matrix_world@v.co; pts.append(w)
    e.to_mesh_clear()
zs=[p.z for p in pts]; zmin,zmax=min(zs),max(zs); H=zmax-zmin
foot=[p for p in pts if p.z<0.42]
print('height',H,'zmin',zmin,'foot pts',len(foot))
# right foot: the side with the larger x
xs=sorted(p.x for p in foot); mid=(xs[0]+xs[-1])/2
right=[p for p in foot if p.x>mid]
c=mathutils.Vector((sum(p.x for p in right)/len(right),sum(p.y for p in right)/len(right),sum(p.z for p in right)/len(right)))
lo=mathutils.Vector((min(p.x for p in right),min(p.y for p in right),min(p.z for p in right)))
hi=mathutils.Vector((max(p.x for p in right),max(p.y for p in right),max(p.z for p in right)))
print('right boot box',lo,hi)
# hide the left leg by a boolean-free trick: a camera looking from +x sees the right boot in front
scene=bpy.context.scene
cam=bpy.data.objects.new('cam',bpy.data.cameras.new('cam')); scene.collection.objects.link(cam); scene.camera=cam
cam.data.type='ORTHO'; size=max(hi.z-lo.z,hi.y-lo.y)*1.15; cam.data.ortho_scale=size
target=mathutils.Vector((c.x,(lo.y+hi.y)/2,(lo.z+hi.z)/2))
cam.location=target+mathutils.Vector((3.0,-0.9,0.25))
d=target-cam.location; cam.rotation_euler=d.to_track_quat('-Z','Y').to_euler()
cam.rotation_euler.rotate_axis('Z',math.radians(float(argv[2]) if len(argv)>2 else 0))
def light(name,kind,energy,color,loc):
    l=bpy.data.objects.new(name,bpy.data.lights.new(name,kind)); l.data.energy=energy; l.data.color=color; l.location=loc
    dd=target-l.location; l.rotation_euler=dd.to_track_quat('-Z','Y').to_euler(); scene.collection.objects.link(l)
light('key','AREA',500,(1.0,0.72,0.4),target+mathutils.Vector((2.2,-2.2,1.0)))
light('rim','AREA',1400,(0.35,0.6,1.0),target+mathutils.Vector((-1.5,2.0,0.9)))
light('fill','AREA',30,(1.0,0.9,0.8),target+mathutils.Vector((2.5,0.5,-0.4)))
scene.render.engine='BLENDER_EEVEE' if 'BLENDER_EEVEE' in [e.identifier for e in bpy.types.RenderSettings.bl_rna.properties['engine'].enum_items] else 'BLENDER_EEVEE_NEXT'
scene.render.film_transparent=True
scene.render.resolution_x=scene.render.resolution_y=768
scene.world=bpy.data.worlds.new('w'); scene.world.color=(0.02,0.03,0.05)
scene.render.filepath=out
bpy.ops.render.render(write_still=True)
