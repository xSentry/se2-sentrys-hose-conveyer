"""Run with blender -b Assets/HoseHeavy.blend --python-exit-code 1 -P Assets/check_travel.py."""
import bpy
from mathutils import Vector
from mathutils.bvhtree import BVHTree
bpy.context.view_layer.update()
def housing():
    vs=[];fs=[];names=[]
    for o in bpy.context.scene.objects:
        if o.type!='MESH' or o.name in ('Spool','Stowed'):continue
        for f in o.data.polygons:
            fs.append(tuple(len(vs)+j for j in f.vertices))
            names.append(o.name.split('.')[0])
        vs.extend(o.matrix_world@v.co for v in o.data.vertices)
    return vs,fs,names
p,q,b=housing()
assert q
fixed=BVHTree.FromPolygons(p,q)
for part in ('Stowed','Spool'):
    obj=bpy.data.objects[part]
    vs=[obj.matrix_world@v.co for v in obj.data.vertices]
    fs=[tuple(f.vertices) for f in obj.data.polygons]
    assert fs
    for mm in range(0,921,5):
        head=BVHTree.FromPolygons([v+Vector((0,.001*mm,0)) for v in vs],fs)
        hits={b[j] for i,j in head.overlap(fixed)}
        assert not hits,(part,mm,hits)
    print(part,'clears fixed housing through 920 mm of travel.')
