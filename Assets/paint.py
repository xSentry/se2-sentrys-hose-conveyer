"""Bake paintable coverage with the same orthographic cameras as Distance0..5."""
import bpy
from pathlib import Path
root=Path(__file__).resolve().parent
for size in (50,150):
    bpy.ops.wm.open_mainfile(filepath=str(root/f'Hose{size}.blend'))
    s=bpy.context.scene
    s.view_settings.view_transform='Raw'
    s.view_settings.look='None'
    s.cycles.samples=4
    s.cycles.use_denoising=False
    s.render.resolution_x=s.render.resolution_y=320
    s.render.image_settings.color_mode='BW'
    s.render.film_transparent=False
    s.world.color=(0,0,0)
    for m in bpy.data.materials:
        if m.name.startswith('AtlasDecal'):continue
        m.use_nodes=True
        nt=m.node_tree
        light=nt.nodes.new('ShaderNodeEmission')
        val=float(m.name=='PaintedMetalColorable')
        light.inputs[0].default_value=(val,val,val,1)
        nt.links.new(light.outputs[0],nt.nodes.get('Material Output').inputs[0])
    c=s.camera
    c.data.ortho_scale=size/100
    for i,pos in enumerate(((0,4,0),(4,0,0),(0,-4,0))):
        c.location=pos
        c.rotation_euler=(-c.location).to_track_quat('-Z','Y').to_euler()
        s.render.filepath=str(root/('Paint%d.png'%(i+(3 if size==150 else 0))))
        bpy.ops.render.render(write_still=True)
