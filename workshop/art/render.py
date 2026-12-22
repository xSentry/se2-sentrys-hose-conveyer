"""Render the production hose meshes and their studio lighting for the Workshop."""
from pathlib import Path
import bpy
from mathutils import Vector

repo=Path(__file__).resolve().parents[2]
out=repo/"outputs/catalog"
out.mkdir(parents=True,exist_ok=True)
for name,source,angle in [
    ("Banner","Heavy",(-1.35,4,1.14)),
    ("Compact","50",(-2.2,4,1.85)),
    ("Industrial","150",(2.3,4,2.1)),
    ("Heavy","Heavy",(-2.04,4,2.1))]:
    bpy.ops.wm.open_mainfile(filepath=str(repo/"Assets"/f"Hose{source}.blend"))
    scene=bpy.context.scene
    scene.camera.location=angle
    scene.camera.rotation_euler=(-Vector(angle)).to_track_quat("-Z","Y").to_euler()
    scene.camera.data.ortho_scale=(.5 if source=="50" else 1.5)*1.78
    scene.render.film_transparent=True
    scene.render.resolution_percentage=100
    scene.render.resolution_x=scene.render.resolution_y=1180
    scene.render.image_settings.file_format="PNG"
    scene.render.image_settings.color_mode="RGBA"
    scene.cycles.samples=16
    scene.cycles.use_denoising=True
    scene.render.filepath=str(out/(name+".png"))
    bpy.ops.render.render(write_still=True)
