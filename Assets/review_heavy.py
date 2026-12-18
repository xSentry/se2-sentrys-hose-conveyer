"""Render the generated coupling on the SDK receiver, using the deployed rib mesh."""
import bpy,sys,math
from mathutils import Matrix,Vector
from pathlib import Path
s=bpy.context.scene
for o in list(s.objects):
    if o.type=='MESH' and o.name!='Stowed':bpy.data.objects.remove(o,do_unlink=True)
head=bpy.data.objects['Stowed']
head.matrix_world=Matrix.Translation((0,.768,0))@Matrix.Rotation(-math.pi/4,4,'Y')@head.matrix_world
bpy.ops.object.select_all(action='DESELECT')
head.select_set(True)
bpy.context.view_layer.objects.active=head
bpy.ops.object.mode_set(mode='EDIT')
bpy.ops.mesh.separate(type='MATERIAL')
bpy.ops.object.mode_set(mode='OBJECT')
rib=next(o for o in s.objects if o.type=='MESH' and o.data.materials[0].name=='Stowed_Rubber')
for i in range(1,165):
    t=i*.01454*1.5
    a=min(.64,max(0,t-.11)/.66)
    run=max(0,t-.11-.66*.64)
    o=rib.copy()
    s.collection.objects.link(o)
    pivot=Vector((0,.5+(.119+.13708+.00727)*1.5,0))
    offset=Vector((.66*(1-math.cos(a))+run*math.sin(a),min(t,.11)+.66*math.sin(a)+run*math.cos(a),0))
    o.matrix_world=Matrix.Translation(pivot+offset)@Matrix.Rotation(-a,4,'Z')@Matrix.Translation(-pivot)@rib.matrix_world
bpy.ops.object.select_all(action='DESELECT')
bpy.ops.import_scene.fbx(filepath=sys.argv[-1]+'/GameData/Vanilla/Assets/Blocks/Connectors/150/Models/NonFractured/Connector_150_LOD0.fbx',use_image_search=False)
for o in list(bpy.context.selected_objects):
    if o.type!='MESH':continue
    if o.name.startswith('Decals'):bpy.data.objects.remove(o,do_unlink=True);continue
    for slot in o.material_slots:
        key=slot.name.split('.')[0]
        slot.material=bpy.data.materials.get(key) or bpy.data.materials['PaintedMetalDarker']
s.world.color=(.12,.15,.21)
s.render.film_transparent=False
s.render.resolution_x=1200
s.render.resolution_y=1000
s.cycles.samples=12
for suffix,pos in [('connected',(-2.7,4.2,2.4)),('side',(-5,1.3,1.1)),('opposite',(5,1.3,-1.1)),('above',(0,1.3,5)),('below',(0,1.3,-5))]:
    if suffix not in ('connected','side'):
        s.render.resolution_x=720;s.render.resolution_y=600;s.cycles.samples=6
    c=s.camera
    c.location=pos
    c.rotation_euler=(Vector((0,.37,0))-c.location).to_track_quat('-Z','Y').to_euler()
    c.data.ortho_scale=2.92
    s.render.filepath=str(Path(__file__).parent/('heavy-'+suffix+'.png'))
    bpy.ops.render.render(write_still=True)
