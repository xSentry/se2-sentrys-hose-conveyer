"""Run blender -b --python-exit-code 1 -P Assets/check_bay.py after export."""
from pathlib import Path
import bpy
from mathutils import Vector
from mathutils.bvhtree import BVHTree

assets=Path(__file__).resolve().parents[1]/"mods/Sentry's Hose Conveyer/Assets"
for kind in ('LOD','Damage'):
    for lod in range(3):  # The distant replacement is a closed box.
        path=assets/f'HoseHeavy_{kind}{lod}.fbx'
        bpy.ops.wm.read_factory_settings(use_empty=True)
        bpy.ops.import_scene.fbx(filepath=str(path),use_image_search=False)
        bpy.context.view_layer.update()
        vertices=[]
        faces=[]
        for obj in bpy.context.scene.objects:
            if obj.type!='MESH' or obj.name in ('Spool','Stowed'):continue
            base=len(vertices)
            faces.extend(tuple(base+i for i in p.vertices) for p in obj.data.polygons)
            vertices.extend(obj.matrix_world@v.co for v in obj.data.vertices)
        tree=BVHTree.FromPolygons(vertices,faces)
        # From inside the bay, check the rear perimeter and all four walls.
        rear=(1/3-(.545 if lod else .565))*1.5
        for side in (Vector((1,0,0)),Vector((0,0,1)),Vector((-1,0,0)),Vector((0,0,-1))):
            across=Vector((side.z,0,-side.x))
            for i in range(-60,61):
                for offset in (-.02,-.002,.002,.02):
                    target=side*(.711+offset)+across*(i*.01)+Vector((0,rear,0))
                    origin=Vector((0,.18,0))
                    hit,n,_,distance=tree.ray_cast(origin,target-origin)
                    assert hit and distance<=(target-origin).length+.0001,(path,target,hit)
                    assert n.dot(target-origin)<0,(path,target,hit,n)
        # Probe the outward-facing sleeve between cartridge and back plate.
        for i in range(1,21):
            y=rear+(.5-1.5*.35-rear)*i/21
            hit,n,_,d=tree.ray_cast(Vector((.30,y,.549)),Vector((1,0,0)))
            assert hit and .40<hit.x<.49 and n.x<0,(path,hit,n)
        print(path.name,'bay and sleeve passed')
