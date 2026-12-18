"""Render the HeavyCradle poses exported by Tests with --export-travel."""
import bpy,bmesh,sys,json
from mathutils import Matrix,Vector
from mathutils.bvhtree import BVHTree
from pathlib import Path
s=bpy.context.scene
s.render.film_transparent=False
s.world.color=(.12,.15,.21)
s.cycles.samples=6
s.render.resolution_x=s.render.resolution_y=720
s.camera.location=(2.5,4,1.3)
s.camera.rotation_euler=(Vector((0,.4,0))-s.camera.location).to_track_quat('-Z','Y').to_euler()
s.camera.data.ortho_scale=2.65
head=s.objects['Stowed']
bend=s.objects['Spool']
rib=head.copy()
rib.data=head.data.copy()
mesh=bmesh.new()
mesh.from_mesh(rib.data)
bmesh.ops.delete(mesh,geom=[f for f in mesh.faces if rib.data.materials[f.material_index].name!='Stowed_Rubber'],context='FACES')
mesh.to_mesh(rib.data)
mesh.free()
def tree(obj):
    return BVHTree.FromPolygons([obj.matrix_world@v.co for v in obj.data.vertices],[tuple(f.vertices) for f in obj.data.polygons])
fixed={o.name:tree(o) for o in s.objects if o.type=='MESH' and o not in (head,bend)}
root=Path(__file__).parent
outlet=Vector((.549,(1/3-.24138)*1.5,.549))
center=Vector((0,(1/3-.393+.13708+.00727)*1.5,0))
bend.hide_render=True
pieces=[]
for mm,poses in json.loads((root.parent/'bin/travel.json').read_text()).items():
    if '--check-only' not in sys.argv and int(mm) not in (140,500,920):continue
    head.location.y=int(mm)/1000
    for piece in pieces:bpy.data.objects.remove(piece,do_unlink=True)
    pieces.clear()
    for pose in poses:
        piece=rib.copy()
        s.collection.objects.link(piece)
        pieces.append(piece)
        orientation=Vector((0,1,0)).rotation_difference(Vector(pose[3:])).to_matrix().to_4x4()
        piece.matrix_world=Matrix.Translation(outlet+Vector(pose[:3]))@orientation@Matrix.Translation(-center)
    bpy.context.view_layer.update()
    hits={(index,name) for index,piece in enumerate(pieces) for moving in [tree(piece)] for name,other in fixed.items() if moving.overlap(other)}
    for index,name in hits:
        a,b=tree(pieces[index]).overlap(fixed[name])[0]
        print(mm,index,name,s.objects[name].data.polygons[b].center)
    assert not hits,(mm,hits)
    if '--check-only' in sys.argv:continue
    s.render.filepath=str(root/f'pull-{mm}.png')
    bpy.ops.render.render(write_still=True)
# Illustrate the live UI overlay at three remaining lengths. Pull distance
# alone is less than one cell on a 150 m reel.
if '--check-only' not in sys.argv:
    for piece in pieces:piece.hide_render=True
    head.hide_render=True
    gauge=s.objects['Charge']
    s.camera.location=(-1.0,4,.9)
    s.camera.rotation_euler=(Vector((-.20,.32,.6))-s.camera.location).to_track_quat('-Z','Y').to_euler()
    s.camera.data.ortho_scale=1.28
    s.render.resolution_y=320
    gauge.data.materials.clear()
    for name,color in [('rest',(.09,.14,.16)),('normal',(.1,.95,1)),('low',(1,.6,.06)),('critical',(1,.15,.05))]:
        m=bpy.data.materials.new(name)
        m.use_nodes=True
        bs=m.node_tree.nodes.get('Principled BSDF')
        bs.inputs['Base Color'].default_value=(*color,1)
        if name!='rest':
            bs.inputs['Emission Color'].default_value=(*color,1)
            bs.inputs['Emission Strength'].default_value=2
        gauge.data.materials.append(m)
    for remaining,idx in ((.6,1),(.2,2),(.05,3)):
        for f in gauge.data.polygons:
            x=-(gauge.matrix_world@f.center).x/1.5
            f.material_index=idx if round((x-.085)/.042+4.5)<remaining*10 else 0
        s.render.filepath=str(root/f'gauge-{int(remaining*100)}.png')
        bpy.ops.render.render(write_still=True)
