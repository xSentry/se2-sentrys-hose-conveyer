"""Render the three block references, both sides, the two shoes and empty cradle."""
import bpy,sys
from pathlib import Path
root=Path(__file__).parent
for size in (('Heavy',) if '--heavy-only' in sys.argv else ('50','150','Heavy')):
    bpy.ops.wm.open_mainfile(filepath=str(root/f'Hose{size}.blend'))
    s=bpy.context.scene
    s.world.color=(.12,.15,.21)
    s.render.film_transparent=False
    s.render.resolution_x=s.render.resolution_y=1000
    s.cycles.samples=10
    if size=='Heavy':
        from mathutils import Vector
        s.camera.location=(-2.04,4,2.1)
        s.camera.rotation_euler=(-s.camera.location).to_track_quat('-Z','Y').to_euler()
    s.camera.data.ortho_scale=(.5 if size=='50' else 1.5)*1.58
    s.render.filepath=str(root/f'review-{size}.png')
    bpy.ops.render.render(write_still=True)
    if size!='Heavy':continue
    s.camera.location=(2.04,4,2.1)
    s.camera.rotation_euler=(-s.camera.location).to_track_quat('-Z','Y').to_euler()
    s.render.filepath=str(root/'cradle-right.png')
    bpy.ops.render.render(write_still=True)
    s.camera.location=(-1.08,4,1.05)
    s.camera.rotation_euler=(-s.camera.location).to_track_quat('-Z','Y').to_euler()
    s.camera.data.ortho_scale=2.06
    s.render.filepath=str(root/'cradle-main.png')
    bpy.ops.render.render(write_still=True)
    s.camera.location=(0,4,.28)
    s.camera.rotation_euler=(-s.camera.location).to_track_quat('-Z','Y').to_euler()
    s.camera.data.ortho_scale=1.85
    s.render.filepath=str(root/'cradle-front.png')
    bpy.ops.render.render(write_still=True)
    for label,point,offset,span in (
        ('shoes',(.0,.00,-.565),(-.74,4,1.04),1.58),
        ('shoe-detail',(.55,.14,-.558),(-2.2,4,1.52),.57)):
        s.camera.location=Vector(point)+Vector(offset)
        s.camera.rotation_euler=(-Vector(offset)).to_track_quat('-Z','Y').to_euler()
        s.camera.data.ortho_scale=span
        s.render.resolution_y=550
        s.render.filepath=str(root/(label+'.png'))
        bpy.ops.render.render(write_still=True)
    s.camera.location=(0,4,.28)
    s.camera.rotation_euler=(-s.camera.location).to_track_quat('-Z','Y').to_euler()
    s.camera.data.ortho_scale=1.85
    s.render.resolution_y=1000
    for o in s.objects:
        if o.name in ('Stowed','Spool'):o.hide_render=True
    s.render.filepath=str(root/'cradle-empty.png')
    bpy.ops.render.render(write_still=True)
