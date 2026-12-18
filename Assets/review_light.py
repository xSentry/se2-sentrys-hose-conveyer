"""Blender lighting and gameplay-distance studies for the parked block."""
import bpy
from pathlib import Path
from mathutils import Vector
root=Path(__file__).parent
s=bpy.context.scene
s.render.film_transparent=False
s.camera.location=(-.7,4,.65)
s.camera.rotation_euler=(-s.camera.location).to_track_quat('-Z','Y').to_euler()
s.camera.data.ortho_scale=1.96
lights=[(o,o.data.energy) for o in s.objects if o.type=='LIGHT']
s.cycles.samples=10
for name,res,ambient,intensity in [('distance',240,.14,.9),('shadow',700,.027,.24),('raking',700,.07,.45)]:
    s.render.resolution_x=s.render.resolution_y=res
    s.world.color=(ambient*.75,ambient,ambient*1.35)
    for o,p in lights:o.data.energy=p*intensity
    if name=='raking':
        bpy.ops.object.light_add(type='SUN')
        sun=bpy.context.object
        sun.data.energy=4
        sun.data.angle=.08
        sun.data.color=(1,.86,.68)
        sun.rotation_euler=Vector((.7,-.5,-1)).to_track_quat('-Z','Y').to_euler()
    s.render.filepath=str(root/('light-'+name+'.png'))
    bpy.ops.render.render(write_still=True)
