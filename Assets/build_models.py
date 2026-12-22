"""Blender 5.2, metres. Design coordinates are right, up, depth behind the face."""
import bpy, math, sys, json
from pathlib import Path
from math import sin,cos,tau
from mathutils import Vector
root=Path(__file__).resolve().parent
assets=root.parent/"mods/Sentry's Hose Conveyer/Assets"
P,Y,D,R,C,E='PaintedMetalColorable PaintedMetalYellow PaintedMetalDarker Rubber Chrome EmissiveGreen'.split()
cx=-.084
def mesh(name,verts,faces,mat,bevel=0,axis=None):
    if len(faces)==1:
        # Keep detail decals single sided and face them away from the casting.
        f=faces[0]
        def to_world(p):
            x,y,z=axis(*p) if axis else p
            return Vector((-x,-z,y))
        a,b,c=[to_world(verts[j]) for j in f[:3]]
        if (b-a).cross(c-a).dot(to_world((0,0,1))-to_world((0,0,0)))>0:
            faces=[list(reversed(f))]
    if axis:
        verts=[axis(*v) for v in verts]
    if heavy and name in ('Face casting','Well','Recess'):
        # Relief at the feed only. Keep the bevel width around the other corners.
        verts=[(x-.009 if x<-.47 else x,y+.009 if y>.47 else y,z)
               if x<-.39 and y>.39 and max(-x,y) in (.474,.48)
               else (x,y,z) for x,y,z in verts]
    if heavy and name in ('Cartridge','Reel throat'):
        # Oval inboard section clears the swept diameter of the dock.
        def relieved(x,y,z):
            shift=max(0,(x-y+.732)*.31)
            return x-shift,y+shift,z
        verts=[relieved(*v) for v in verts]
    if heavy and section=='Instrument':
        verts=[(x,y,z+.084) for x,y,z in verts]
    if section=='Stowed':
        # The compact head points out of the bay. Local +Y is the hose tail.
        if heavy:verts=[((x-z+.036)*.70710678,(x+z-.036)*.70710678,seatZ-(y+.105)) for x,y,z in verts]
        elif S<1:verts=[(cx+(x-cx)*k,seatY-(z-.036)*k,seatZ+(y+.105)*k) for x,y,z in verts]
        else:verts=[(cx+(x-cx)*k,seatY+(y+.105)*k,seatZ+(z-.036)*k) for x,y,z in verts]
    geo=bpy.data.meshes.new(name)
    geo.from_pydata([(-x*S,(depth/2-z)*S,y*S) for x,y,z in verts],[],faces)
    geo.update()
    # Metre-scaled box projections, with tangent orientation fixed on opposite faces.
    uv=geo.uv_layers.new(name='Surface')
    for poly in geo.polygons:
        n=poly.normal
        projection=max(range(3),key=lambda j:abs(n[j]))
        for li in poly.loop_indices:
            v=geo.vertices[geo.loops[li].vertex_index].co
            uv.data[li].uv=(v[(projection+1)%3]*(1 if n[projection]>=0 else -1),v[(projection+2)%3])
    if section=='Spool':
        mat=section+'_Chrome'
    elif section=='Stowed':
        mat='Stowed_'+(R if mat==D else mat)
    elif lod and mat==R:
        mat=D
    geo.materials.append(bpy.data.materials[mat])
    o=bpy.data.objects.new(name,geo)
    bpy.context.collection.objects.link(o)
    o['section']='Fracture_03' if section=='Instrument' else section
    if bevel and lod==0 and not (heavy and name in ('Chassis','Console','Control fascia','Grip')) and name in ('Chassis','Wall flange','Face casting','Shoulder','Console','Reel cassette','Return key','Catch','Grip','Control fascia'):
        mod=o.modifiers.new('Machined edges','BEVEL')
        mod.width=bevel*S
        mod.segments=1
        mod.limit_method='ANGLE'
        mod.angle_limit=.6
    return o

def box(name,x,y,z,w,h,d,m,c=.005,axis=None):
    if heavy and name in ('Grip rib','Latch'):
        # Only the two tread surfaces and the wear face of each latch
        # are exposed. The remaining faces are inside the grip or lug.
        if name=='Grip rib':
            for sign in (-1,1):
                mesh(name,[(x+i*w/2,y+j*h/2,z+sign*d/2) for i,j in
                    ((-1,-1),(-1,1),(1,1),(1,-1))],[(0,1,2,3)],m,axis=axis)
        else:
            corners=[axis(x+w/2,y+i*h/2,z+j*d/2) for i,j in ((-1,-1),(-1,1),(1,1),(1,-1))]
            mesh(name,corners,[(0,1,2,3)],m)
        return
    if name in ('Valve slit','Strut insert','Brace cap','Scale tick','Index','Panel joint','Vent rib','Port seam','Diagonal grip','Catch mark','Lock split','Latch recess','Pivot ear','Compact side vent','Service strip','Vent','Grip tread','Warning dash'):
        z-=d/2
        if name=='Vent':
            mesh('Vent lip',[(x+i*w/2,y+h/2+j*.0015,z-.0005) for i,j in ((-1,-1),(-1,1),(1,1),(1,-1))],[(0,1,2,3)],C,axis=axis)
        mesh(name,[(x+i*w/2,y+j*h/2,z) for i,j in ((-1,-1),(-1,1),(1,1),(1,-1))],[(0,1,2,3)],m,axis=axis)
        return
    a,b=w/2,h/2
    r=min(c,a*.8,b*.8)
    pts=[(-a+r,-b),(a-r,-b),(a,-b+r),(a,b-r),(a-r,b),(-a+r,b),(-a,b-r),(-a,-b+r)]
    if not r:pts=pts[::2]
    n=len(pts)
    if name=='Level':
        mesh(name,[(x+i,y+j,z-d/2) for i,j in pts],[list(range(n))],m)
        return
    if name in ('Shutter bridge','Shutter','Lock jaw','Guide bed','Extractor track','Service backplate','Hatch reinforcement','Guard','Gauge lens','Gauge boot','Gauge rim','Bridge gasket','Lens recess','Ceramic lens','Switch surround'):
        mesh(name,[(x+i,y+j,z+k*d/2) for k in (-1,1) for i,j in pts],
             [list(range(n))]+[(i,i+n,(i+1)%n+n,(i+1)%n) for i in range(n)],m,axis=axis)
        return
    # Omit mounting faces buried in the bay, leaving removable parts closed.
    caps=[list(range(n))]
    if not (heavy and name in ('Cabinet lug','Shoe mount','Sole plate','Vent housing','Gauge carrier','Lens','Control fascia','Console','Well','Guide edge','Guide rail','Cleat','Cradle saddle','Pad')):
        caps.append(list(reversed(range(n,n*2))))
    mesh(name,[(x+i,y+j,z+k*d/2) for k in (-1,1) for i,j in pts],
         caps+[(i,i+n,(i+1)%n+n,(i+1)%n) for i in range(n)],m,min(.003,d*.18),axis)

def lathe(name,x,y,profile,m,axis=None,n=None,span=(0,tau)):
    n=n or (segments if name in ("Safety rim","Drum lip","Drum well","Bearing","Spool") else min(segments,12))
    pts=[];faces=[]
    closed=span==(0,tau)
    for i in range(n+int(not closed)):
        a=span[0]+i*(span[1]-span[0])/n
        pts.extend((x+cos(a)*r,y+sin(a)*r,z) for r,z in profile)
    k=len(profile)
    for i in range(n):
        for j in range(k):
            a=i*k+j;b=i*k+(j+1)%k
            faces.append((a,(a+k)%len(pts),(b+k)%len(pts),b))
    if not closed:faces.extend([list(reversed(range(k))),list(range(n*k,n*k+k))])
    mesh(name,pts,faces,m,axis=axis)

def ring(name,x,y,z,r,h,m,bore=.0003,axis=None,n=None):
    if name in ('Captive head','Guide axle','Anchor seat','Anchor head','Stud','Flush fastener','Stud head','Hatch screw','Cassette socket','Cassette stud','Hub rivet','Bolt','Hex','Anchor hex','Console screw','Socket'):
        pts=[(x+r*cos(a*tau/n),y+r*sin(a*tau/n),z) for a in range(n)]
        mesh(name,pts,[list(range(n))],m,axis=axis)
        return
    b=min(h*.21,(r-bore)*.23,.006)
    lathe(name,x,y,[(bore,z),(r-b,z),(r,z+b),(r,z+h),(bore,z+h)],m,axis,n)

def octagon(w,h,c,z):
    return [(-w+c,-h,z),(w-c,-h,z),(w,-h+c,z),(w,h-c,z),(w-c,h,z),(-w+c,h,z),(-w,h-c,z),(-w,-h+c,z)]

def trim(name,axis,profile,m):
    points=[p for r,c,z in profile for p in octagon(r,r,c,z)]
    faces=[]
    for i in range(len(profile)):
        j=(i+1)%len(profile)
        for k in range(8):
            n=(k+1)%8
            faces.append((8*i+k,8*i+n,8*j+n,8*j+k))
    mesh(name,points,faces,m,axis=axis)

sdk=Path(sys.argv[sys.argv.index('--')+1]) if '--' in sys.argv else Path(r"C:\Program Files (x86)\Steam\steamapps\common\Space Engineers 2 - Mod SDK")
vanilla=sdk/'GameData/Vanilla/Assets'
atlas='ConveyorsAtlas'

def sdk_shell(o,transform,mat):
    import bmesh
    g=o.data
    decal=o.name.startswith('Decals')
    o.data.transform(transform)
    o.matrix_world=transform.Identity(4)
    bm=bmesh.new()
    bm.from_mesh(g)
    if decal:
        unwanted=[p for p in bm.faces if not g.materials[p.material_index].name.startswith(TR)]
        bmesh.ops.delete(bm,geom=unwanted,context='FACES')
    # Clip only the docking head, preserving the factory enclosure and trim UVs.
    bmesh.ops.bisect_plane(bm,geom=list(bm.verts)+list(bm.edges)+list(bm.faces),
        dist=.00001,plane_co=(0,.021 if S<1 else .034,0),plane_no=(0,1,0),clear_outer=True)
    if heavy:
        # Open the stock rear casting all the way to the recessed parking bay.
        cover=[f for f in bm.faces if abs(f.calc_center_median().y)<.005 and abs(f.normal.y)>.99]
        bmesh.ops.delete(bm,geom=cover,context='FACES')
        inside=[v for v in bm.verts if v.co.y>-.324 and max(abs(v.co.x),abs(v.co.z))<.685]
        bmesh.ops.delete(bm,geom=inside,context='VERTS')
    bm.to_mesh(g)
    bm.free()
    uv=g.uv_layers.active
    uv.name='Surface'
    for i,slot in enumerate(list(g.materials)):
        if decal:
            g.materials[i]=bpy.data.materials[TR]
        elif slot.name.startswith(atlas):g.materials[i]=mat
        elif slot.name.startswith(P):
            g.materials[i]=bpy.data.materials[P]
        else:
            g.materials[i]=mat
            for poly in g.polygons:
                if poly.material_index==i:
                    for li in poly.loop_indices:
                        uv.data[li].uv=swatch(D,uv.data[li].uv)
    o['section']='Fracture_01'
    if decal:
        o.hide_render=True
TR='AtlasDecal_Trims01'
def swatch(name,uv):
    # Sample worn steel, rubber, bare metal and safety paint on the stock atlas.
    x,y=uv
    if name==Y:return (.49+x*.46,.88+y*.105)
    if name==C:return (.49+x*.52,.687+y*.095)
    if name==R:return (.277+x*.077,.427+y*.058)
    return (.214+x*.112,.324+y*.052)

def sdk_ports():
    # Keep authored primary UVs on the SDK hatch surfaces. Static yellow details
    # use the yellow strip of that same atlas to stay within SE2's 8-part limit.
    if lod==3:return
    mat=bpy.data.materials.new(atlas)
    mat.use_nodes=True
    tex=mat.node_tree.nodes.new('ShaderNodeTexImage')
    tex.image=bpy.data.images.load(str(vanilla/'BlockMaterials/ConveyorsAtlas/ConveyorsAtlas_albedo.png'))
    mat.node_tree.links.new(tex.outputs['Color'],mat.node_tree.nodes.get('Principled BSDF').inputs['Base Color'])
    finish_surfaces()
    trim_mat=bpy.data.materials.new(TR)
    if lod>1:return
    merged=lod==1 and S>1
    f=next((vanilla/'Blocks/Connectors'/str(size)/'Models/NonFractured').glob('*LOD1.fbx' if lod==1 else '*LOD0.fbx'))
    bpy.ops.object.select_all(action='DESELECT')
    bpy.ops.import_scene.fbx(filepath=str(f),use_image_search=False)
    source=list(bpy.context.selected_objects)
    # The FBX root carries centimetre conversion and the coordinate basis.
    # Preserve the complete transform before discarding the parent objects.
    transforms={o:o.matrix_world.copy() for o in source if o.type=='MESH'}
    for o,matrix in transforms.items():
        o.parent=None
        o.matrix_world=matrix
    bpy.context.view_layer.update()
    groups={'Back':'01','Left':'02','Right':'05','Top':'04','Bottom':'01'}
    found=0
    for o in source:
        key=next((k for k in groups if 'Conveyor_'+k+'_' in o.name),None)
        if merged:
            key='Back' if o.name=='Conveyors' else None
        if o.type=='MESH' and o.name.startswith(('Body','Connector_L','Decals')):
            if lod==1 and (S<1 or heavy) and o.name.startswith('Decals'):
                bpy.data.objects.remove(o,do_unlink=True)
                continue
            sdk_shell(o,transforms[o],mat)
            if S<1 and lod==1:found+=1
        elif key and o.type=='MESH':
            found+=1
            g=o.data
            if merged:
                import bmesh
                bm=bmesh.new()
                bm.from_mesh(g)
                front=[v for v in bm.verts if (o.matrix_world@v.co).y>0]
                bmesh.ops.delete(bm,geom=front,context='VERTS')
                bm.to_mesh(g)
                bm.free()
            for poly in g.polygons:
                if not g.materials[poly.material_index].name.startswith(Y):continue
                for li in poly.loop_indices:
                    xyz=o.matrix_world@g.vertices[g.loops[li].vertex_index].co
                    # Project in the face plane. Using world height here put
                    # the top at V=1.015 and the bottom in the silver strip.
                    normal=o.matrix_world.to_3x3()@poly.normal
                    drop=max(range(3),key=lambda j:abs(normal[j]))
                    u,v=swatch(Y,(xyz[(drop+1)%3],xyz[(drop+2)%3]))
                    assert .045<u<.955 and .79<v<.97,(o.name,u,v)
                    g.uv_layers.active.data[li].uv=(u,v)
            g.materials.clear()
            g.materials.append(mat)
            g.uv_layers.active.name='Surface'
            o['fracture']='Fracture_'+groups[key]
            if lod:o['section']=o['fracture']
            else:assert 'Conveyor_' in o['section']
        else:bpy.data.objects.remove(o,do_unlink=True)
    assert found==(1 if S<1 or merged else 5),found
    bpy.ops.object.select_all(action='SELECT')
    bpy.context.view_layer.objects.active=next(iter(bpy.context.scene.objects))
    bpy.ops.object.transform_apply(location=True,rotation=True,scale=True)
    if heavy and not lod:
        # Keep the stock socket outlines, sections and UVs. Collapse redundant
        # edge loops on the sub-centimetre bevels to budget for the hose ribs.
        for port in bpy.context.scene.objects:
            if 'Conveyor_' not in port.name:continue
            modifier=port.modifiers.new('Port bevels','DECIMATE')
            modifier.ratio=.37 if port.name.startswith('Small') else .54
            bpy.context.view_layer.objects.active=port
            bpy.ops.object.modifier_apply(modifier=modifier.name)

def casing_details():
    # Project the small stamped details at the factory decal positions.
    rear=lambda x,y,z:(-x,y,depth-z)
    def mark(axis,x,y,w,h,z,m=R,a=0):
        mesh('Stamp',[(x+u*cos(a)-v*sin(a),y+u*sin(a)+v*cos(a),z)
            for u,v in ((-w/2,-h/2),(w/2,-h/2),(w/2,h/2),(-w/2,h/2))],[(0,1,2,3)],m,axis=axis)
    for i in (-1,1):
        for j in (-1,1):
            if S<1:
                mark(rear,i*.439,j*.439,.065,.014,-.0002,R,i*j*tau/8)
                mark(rear,i*.439,j*.439-.009,.061,.003,-.0004,C,i*j*tau/8)
            else:
                for x,y in ((.45,.473),(.479,.445)):
                    ring('Flush fastener',i*x,j*y,-.00085,.0041,.002,D,axis=rear,n=6)
        if S<1:
            mark(rear,0,i*.472,.259,.034,-.0003,D)
            mark(rear,0,i*.472,.251,.029,-.00065,P)
            mark(rear,0,i*.472,.191,.006,-.0009,D)
        for axis in (lambda x,y,z:(i*(.5-z),y,depth-x),lambda x,y,z:(y,i*(.5-z),depth-x)):
            for j in (-1,1):
                if S<1:
                    for x in (.037,.458):
                        ring('Flush fastener',x,j*.178,-.001,.009,.002,R,axis=axis,n=8)
                    for n in range(7):
                        mark(axis,.164+n*.028,j*.117,.009,.039,-.001,D)
                        mark(axis,.158+n*.028,j*.117,.002,.039,-.0012,C)
                else:
                    for x,y in ((.027,.445),(.055,.474),(.279,.474),(.307,.445)):
                        ring('Flush fastener',x,j*y,-.0015,.004,.002,D,axis=axis,n=5)
            if S<1:
                mark(axis,.252,-.368,.218,.127,-.001,D)
                mark(axis,.252,-.368,.209,.118,-.0015,P)
                mark(axis,.252,-.368,.194,.099,-.002,R)
                for n in range(7):
                    for j in (-1,1):
                        mark(axis,.18+n*.024,-.368,.005,.103,-.0025,P,j*.46)
                mark(axis,.252,.36,.13,.177,-.0006,D)
                mark(axis,.252,.36,.124,.171,-.001,P)
            else:
                for u in range(3 if heavy else 4):
                    for v in range(4):
                        mark(axis,.104+u*.016,.21+v*.016,.005,.005,-.0016,D)

def collar():
    # The four hard-shouldered guards share the embossed half of row zero.
    profile=[(.306,.052),(.306,.023),(.320,.005),
             (.370,.005),(.385,.023),(.385,.049)]
    for q in range(4):
        verts=[];faces=[];coords=[]
        width=tau/4-.094
        n=22
        for j in range(len(profile)-1):
            for i in range(n+1):
                a=q*tau/4+.047+width*i/n
                for l in (j,j+1):
                    r,z=profile[l]
                    verts.append((cx+r*cos(a),r*sin(a),z))
                    coords.append((.502+.496*i/n,1-(.04+.92*l/5)/8))
                if i:
                    v=len(verts)-1
                    faces.append((v-3,v-2,v,v-1))
        obj=mesh('Enamel guard',verts,faces,Y)
        obj['crown']=1
        g=obj.data
        for f in g.polygons:
            f.use_smooth=True
            for li in f.loop_indices:g.uv_layers.active.data[li].uv=coords[g.loops[li].vertex_index]
        a=q*tau/4
        def radial(x,y,z):return (cx+x*cos(a)-y*sin(a),x*sin(a)+y*cos(a),z)
        # Hollow key over a separate smoked insert. The underside is open.
        loops=[(.043,.019,.005,.034),(.040,.019,.006,.003),
               (.037,.017,.005,-.002),(.030,.012,.007,-.002),
               (.027,.010,.006,.004),(.027,.010,.006,.012)]
        verts=[(.346+x,y,z) for w,h,c,d in loops for x,y,z in octagon(w,h,c,d)]
        faces=[]
        for r in range(len(loops)-1):
            for i in range(8):
                j=(i+1)%8
                faces.append((r*8+i,r*8+j,r*8+j+8,r*8+i+8))
        mesh('Recessed key',verts,faces,D,axis=radial)
        mesh('Insulator',[(.346+x,y,z) for x,y,z in octagon(.029,.011,.006,.010)],[list(range(8))],R,axis=radial)
        mesh('Lens glint',[(.346+x,y,.009) for x,y in [(-.016,.005),(.016,.005),(.016,.006),(-.016,.006)]],[(0,1,2,3)],C,axis=radial)
    # Exposed annular seat visible in the small gaps between keys and guards.
    machined('Lock seat',[(.307,.024),(.383,.024)],D,1,lambda x,y,z:(cx+x,y,z),32)


def bulk_reel():
    global section
    if lod==3:
        mat=bpy.data.materials.new('SentryFinish')
        box('Distant',0,0,depth/2,.978,.978,depth,P,.045)
        g=bpy.context.scene.objects[0].data
        g.materials[0]=mat
        for f in g.polygons:
            for i in f.loop_indices:
                p=g.vertices[g.loops[i].vertex_index].co/S
                if f.normal.y>.9:
                    g.uv_layers.active.data[i].uv=((3800-318*p.x)/4096,1-(1280-318*p.z)/4096)
                    continue
                g.uv_layers.active.data[i].uv=((2232+336*(5 if f.normal.y<-.9 else 4)+318*p.x)/4096,1-(768-318*p.z)/4096)
        return
    if not lod:
        casing_details()
        box('Cabinet lug',0,-.473,.133,.39,.043,.202,P,.008)
        for i in range(2,10):
            box('Vent',.043*(i-5.5),-.473,.031,.023,.022,.003,R,0)
        trim('Housing gasket',lambda x,y,z:(x,y,z),[(.49,.056,.305),(.49,.056,.351),(.478,.045,.351),(.478,.045,.305)],R)
        trim('Panel seam',lambda x,y,z:(x,y,z),[(.485,.056,.107),(.477,.052,.107),(.477,.052,.11),(.485,.056,.11)],D)
    section='Fracture_03'
    # Close the entire bay on the same octagonal rim, including the
    # asymmetric clearance cut at the feed. Keep the chassis behind the bake.
    rear=.545 if lod else .565
    rim=(.474,.04,rear)
    box('Chassis',0,0,.607 if lod==2 else .609,.976,.976,.118 if lod==2 else .048,P,.052)
    trim('Face casting',lambda x,y,z:(x,y,z),[(.488,.053,.108),(.496,.062,.127),(.496,.062,.307),(.48,.04,.307),(.48,.04,rear),rim,(.474,.04,.108)],P)
    mesh('Recess' if lod else 'Well',octagon(rim[0],*rim),[list(range(8))],D)
    if not lod:
        for side in (-1,1):
            box('Guide rail',side*.467,-.028,.275,.032,.378,.32,D,.014)
            if side<0:box('Guide edge',side*.469,0,.103,.036,.296,.032,Y,.009)
            for y in ((-.122,.122) if side<0 else ()):
                ring('Anchor seat',side*.469,y,.086,.009,.002,D,n=8)
                ring('Hex',side*.469,y,.085,.005,.002,C,n=6)
            for y in (-.175,.175):
                ring('Anchor seat',side*.45,y,.111,.011,.003,C,n=6)
        box('Cradle saddle',0,-.471,.36,.432,.038,.216,D,0)
        for side in (-1,1):
            box('Shoe mount',side*.373,-.435,.369,.156,.095,.392,D,.013)
            box('Sole plate',side*.373,-.469,.359,.176,.027,.421,C,.006)
            def anchor(x,y,z):
                ring('Anchor seat',x,y,z,.016,.002,R,n=8)
                box('Stud block',x,y,z-.003,.023,.023,.007,C,.006)
                ring('Anchor hex',x,y,z-.007,.006,.002,R,n=6)
            anchor(side*.321,-.435,.172)
            def jaw(x,y,z):
                y-=.120
                return (side*((x-y)*.70710678),(x+y)*.70710678,z)
            # The bumper is stepped back inside the chamfered lip. Per-face
            # UVs keep the wear on the moving claw independent of the base.
            def casting(name,cy,rx,ry,z,end,plate):
                profiles=[(rx-.0095,ry-.0095,z+(.012 if plate==1113 else .006)),(rx-.008,ry-.008,z),
                          (rx-.004,ry-.004,z),(rx,ry,z+.006),(rx,ry,end)]
                verts=[(x,y+cy,d) for a,b,c in profiles for x,y,d in octagon(a,b,.012,c)]
                faces=[list(range(8))]
                for j in range(len(profiles)-1):
                    for i in range(8):
                        a=8*j+i;b=8*j+(i+1)%8
                        faces.append((a,a+8,b+8,b))
                obj=mesh(name,verts,faces,Y,axis=jaw)
                obj['shoe']=True
                g=obj.data
                for f in g.polygons:
                    for li in f.loop_indices:
                        x,y,d=verts[g.loops[li].vertex_index]
                        if f.index<=24:
                            u,v=2256+side*x*1900,plate-(y-cy)*1900
                        elif plate==1113 and (f.index-1)%8 in (0,4):
                            u,v=1250+side*x*3500,100+(d-z)*255/(end-z)
                        elif (f.index-1)%8 in (0,4):
                            u,v=2256+side*x*1900,1447+(d-(z+end)*.5)*134/(end-z)
                        else:
                            u,v=3328+(y-cy)*1410,1792+(d-(z+end)*.5)*407/(end-z)
                        g.uv_layers.active.data[li].uv=(u/4096,1-v/4096)
            casting('Retainer',-.423,.0615,.032,.142,.572,1113)
            casting('Retainer toe',-.372,.0575,.0385,.246,.39,1280)
            # Real inset panels with a chamfer that catches glancing light.
            def inset(name,x,y,w,h,c,z,depth,mat):
                points=[(x+i,y+j,d) for q,d in ((0,z),(.002,z+depth)) for i,j,_ in octagon(w+q,h+q,c,0)]
                mesh(name,points,[list(range(8))]+[(i,i+8,8+(i+1)%8,(i+1)%8) for i in range(8)],mat,axis=jaw)
            inset('Plate rim',0,-.423,.045,.016,.006,.148,.007,C)
            inset('Plate rubber',0,-.423,.042,.013,.005,.146,.0025,R)
            for i in range(-2,3):
                mesh('Stripe',[(i*.0115+u+v*.45,-.423+v,.1456) for u,v in
                     ((-.0028,-.009),(-.0028,.009),(.0028,.009),(.0028,-.009))],[(0,1,2,3)],Y,axis=jaw)
            for sign in (-1,1):
                ring('Hex',sign*.036,-.423,.1454,.004,.001,C,axis=jaw,n=6)
                ring('Anchor hex',sign*.036,-.423,.145,.002,.001,R,axis=jaw,n=6)
                inset('Socket liner',sign*.032,-.372,.005,.015,.003,.249,.0035,R)
                box('Scale tick',sign*.032,-.372,.248,.0045,.019,.001,C,0,jaw)
            for rib in range(-2,3):
                box('Tread',0,-.3325,.382+rib*.023,.075,.007,.013,R,0,jaw)
            box('Pad',0,-.342,.393,.088,.015,.236,R,0,jaw)
            box('Pad ferrule',0,-.342,.297,.09,.019,.016,C,0,jaw)
            ring('Anchor seat',0,-.371,.251,.018,.003,D,axis=jaw,n=10)
            # A hexagonal shoulder around a recessed socket, with actual side walls.
            socket=[(.014,.251),(.014,.243),(.012,.241),(.006,.241),(.006,.247)]
            verts=[jaw(r*cos(i*tau/6),-.371+r*sin(i*tau/6),z) for r,z in socket for i in range(6)]
            mesh('Socket shoulder',verts,[(j+i,j+(i+1)%6,j+(i+1)%6+6,j+i+6) for j in range(0,24,6) for i in range(6)],C)
            ring('Hex',0,-.371,.246,.006,.003,R,axis=jaw,n=6)
        box('Cushion',0,-.461,.255,.113,.025,.048,R,0)
    # A full U-bend leads into a deep rear-facing take-up cartridge in the
    # free corner outside the circular flange. The roller neck narrows behind it.
    x0,y0=-.366,.366
    run=.366*math.sqrt(2)
    radius=.149
    arc=radius*tau/4
    straight=run-2*radius
    trim('Cartridge',lambda x,y,z:(x0+x,y0+y,z),[(.12,.06,.274),(.12,.06,.345),(.091,.047,.345),(.112,.058,.274)],D)
    if not lod:
        # Scallop the inboard edge for the inside radius of the return.
        def inlet(x,y,z):
            slope=(x-y)/math.hypot(x,y)*.70710678
            cut=.5+.5*slope
            return (max(-.491,x+x0),min(.491,y+y0),z+.24*cut**1.6*min(1,max(0,(.245-z)/.18)))
        machined('Guide face',[(.129,.044),(.15,.044),(.157,.057),(.128,.28)],Y,0,inlet,32)
        machined('Guide bearing',[(.11,.279),(.109,.065),(.112,.038),(.135,.038),(.139,.044)],R,1,inlet,32)
        for sign in (-1,1):
            # Close both ends of the split guide, including the bearing seat.
            def cut_end(r,z):
                t=sign*math.sqrt(r*r-.058**2)
                return inlet((t+.058)*.70710678,(t-.058)*.70710678,z)
            boundary=[cut_end(r,d) for r,d in ((.11,.279),(.109,.065),(.112,.038),(.135,.038),(.139,.044),(.15,.044),(.157,.057),(.128,.28))]
            mesh('Guide end',boundary,[list(range(8))[::sign]],D)
    # Fixed take-up sleeve continues through the bulkhead when the
    # movable bellows are hidden. Run front to back for outward normals.
    machined('Reel throat',[(.066,.24138),(.066,.259),(.108,.290),(.086,.343),(.086,rear+.006)],R,2,
             lambda x,y,z:(x0+x,y0+y,z),(12,12,8)[lod])
    if not lod:
        # A replaceable bearing race and fasteners stand proud of the well.
        machined('Cradle race',[(.316,.562),(.323,.546),(.337,.562)],C,3,lambda x,y,z:(x,y,z),32)
        # Four equally spaced socket bolts lock the keeper into the casting.
        for i in range(4):
            a=(4*i+1.5)*tau/16
            x,y=.262*cos(a),.262*sin(a)
            verts=[(x+r*cos(k*tau/6),y+r*sin(k*tau/6),z)
                   for r,z in ((.016,.554),(.0135,.546),(.0065,.546),(.0065,.554)) for k in range(6)]
            washer=[(x+r*cos(k*tau/10),y+r*sin(k*tau/10),z)
                    for r,z in ((.022,.559),(.012,.551)) for k in range(10)]
            mesh('Keeper washer',washer,[(k,(k+1)%10,(k+1)%10+10,k+10) for k in range(10)],D)
            mesh('Stud block',verts,[(j+i,j+(i+1)%6,j+(i+1)%6+6,j+i+6) for j in (0,6,12) for i in range(6)],C)
            ring('Anchor hex',x,y,.553,.0065,.002,R,n=6)
        machined('Seat gasket',[(.185,.561),(.192,.55),(.205,.562)],R,2,lambda x,y,z:(x,y,z),32)
        # The exposed magnetic seat repeats the pressed sectors on the head.
        machined('Keeper',[(.192,.558),(.324,.558)],C,7,lambda x,y,z:(x,y,z),32)
        machined('Hub insert',[(.001,.56),(.045,.56),(.051,.547),(.114,.547),(.12,.557),(.185,.56)],C,4,lambda x,y,z:(x,y,z),32)
        for i in (-1,1):
            box('Cleat',x0+i*.101,y0+i*.101,.135,.043,.043,.23,Y,.008)
            ring('Anchor seat',x0+i*.101,y0+i*.101,.019,.014,.002,D,n=8)
            ring('Hex',x0+i*.101,y0+i*.101,.018,.008,.002,C,n=6)
    section='Spool'
    def elbow(x,z,d):
        a=min(tau/2,min(tau/4,d/radius)+max(0,d-arc-straight)/radius)
        along=radius-(radius+z)*cos(a)+min(straight,max(0,d-arc))
        return ((x-along)*.70710678,(x+along)*.70710678,.24138-(radius+z)*sin(a)+max(0,d-2*arc-straight))
    if not lod:
        # Match the 21.81 mm pitch of the live hose, including the first
        # ring out of the ferrule. Use the same profile through both bends.
        profile=[(.083,0)]
        for i in range(47):
            profile.extend(((.102,(i+.24)*.01454),(.102,(i+.68)*.01454),(.083,(i+1)*.01454)))
        machined('Parked bellows',profile,R,6,elbow,16)
    else:
        machined('Parked bellows',[(.099,t) for t in (0,.06,.12,.19,.235,.455,.51,.57,.65)],R,6,elbow,8 if lod==1 else 6)
    section='Instrument'
    # One slim control rail leaves the diagonal handholds clear.
    x,y=.396,.386
    box('Console',x,y,.107,.142,.172,.17,D,.025)
    box('Return key',x,y,.023,.09,.091,.032,Y,.014)
    if not lod:
        box('Switch surround',x,y,.021,.12,.12,.017,R,.018)
        box('Gauge carrier',.085,.468,.061,.477,.051,.172,Y,.009)
        box('Gauge rim',.085,.468,-.019,.465,.045,.043,D,.008)
        box('Lens',.085,.468,-.041,.435,.037,.008,R,.007)
        for i in (-1,1):
            ring('Hex',.085+i*.224,.468,-.042,.006,.002,C,n=6)
        box('Control fascia',x,y,.105,.15,.18,.15,Y,.032)
        for side in (-1,1):
            for cy in (.455,.317):
                ring('Console screw',x+.050*side,cy,.020,.009,.005,C,n=10)
                ring('Hex',x+.050*side,cy,.019,.005,.006,R,n=6)
        for cy,v in ((.455,112),(.317,354)):
            legend=mesh('Etched label',[(x+dx,cy+dy,.019) for dx,dy in ((-.037,-.01),(.037,-.01),(.037,.01),(-.037,.01))],[(0,1,2,3)],D)
            legend['label_v']=v
        pts=[(x+r*cos(a),y+r*sin(a),.006) for i in range(25) for a in [-2+i*4.52/24] for r in (.017,.024)]
        mesh('Return symbol',pts,[(i,i+1,i+3,i+2) for i in range(0,48,2)],R)
        mesh('Return arrow',[(x+dx*.7,y+dy*.7,.0058) for dx,dy in [(-.043,.037),(-.043,.006),(-.012,.006)]],[(0,1,2)],D)
        for vx,vy in ((-.45,-.255),(.45,-.255)):
            box('Vent housing',vx,vy,.146,.062,.119,.22,D,.012)
            for i in range(4):box('Vent',vx,vy+.026*(i-1.5),.034,.048,.013,.008,R,.003)
    section='Charge'
    for i in range(10):box('Level',.085+.042*(i-4.5),.468,.037,.027,.023,.008,E,.003)
    section='Stowed'
    def axial(x,z,t):return (x,t-.105,.036-z)
    n=(40,24,14)[lod]
    def turn(name,row,profile):
        sides=16 if not lod and name in ('Index band','Face seal') else n
        machined(name,profile,C,row,axial,26 if name=='Pilot' and not lod else 32 if not lod and name=='Ferrule' else sides)
    # 658 mm stock outer radius. The pilot clears the recessed 547 mm bore.
    turn('Pilot',3,[(.001,-.137),(.19,-.137),(.205,-.146),(.325,-.146),(.343,-.137),(.343,-.119)] if not lod else [(.001,-.138),(.34,-.138),(.34,-.119)])
    turn('Mating seal',2,[(.34,-.119),(.438,-.119),(.438,-.107)])
    turn('Clamping collar',0,[(.438,-.107),(.438,-.079),(.421,-.062),(.344,-.048)] if lod!=2 else [(.438,-.107),(.344,-.048)])
    turn('Pressure cone',7,[(.344,-.048),(.324,-.046),(.204,.02),(.19,.035)] if not lod else [(.344,-.048),(.19,.035)])
    turn('Ferrule',7,[(.19,.035),(.19,.06),(.153,.072),(.153,.10),(.131,.115),(.09,.115)] if not lod else [(.19,.035),(.13,.11),(.09,.11)])

    if not lod:
        for sign in (-1,1):
            box('Shutter',0,sign*.041,-.139,.165,.078,.004,R,.023,axial)
            box('Contact blade',0,sign*.026,-.143,.136,.036,.009,Y,.012,axial)
            box('Bridge',0,sign*.061,-.142,.092,.008,.005,D,0,axial)
            for x in (-.053,.053):ring('Hex',x,sign*.026,-.148,.005,.002,D,axis=axial,n=6)
        for i in range(4):
            a=tau*i/4
            def pad(x,y,z):return axial(x*cos(a)-y*sin(a),x*sin(a)+y*cos(a),z)
            box('Jaw',.421,0,-.116,.046,.062,.015,D,0,pad)
            ring('Hex',.421,0,-.124,.01,.004,C,axis=pad,n=6)
            ring('Hex',.421,0,-.125,.005,.002,R,axis=pad,n=6)
        turn('Face seal',2,[(.228,-.146),(.234,-.15),(.31,-.146)])
        turn('Race',3,[(.411,-.061),(.405,-.056),(.38,-.052)])
        turn('Seal',3,[(.181,.061),(.155,.076)])
        turn('Safety band',0,[(.154,.076),(.154,.094)])
        for i in range(16):
            a=tau*(i+.5)/16
            # Recessed fasteners facing the operator.
            ring('Bolt',.36*cos(a),.36*sin(a),-.046,.012,.007,D,axis=axial,n=8)
            ring('Hex',.36*cos(a),.36*sin(a),-.045,.008,.009,C,axis=axial,n=6)
        for i in range(12):
            a=tau*i/12
            def brace(x,y,z):return axial(x*cos(a)-y*sin(a),x*sin(a)+y*cos(a),z)
            box('Lock pad',.425,0,-.088,.037,.062,.049,D,0,brace)
            box('Latch',.445,0,-.088,.005,.038,.023,C,0,brace)
    for sign in (-1,1):
        def grip(x,y,z):return axial(sign*x,sign*y,z)
        for y in (-.122,.122):
            if lod:
                box('Grip lug',.296,y,.0415,.074,.044,.184,Y,.01,grip)
            else:
                # The mounting end enters the pressure cone. Only the exposed
                # shoulder needs a cap. Keep the lug UVs independent of roll.
                verts=[(.296+a,y+b,z) for w,h,z0 in ((.037,.022,-.0505),(.037,.022,.129),(.032,.017,.134))
                       for a,b,z in octagon(w,h,.009,z0)]
                faces=[(i,j,j+8,i+8) for base in (0,8) for k in range(8)
                       for i,j in [(base+k,base+(k+1)%8)]]+[list(range(16,24))]
                lug=mesh('Grip lug',verts,faces,Y,axis=grip)
                lug['lug']=True
                g=lug.data
                for f in g.polygons:
                    for li in f.loop_indices:
                        x0,y0,z0=verts[g.loops[li].vertex_index]
                        if f.index<16:
                            horizontal=f.index%4==0
                            u=4032+((x0-.296)*1320 if horizontal else (y0-y)*2210)
                            v=1280+(.0415-z0)*2410
                        else:
                            u=4032+(x0-.296)*1400
                            v=1080+(y0-y)*1600
                        assert 3968+12<=u<4096-12 and 1024<=v<1536, (u,v)
                        g.uv_layers.active.data[li].uv=(u/4096,1-v/4096)
            if not lod:
                for part,r,z,m in [('Socket rim',.014,.141,D),('Grip fastener',.011,.142,C),('Drive',.005,.143,R)]:
                    mesh(part,[grip(.296+r*cos(a*tau/6),y+r*sin(a*tau/6),z) for a in range(6)],[(5,4,3,2,1,0)],m)
        box('Grip',.296,0,.116,.048,.246,.046,R,.012,grip)
        if not lod:
            # Contrasting edge guards make the two handles legible in the bay.
            for edge in (-1,1):
                box('Grip guard',.296+edge*.024,0,.123,.008,.215,.024,Y,0,grip)
            for i in range(-4,5):box('Grip rib',.296,.021*i,.116,.044,.008,.049,C if abs(i)==4 else D,0,grip)
    for i in range(3):
        part='Bellows' if i==2 else 'Stored sleeve'
        base=.108+.01454*i
        profile=[(.082,base-.006),(.082,base+.02054)]
        if lod==2:profile=[(.102,base-.002),(.102,base+.01654)]
        machined(part+' liner',profile,R,2,axial,(16,12,6)[lod])
        if lod!=2:machined(part,[(r,base+.01454*t) for r,t in ((.082,0),(.102,.24),(.102,.68),(.082,1))],R,6,axial,12 if not lod and i<2 else 16 if not lod else 10)

def build():
    global section
    section='Fracture_01'
    if heavy:
        bulk_reel()
        return
    if lod==3:
        # Use the detailed model's orthographic faces on a 28 triangle shell.
        mat=bpy.data.materials.new('SentryFinish')
        box('Distant',0,0,depth/2,.978,.978,depth,P,.045)
        g=bpy.context.object.data if bpy.context.object else bpy.context.scene.objects[0].data
        g.materials[0]=mat
        for face in g.polygons:
            n=face.normal
            for li in face.loop_indices:
                p=g.vertices[g.loops[li].vertex_index].co/S
                if abs(n.y)>.9:
                    tile=0 if n.y>0 else 2
                    u,v=(-p.x if n.y>0 else p.x),p.z
                elif abs(n.x)>.9:
                    tile=1
                    u,v=(p.y if n.x>0 else -p.y),p.z
                elif abs(n.z)>.9:
                    tile=1
                    u,v=p.y,p.x
                else:
                    tile=1
                    u,v=-.18,.39
                g.uv_layers.active.data[li].uv=((2232+336*(tile+(3 if S>1 else 0))+318*u)/4096,1-(768-318*v)/4096)
        return
    if lod:
        # Keep the aperture open. Only the removable plug samples the centre
        # of the compact front bake, so deployment exposes the real socket.
        from mathutils.geometry import tessellate_polygon
        near=lod==1
        small=S<1
        back=(.48 if small else .334) if near else depth
        box('Body',0,0,(.193+back)/2,.971,.971,back-.193,P,.058)
        section='Fracture_02'
        def projected(name,verts,faces):
            o=mesh(name,verts,faces,D)
            o['projection']=True
            o['front']=True
            return o
        def circle(r,z,n):
            return [(cx+r*cos(tau*i/n),r*sin(tau*i/n),z) for i in range(n)]
        def band(name,profile,n):
            verts=[v for r,z in profile for v in circle(r,z,n)]
            faces=[]
            for j in range(len(profile)-1):
                for i in range(n):
                    a=j*n+i
                    b=j*n+(i+1)%n
                    faces.append((a,a+n,b+n,b))
            projected(name,verts,faces)
        def panel(name,x,y,z,w,h,m):
            verts=[(x+u*w,y+v*h,z) for u,v in ((-.5,-.5),(.5,-.5),(.5,.5),(-.5,.5))]
            if m:mesh(name,verts,[(0,1,2,3)],m)
            else:projected(name,verts,[(0,1,2,3)])
        def tile(name,x,y,z,w,h,uvrect,faceIndex,axis):
            o=mesh(name,[(x+u*w,y+v*h,z) for u,v in ((-.5,-.5),(.5,-.5),(.5,.5),(-.5,.5))],[(0,1,2,3)],D,axis=axis)
            o['tile']=faceIndex+(3 if S>1 else 0)
            o['bounds']=uvrect
        if not near:
            tile('Rear',0,0,-.003,.92,.92,(-.46,-.46,.46,.46),2,lambda x,y,z:(-x,y,depth-z))
            for sign in (-1,1):
                for axis in (lambda x,y,z:(sign*(.4855-z),y,depth/2+x),lambda x,y,z:(y,sign*(.4855-z),depth/2+x)):
                    if small and axis(0,0,0)[1]!=0:continue
                    x0=.193-depth/2
                    tile('Service',.0965,0,-.001,depth-.193,.84,(-x0,-.42,-depth/2,.42),1,axis)
        # Thin shoulder joint on all four walls.
        for sign in (-1,1):
            for axis in (lambda x,y,z:(sign*(.4855-z),y,x),lambda x,y,z:(y,sign*(.4855-z),x)):
                mesh('Joint',[(x,y,-.002) for x,y in ((.224,-.425),(.233,-.425),(.233,.425),(.224,.425))],[(0,1,2,3)],D,axis=axis)
        n=(40 if near else 16) if small else (32 if near else 20)
        radius=.377 if small else .304
        outer=octagon(.489,.489,.071,.104)
        inner=circle(radius,.104,n)[::-1]
        verts=outer+inner
        faces=tessellate_polygon([[Vector(v) for v in loop] for loop in (outer,inner)])
        projected('Front casting',verts,[f if (Vector(verts[f[1]])-Vector(verts[f[0]])).cross(Vector(verts[f[2]])-Vector(verts[f[0]])).z>0 else f[::-1] for f in faces])
        trim('Painted frame',lambda x,y,z:(x,y,z),[(.495,.077,.105),(.495,.077,.194),(.473,.071,.194),(.473,.071,.105)],P)
        panel('Bay',cx,0,.191,.69,.76,R)
        if small:
            machined('Receiver',[(.376,.098),(.347,.15),(.28,.19)],D,1,lambda x,y,z:(cx+x,y,z),n)
        else:
            machined('Race',[(.29,.19),(.29,.048),(.385,.048),(.395,.061),(.395,.11)],D,1,lambda x,y,z:(cx+x,y,z),n)
            band('Guard',[(.302,.041),(.317,.006),(.371,.006),(.385,.041)],n)
            machined('Inner lip',[(.288,.062),(.288,.05),(.304,.044)],C,3,lambda x,y,z:(cx+x,y,z),n)
            box('Dock',cx,-.241,.111,.298,.035,.157,Y,0)
            for sign in (-1,1):
                box('Catch',cx+sign*.139,-.201,.119,.03,.075,.159,Y,0)
                box('Track',cx+sign*.108,0,.179,.019,.29,.012,C,0)
            panel('Guide bed',cx,0,.183,.193,.318,D)
            for sign in (-1,1):
                box('Feed guide',cx+sign*.082,.089,.133,.036,.096,.117,D,0)
        box('Fascia',.396,0,.068,.159,.659,.081,Y,.022)
        panel('Controls',.396,0,.025,.146,.634,None)
        panel('Button',.396,.101,-.003,.098,.098,None)
        panel('Lens',.396,-.131,.018,.062,.24,R)
        section='Charge'
        levels=6 if small else 10
        for i in range(levels):
            panel('Indicator',.396,-.238+.214*(i+.5)/levels,.008,.040 if small else .036,(.125 if small else .107)/levels,E)
        section='Stowed'
        if small:
            # Front-facing socket, offset along the plug axis in the stowed transform.
            def plug(r,z):
                return [(cx+r*cos(tau*i/n)/k,-.105+(z-seatZ)/k,.036-r*sin(tau*i/n)/k) for i in range(n)]
            profile=[(.376,.114),(.373,.045),(.234,.035),(.224,-.054)]
            verts=[v for r,z in profile for v in plug(r,z)]
            faces=[(j*n+i,(j+1)*n+i,(j+1)*n+(i+1)%n,j*n+(i+1)%n) for j in range(3) for i in range(n)]
            faces.append(tuple(range(3*n,4*n)))
            projected('Coupling',verts,[f[::-1] for f in faces[:-1]]+faces[-1:])
            axial=lambda x,z,t:(cx+x,t-.105,.036-z)
            if near:
                machined('Plug neck',[(.125,-.099),(.084,-.082),(.071,.064),(.051,.122)],C,4,axial,16)
                box('Handle',cx+.117,-.098,.034,.03,.12,.035,R,0)
                for t in (-.039,-.153):
                    box('Grip lug',cx+.094,t,.034,.073,.021,.036,Y,0)
            else:
                machined('Plug neck',[(.097,-.099),(.051,.122)],C,4,axial,8)
            machined('Line',[(.051,.13708),(.051,.15162)],R,6,axial,8)
        else:
            axial=lambda x,z,t:(cx+x,t-.105,.036-z)
            sides=14 if near else 8
            def turn(name,profile,m,row):
                machined(name,profile,m,row,axial,sides)
            turn('Ferrule',[(.082,-.087),(.071,-.059),(.071,.07),(.057,.122)],C,4)
            turn('Seal',[(.077,-.122),(.125,-.122),(.125,-.108)],R,7)
            turn('Lock',[(.125,-.108),(.125,-.101),(.082,-.085)],Y,0)
            turn('Pilot',[(.001,-.155),(.077,-.149),(.077,-.121)],C,3)
            turn('Line',[(.051,.13708),(.051,.15162)],R,6)
            turn('Stored sleeve',[(.048,.104),(.048,.138)],R,6)
            for i in range(5 if near else 3):
                t=.108+i*.015
                turn('Stored sleeve rib',[(.052,t),(.052,t+.007)],D,1)
            turn('Barrel seam',[(.073,-.015),(.073,.017)],D,1)
            for t in (-.066,.054):
                turn('Gasket',[(.077,t),(.077,t+.012)],R,2)
            box('Handle',cx+.117,-.098,.034,.03,.12,.035,R,0)
            for t in (-.039,-.153):
                box('Grip lug',cx+.094,t,.034,.073,.021,.036,Y,0)
        return
    casing_details()
    # Transition from the factory rear casting to the replaceable winch cartridge.
    section='Fracture_02' if S<1 else 'Fracture_03'
    shoulder=.46 if S<1 else .312
    def frame(name,r,hole,z,back,m,c=.055):
        trim(name,lambda x,y,z:(x,y,z),[(r-.009,c,z),(r,c,z+.009),(r,c,back),
            (hole,c,back),(hole,c,z+.008),(hole+.009,c,z)],m)
    frame('Shell adapter',.477,.426,.184,shoulder+.025,D)
    frame('Armour belt',.486,.435,.194,shoulder-.027,P)
    frame('Shoulder seam',.487,.452,.226,.231,D)
    frame('Shoulder bead',.488,.449,.235,.243,P)
    frame('Face casting',.495,.433,.105,.2,P,.077)
    frame('Panel rebate',.487,.482,.103,.108,D,.076)
    for i in (-1,1):
        for j in (-1,1):
            ring('Anchor seat',i*.425,j*.432,.096,.027,.014,D,n=12)
            ring('Anchor head',i*.425,j*.432,.092,.017,.007,P,n=8)
            ring('Anchor hex',i*.425,j*.432,.091,.009,.006,R,n=6)
            box('Panel joint',i*.381,j*.46,.104,.003,.055,.002,D,0)
    if S<1:
        # Axial cartridge: the tail passes through the feed bore directly into the case.
        axis=lambda x,y,z:(cx+x,y,z)
        box('Blind plate',-.045,0,.455,.743,.864,.025,D,.055)
        box('Rear bulkhead',0,0,.839,.924,.923,.048,D,.055)
        box('Console plinth',.381,0,.265,.133,.885,.318,P,.027)
        trim('Bay plate',lambda x,y,z:(cx+x,y,z),[(.412,.041,.44),(.412,.041,.55),(.223,.092,.55),(.223,.092,.44)],D)
        machined('Compact shroud',[(.418,.46),(.418,.177),(.396,.137),(.385,.137),(.367,.151),(.357,.212),(.357,.437)],D,1,axis,20)
        machined('Painted bezel',[(.412,.196),(.412,.116),(.397,.097),(.369,.097),(.354,.12),(.354,.21)],Y,5,axis,48)
        machined('Receiver',[(.348,.22),(.348,.242),(.27,.29),(.233,.304),(.21,.36),(.21,.43)],C,7,axis,20)
        bezel=next(o for o in bpy.context.scene.objects if o.name=='Painted bezel')
        bezel['safety']=1
        g=bezel.data
        for f in g.polygons:
            for li in f.loop_indices:
                idx=g.loops[li].vertex_index
                u=(idx//2)%48
                if u==0 and any((g.loops[k].vertex_index//2)%48==47 for k in f.loop_indices):u=48
                g.uv_layers.active.data[li].uv=(u/48,.767+.21*bezel['progress'][idx//96+idx%2])
        for i in range(8):
            a=tau*(i+.5)/8
            x,y=cx+.383*cos(a),.383*sin(a)
            ring('Anchor seat',x,y,.094,.012,.008,D,n=10)
            ring('Anchor hex',x,y,.092,.006,.008,C,n=6)
        for j in (-1,1):
            box('Cabinet lug',-.042,j*.423,.16,.695,.051,.121,P,.022)
            for i in range(8):
                box('Vent',-.28+.061*i,.423*j,.099,.034,.023,.004,R,0)
        section='Spool'
        ring('Hub',cx,0,.385,.207,.022,C,.164,n=12)
        section='Fracture_02'
    else:
        box('Face bed',0,0,.254,.95,.95,.036,P,.078)
        box('Reel cassette',cx,0,.232,.797,.844,.032,D,.042)
        machined('Drum well',[(.001,.213),(.30,.213)],R,2,lambda x,y,z:(cx+x,y,z),32)
        axis=lambda x,y,z:(cx+x,y,z)
        machined('Drum casting',[(.296,.217),(.296,.05),(.384,.039),(.398,.056),(.398,.217)],D,1,axis,32)
        collar()
        machined('Race',[(.286,.202),(.286,.056),(.297,.043),(.307,.043)],C,5,axis,32)
        machined('Bearing',[(.248,.214),(.254,.194),(.284,.194),(.286,.214)],D,1,axis,24)
        machined('Ceramic seal',[(.285,.087),(.282,.081),(.285,.075)],R,2,axis,24)
        box('Service backplate',cx,0,.207,.315,.364,.01,D,.065)
        box('Hatch reinforcement',cx,0,.197,.297,.351,.012,P,.053)
        box('Guide bed',cx,0,.187,.250,.338,.013,R,.036)
        for sign in (-1,1):
            box('Extractor track',cx+.106*sign,0,.176,.022,.295,.015,C,.008)
            for y in (-.126,.126):
                ring('Bolt',cx+.129*sign,y,.190,.007,.002,R,n=8)
        for i in range(4):
            a=tau*(i+.5)/4
            def brace(x,y,z):return (cx+x*cos(a)-y*sin(a),x*sin(a)+y*cos(a),z)
            box('Casting strut',.449,0,.160,.154,.088,.114,D,.022,brace)
            box('Strut insert',.448,0,.103,.119,.062,.015,R,.012,brace)
            box('Brace cap',.453,0,.096,.091,.045,.009,D,.009,brace)
            for r in (.429,.477):
                x,y,z=brace(r,0,.089)
                ring('Bolt',x,y,z,.009,.006,C,n=8)
                ring('Hex',x,y,z-.001,.005,.006,R,n=6)
        section='Fracture_03'
        for i in range(2):
            a=tau*i/2
            lathe('Drum vane',cx,0,[(.219,.211),(.245,.206),(.23,.214),(.17,.218)],C,n=1,span=(a-.045,a+.045))
            ring('Hub rivet',cx+.272*cos(a),.272*sin(a),.205,.008,.006,C,n=6)
        section='Fracture_03'
        for i in range(4):
            a=i*tau/4
            x,y=cx+.351*(1 if i&1 else -1),.37*(1 if i&2 else -1)
            ring('Stud',x,y,.132,.022,.03,P,n=10)
            ring('Socket',x,y,.131,.012,.006,R,n=6)
        for i in range(12):
            x=(i-5.5)*.045
            box('Vent',x,.453,.104,.028,.041,.012,R,.004)
        for i in (-1,1):
            box('Catch',cx+i*.139,-.201,.119,.03,.075,.159,Y,.012)
            for j in range(3):
                box('Grip tread',cx+i*.139,-.201+(j-1)*.012,.038,.024,.004,.004,D,0)
        box('Dock',cx,-.241,.121,.298,.035,.157,Y,.013)
        box('Seal',cx,-.219,.105,.147,.011,.172,R)
        gy=feedY
        for sign in (-1,1):
            box('Roller bracket',cx+sign*.083,gy,.134,.037,.093,.122,D,.009)
            ring('Guide',cx+sign*.060,.083,gy-.046,.011,.092,C,axis=lambda x,y,z:(x,z,y),n=8)
            for y1 in (gy-.026,gy+.026):
                ring('Bolt',cx+sign*.083,y1,.072,.013,.005,R,n=10)
                ring('Hex',cx+sign*.083,y1,.071,.010,.005,C,n=6)
                ring('Hex',cx+sign*.083,y1,.070,.005,.005,R,n=6)
        # The ferrule ends at y=.07808. One free rib reaches .09262
        # and a quarter turn carries the line into the rear feed bearing.
        machined('Feed lip',[(.052,.215),(.052,.169),(.057,.161),(.064,.161),(.069,.17),(.069,.215)],D,1,lambda x,y,z:(cx+x,.163+y,z),12)
        section='Spool'
        def elbow(x,z,d):
            angle=min(tau/4,d/.070)
            return (cx+x,.093+(.070+z)*sin(angle),.174-(.070+z)*cos(angle)+max(0,d-.070*tau/4))
        profile=[(.041,-.005)]  # The first rib starts at zero.
        for rib in range(8):
            profile.extend((r,(rib+t)*.01454) for r,t in ((.041,0),(.051,.24),(.051,.68),(.041,.90)))
        machined('Return elbow',profile+[(.041,.130)],R,6,elbow,12)
        section='Fracture_03'
    x=.396
    box('Control fascia',x,0,.08,.157,.657,.081,Y,.028)
    box('Console',x,0,.053,.146,.641,.046,D,.025)
    def legend(y,h,v):
        o=mesh('Etched label',[(x+dx,y+dy,.023) for dx,dy in ((-.056,-h),(.056,-h),(.056,h),(-.056,h))],[(0,1,2,3)],D)
        o['label_v']=v
    legend(.220,.013,112)
    legend(-.276,.009,354)
    box('Switch surround',x,.101,.027,.141,.174,.022,D,.023)
    box('Gauge rim',x,-.131,.031,.099,.266,.019,R,.021)
    box('Gauge boot',x,-.131,.025,.089,.256,.016,D,.018)
    box('Guard',x,.101,.027,.136,.146,.043,R,.024)
    box('Level',x,.101,.005,.116,.119,.002,R,.018)
    box('Return key',x,.101,.013,.090,.091,.032,Y,.014)
    # Printed arrow on the cap. No hidden back or interior sidewalls.
    pts=[(x+r*cos(a),.101+r*sin(a),-.004) for i in range(25) for a in [-2+i*4.52/24] for r in (.017,.024)]
    sym=mesh('Return symbol',pts,[(i,i+1,i+3,i+2) for i in range(0,48,2)],R)
    sym['front']=True
    mesh('Return arrow',[(x+dx*.7,.101+dy*.7,-.0042) for dx,dy in [(-.043,.037),(-.043,.006),(-.012,.006)]],[(0,1,2)],D)
    for sign in (-1,1):
        for j in (-1,1):
            ring('Console screw',x+.051*sign,.293*j,.027,.010,.006,R,n=10)
            ring('Console screw',x+.051*sign,.293*j,.025,.007,.006,C,n=8)
            ring('Hex',x+.051*sign,.293*j,.024,.004,.006,D,n=6)
        for i in range(8):
            box('Scale tick',x+sign*.055,-.228+i*.028,.020,.011 if i%2 else .017,.003,.006,C,0)
        box('Key guard',x+sign*.064,.101,.017,.012,.109,.032,P,.005)
    
    box('Gauge lens',x,-.131,.019,.066,.247,.009,R,.015)
    section='Charge'
    levels=6 if S<1 else 10
    for i in range(levels):
        cy=-.238+.214*(i+.5)/levels
        section='Fracture_02' if S<1 else 'Fracture_03'
        box('Level',x,cy,.013,.049,.169/levels,.004,R,.003)
        section='Charge'
        box('Level',x,cy,.011,.040 if S<1 else .036,(.125 if S<1 else .107)/levels,.007,E,.003)
    section='Stowed'
    def vertical(x,z,y):return (cx+x,y,.036-z)
    # The nose extends into the receiver. Its flexible annular gasket seats at
    # the face plane, with a telescoping pilot beyond it for recessed sockets.
    def axial(x,z,t):return (cx+x,t-.105,.036-z)
    n=44 if S<1 else 16
    machined('Pilot',[(.034,-.119),(.034,-.151),(.039,-.155),(.044,-.155),(.046,-.152),(.058,-.152),(.060,-.155),(.068,-.155),(.077,-.149),(.077,-.117)] if S<1 else [(.034,-.119),(.034,-.155),(.068,-.155),(.077,-.149),(.077,-.117)],C,3,axial,n)
    machined('Valve',[(.001,-.127),(.029,-.127),(.034,-.132)],R,2,axial,40 if S<1 else 16)
    if S<1:
        box('Contact blade',0,0,-.246,.033,.002,.001,C,0,vertical)
        for i in (-1,1):
            box('Shutter',0,i*.011,-.240,.046,.021,.008,R,.005,vertical)
            box('Shutter bridge',0,i*.013,-.244,.035,.012,.003,D,.003,vertical)
            box('Lock jaw',0,i*.0035,-.247,.029,.005,.006,Y,.0024,vertical)
            box('Jaw edge',0,i*.0016,-.250,.024,.00075,.0008,C,0,vertical)
            for x1 in (-.012,.012):
                ring('Bolt',x1,i*.013,-.246,.0028,.003,C,axis=vertical,n=8)
                ring('Hex',x1,i*.013,-.2465,.0017,.003,R,axis=vertical,n=6)
    machined('Mating seal',[(.077,-.12),(.082,-.122),(.105,-.122),(.112,-.119),(.125,-.119),(.125,-.107)],D,7,axial,n)
    machined('Face seal',[(.078,-.124),(.085,-.124),(.085,-.12)],R,2,axial,n)
    machined('Edge seal',[(.111,-.12),(.112,-.123),(.119,-.124),(.123,-.123),(.125,-.119)],R,2,axial,60 if S<1 else 20)
    machined('Contact band',[(.047,-.153),(.048,-.154),(.056,-.154),(.057,-.153)],Y,0,axial,n)
    for i in range(8):
        a=tau*(i+.25)/8
        x1,y1=.097*cos(a),.097*sin(a)
        ring('Bolt',x1,y1,-.228,.006,.002,R,axis=vertical,n=10)
        ring('Hex',x1,y1,-.2286,.0044,.002,C if S<1 else D,axis=vertical,n=6)
        ring('Hex',x1,y1,-.229,.0028 if S<1 else .002,.002,R,axis=vertical,n=6)
    machined('Clamping collar',[(.125,-.108),(.125,-.101),(.097,-.094),(.084,-.082)],Y,0,axial,20)
    machined('Ferrule',[(.083,-.085),(.083,-.073),(.076,-.068),(.076,-.058),(.071,-.055),(.071,.047),(.076,.05),(.076,.059),(.068,.063),(.068,.079),(.061,.083),(.061,.113),(.055,.122),(.041,.122)],C,4,axial,24)
    for d in (-.066,.064):
        machined('Elastomer',[(.07,d),(.077,d+.002),(.077,d+.007),(.07,d+.009)],R,2,axial,12)
    for j in range(8):
        a=j*tau/8
        lathe('Bayonet key',0,0,[(.095,-.205),(.108,-.205),(.108,-.194),(.095,-.186)],C,axis=vertical,n=1,span=(a-.14,a+.14))
    for y in (-.039,-.153):
        box('Grip lug',cx+.094,y,.034,.073,.021,.036,Y,.008)
        for side in (-1,1):
            ring('Bolt',cx+.114,y,.014,.006,.003,C,axis=lambda x,y,z:(x,y,.034+side*(z-.034)),n=8)
            ring('Hex',cx+.114,y,.013,.0035,.003,R,axis=lambda x,y,z:(x,y,.034+side*(z-.034)),n=6)
    def handle(x,z,t):return (cx+.117+x,t,.034-z*1.28)
    machined('Grip core',[(.013,-.156),(.014,-.138),(.014,-.054),(.013,-.037)],Y,0,handle,12)
    machined('Overmold',[(.013,-.142),(.016,-.138),(.016,-.054),(.013,-.050)],R,1,handle,14)
    # The last rib is instanced independently along the deployed curve.
    def feed(x,z,t):return (cx+x,t-.105,.036-z)
    # The compact cartridge backs directly into its blind plate.
    for i in range(2 if S<1 else 0,3):
        part='Bellows' if i==2 else 'Stored sleeve'
        base=.108+.01454*i
        machined(part+' liner',[(.041,base-.006),(.041,base+.02054)],R,2,feed,20)
        machined(part,[(r,base+.01454*t) for r,t in
            ((.041,0),(.049,.15),(.051,.28),(.051,.68),(.049,.81),(.041,1))],R,6,feed,20)

def machined(name,profile,m,row,axis,n=32,stow=False):
    if S>1 and name in ('Drum well','Bearing','Ceramic seal','Valve','Elastomer'):n=12
    if S>1 and name=='Stored sleeve liner':n=10
    if S>1 and name=='Stored sleeve':n=16
    # Open turned surfaces. Shared normals along the circumference, split at shoulders.
    verts=[];faces=[]
    span=max(t for r,t in profile)-min(t for r,t in profile)
    for j,((r,z),(s,w)) in enumerate(zip(profile,profile[1:])):
        start=len(verts)
        for i in range(n):
            a=tau*i/n
            if heavy and name in ('Guide face','Guide bearing'):
                # The guide is open toward the hub. Its machined ends share a
                # tangent plane outside the swept radius of the locking lugs.
                for u,d in ((r,z),(s,w)):
                    cut=math.acos(.058/u)
                    theta=cut-tau/8+(tau-2*cut)*i/(n-1)
                    verts.append(axis(u*cos(theta),u*sin(theta),d))
            else:
                verts.extend(axis(u*cos(a),u*sin(a),d) for u,d in ((r,z),(s,w)))
        for i in range(n):
            if heavy and name in ('Guide face','Guide bearing') and i==n-1:continue
            a=start+2*i;b=start+2*((i+1)%n)
            faces.append((a,b,b+1,a+1))
    if name not in ('Receiver','Painted bezel','Compact shroud'):
        faces=[tuple(reversed(f)) for f in faces]
    o=mesh(name,verts,faces,m)
    distances=[0]
    for a,b in zip(profile,profile[1:]):distances.append(distances[-1]+math.dist(a,b))
    o['progress']=[t/distances[-1] for t in distances]
    o['turned']=row
    o['sides']=n
    for f in o.data.polygons:f.use_smooth=True
    return o

def finish_surfaces():
    for key in ('SentryFinish','Stowed_SentryFinish','Stowed_Rubber','Spool_Chrome'):
        mat=bpy.data.materials.get(key) or bpy.data.materials.new(key)
        mat.use_nodes=True
        nodes=mat.node_tree.nodes
        links=mat.node_tree.links
        bs=nodes.get('Principled BSDF')
        for channel,socket in [('albedo','Base Color'),('metal','Metallic'),('roughness','Roughness'),('normal','Normal')]:
            tex=nodes.new('ShaderNodeTexImage')
            tex.image=bpy.data.images.load(str(assets/('SentryFinish_'+channel+'.png')),check_existing=True)
            if channel!='albedo':tex.image.colorspace_settings.name='Non-Color'
            output=tex.outputs['Color']
            if channel=='normal':
                node=nodes.new('ShaderNodeNormalMap')
                links.new(output,node.inputs['Color'])
                output=node.outputs['Normal']
            links.new(output,bs.inputs[socket])
    for o in bpy.context.scene.objects:
        g=o.data
        label=g.materials[0].name
        if heavy and lod and o.name.startswith(('Recess','Pilot','Pressure cone','Ferrule','Chassis','Face casting','Mating seal')):
            # Mid-range head, open socket and rear conveyor. Keep the
            # cylindrical walls on their original material strips.
            for f in g.polygons:
                back=f.normal.y<0
                movable=o['section']=='Stowed'
                if abs(f.normal.y)<.45 or (o.name.startswith('Chassis') and not back):continue
                if not movable and back and not o.name.startswith('Chassis'):continue
                tile=(8 if back else 9) if movable else (10 if back else 7)
                material=bpy.data.materials['Stowed_SentryFinish' if movable else 'SentryFinish']
                if label==P:
                    if len(g.materials)==1:g.materials.append(material)
                    f.material_index=1
                for li in f.loop_indices:
                    p=g.vertices[g.loops[li].vertex_index].co/S
                    uv=g.uv_layers.active.data[li]
                    uv.uv=((2920+336*(tile-7)+318*(p.x if back else -p.x))/4096,1-(256-318*p.z)/4096)
            if label==P:continue
            o['face_bake']=True
        if 'projection' in o:
            g.materials[0]=bpy.data.materials['Stowed_SentryFinish' if o['section']=='Stowed' else 'SentryFinish']
            for li,loop in enumerate(g.loops):
                p=g.vertices[loop.vertex_index].co/S
                g.uv_layers.active.data[li].uv=(((3800 if heavy else 2232+(1008 if S>1 else 0))-318*p.x)/4096,1-((1280 if heavy else 768)-318*p.z)/4096)
            continue
        if 'tile' in o:
            g.materials[0]=bpy.data.materials['SentryFinish']
            a,b,c,d=o['bounds']
            for li,loop in enumerate(g.loops):
                u,v=((a,b),(c,b),(c,d),(a,d))[loop.vertex_index]
                g.uv_layers.active.data[li].uv=((2232+336*o['tile']+318*u)/4096,1-(768-318*v)/4096)
            continue
        if 'lug' in o:
            g.materials[0]=bpy.data.materials['Stowed_SentryFinish']
            continue
        if 'crown' in o or 'shoe' in o:
            g.materials[0]=bpy.data.materials['SentryFinish']
            continue
        if 'safety' in o:
            g.materials[0]=bpy.data.materials[atlas]
            continue
        if label in (P,E):continue
        row=o.get('turned',{Y:0,D:1,R:2,C:3,'Stowed_PaintedMetalYellow':0,'Stowed_Chrome':3,'Spool_Chrome':3,'Stowed_Rubber':6}.get(label,1))
        # Parked rubber belongs to the hidden return bend, never the deployed head.
        if o.name.startswith('Stored sleeve'):mat='Spool_Chrome'
        elif lod==3 and o['section']=='Stowed':mat='Stowed_SentryFinish'
        elif o['section']=='Stowed':mat='Stowed_Rubber' if o.name.startswith(('Bellows','Line')) else 'Stowed_SentryFinish'
        elif o['section']=='Spool':mat='Spool_Chrome'
        elif o['section']=='Charge':mat='Stowed_SentryFinish'
        else:mat='SentryFinish'
        g.materials[0]=bpy.data.materials[mat]
        uv=g.uv_layers.active
        # Keep each planar face within the metal or rubber swatch. Clamping
        # world coordinates at the swatch edge smears a single pixel down the leg.
        local_box=heavy and o.name.startswith(('Housing gasket','Stud block','Plate rim','Plate rubber','Socket liner','Stripe','Gauge carrier','Gauge rim','Shoe mount','Sole plate','Tread','Pad','Vent housing','Guide rail','Guide edge','Cradle saddle','Cushion','Cleat','Grip lug','Grip guard','Console','Control fascia'))
        for f in g.polygons:
            if 'face_bake' in o and abs(f.normal.y)>=.45:continue
            if local_box:
                coords=[uv.data[i].uv.copy() for i in f.loop_indices]
                center=sum(coords,coords[0]*0)/len(coords)
                scale=.86/max(.46,2*max(abs(v[j]-center[j]) for v in coords for j in range(2)))
            for li in f.loop_indices:
                if local_box:
                    dx,dy=(uv.data[li].uv-center)*scale
                    u=(.39 if row==1 else .21 if row==0 else .30)+dx/8
                    v=.5+dy
                elif o.name.startswith(('Hex','Bolt','Console screw')) and label in (C,'Stowed_Chrome'):
                    idx=g.loops[li].vertex_index
                    a=tau*idx/len(g.vertices)
                    u=(3680+218*cos(a))/4096
                    v=.5+.425*sin(a)
                    row=3
                elif o.name=='Dock':
                    pos=g.vertices[g.loops[li].vertex_index].co
                    u=(1650+(-pos.x/S-cx)*2120)/4096
                    v=.5+(pos.z/S+.241)*12
                elif o.name=='Guard' or o.name=='Level':
                    pos=g.vertices[g.loops[li].vertex_index].co
                    u=(2610+(-pos.x/S-.396)*3000)/4096
                    v=.5+(pos.z/S-.101)*5.5
                    row=2
                elif o.name=='Return key':
                    pos=g.vertices[g.loops[li].vertex_index].co
                    u=(256+(-pos.x/S-.396)*4810)/4096
                    v=.5-(pos.z/S-(.386 if heavy else .101))*9.4
                elif o.name.startswith('Vent') and not o.name.startswith(('Vent lip','Vent housing')):
                    idx=g.loops[li].vertex_index
                    u=(3220+(-287 if idx in (0,1) else 287))/4096
                    v=.5+(.382 if idx in (0,3) else -.382)
                    row=2
                elif 'label_v' in o:
                    pos=g.vertices[g.loops[li].vertex_index].co
                    u=(3584+(480 if pos.x<-.396*S else -480))/4096
                    v=(o['label_v']-(96 if pos.z>((.455 if heavy else .22) if o['label_v']==112 else (.317 if heavy else -.276))*S else -96))/512
                    row=5
                elif heavy and o.name.startswith(('Retainer','Grip lug','Grip guard','Cleat','Sill','Meter trim','Control fascia','Guide edge')):
                    pu,pv=uv.data[li].uv
                    u=.31+pu*.146
                    v=.5+pv*.53
                    row=0
                elif heavy and o.name.startswith(('Vent housing','Well','Guide rail','Cartridge')):
                    pos=g.vertices[g.loops[li].vertex_index].co/S
                    u=.58+.64*pos.x
                    v=.5+.92*pos.z
                elif o.name=='Console':
                    pos=g.vertices[g.loops[li].vertex_index].co
                    u=.75-pos.z/S*.74
                    v=.5+(-pos.x/S-.396)*5.95
                elif o.name.startswith('Drum well'):
                    pos=g.vertices[g.loops[li].vertex_index].co
                    u=(2560+(-pos.x/S-cx)*(675.84 if heavy else 840))/4096
                    v=.5+pos.z/S*(1.32 if heavy else 1.64)
                    row=5
                elif 'turned' in o:
                    n=o['sides']
                    idx=g.loops[li].vertex_index
                    a=(idx//2)%n
                    if a==0 and any((g.loops[k].vertex_index//2)%n==n-1 for k in f.loop_indices):a=n
                    u=a/n
                    progress=o['progress'][idx//(2*n)+idx%2]
                    v=.055+.89*progress
                    if o.name.startswith('Overmold'):
                        v=.087+.826*u
                        u=(33+494*progress)/4096
                    if row==5:
                        u=.002+u*.495
                        v=.969-.94*progress
                    if row==0:u=.145+u*.32
                    if row==2:u*=.51
                    if row==3:u*=.78
                    if row==6:v=.09+.82*progress
                else:
                    x,y=uv.data[li].uv
                    u=.146+(x*.27+.156)%.325
                    v=min(.96,max(.04,.5+(y-.5)*.81))
                    if row==0:u=.145+u*.285
                    if row==1:u=.152+.63*u
                if row==1:u=.015+.46*(u%1)
                if o.name=='Pressure cone' and not heavy:u=.16+.295*a/n
                uv.data[li].uv=(u,1-(row+v)/8)

def prepare():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    for name,color in zip((P,Y,D,R,C,E),[(.59,.56,.58),(.86,.39,.009),(.073,.086,.099),(.021,.026,.035),(.48,.52,.56),(.85,.97,.16)]):
        m=bpy.data.materials.new(name)
        m.diffuse_color=(*color,1)
        m.metallic=.67 if name in (C,D) else .23
        m.roughness=.3 if name==C else .44
        m.use_nodes=True
        bs=m.node_tree.nodes.get('Principled BSDF')
        bs.inputs['Base Color'].default_value=(*color,1)
        bs.inputs['Roughness'].default_value=m.roughness
        bs.inputs['Metallic'].default_value=m.metallic
        if name!=E:
            nodes=m.node_tree.nodes
            noise=nodes.new('ShaderNodeTexNoise')
            noise.inputs['Scale'].default_value=135
            ramp=nodes.new('ShaderNodeMapRange')
            ramp.inputs['To Min'].default_value=m.roughness-.09
            ramp.inputs['To Max'].default_value=m.roughness+.11
            m.node_tree.links.new(noise.outputs['Fac'],ramp.inputs['Value'])
            m.node_tree.links.new(ramp.outputs['Result'],bs.inputs['Roughness'])
            bump=nodes.new('ShaderNodeBump')
            bump.inputs['Strength'].default_value=.21
            bump.inputs['Distance'].default_value=.002
            m.node_tree.links.new(noise.outputs['Fac'],bump.inputs['Height'])
            m.node_tree.links.new(bump.outputs['Normal'],bs.inputs['Normal'])
        if name==E:
            m.use_nodes=True
            bs=m.node_tree.nodes.get('Principled BSDF')
            bs.inputs['Emission Color'].default_value=(*color,1)
            bs.inputs['Emission Strength'].default_value=3
    for label in ('Spool',):
        copy=bpy.data.materials[C].copy()
        copy.name=label+'_Chrome'
    for key in (Y,D,C,R):
        copy=bpy.data.materials[key].copy()
        copy.name='Stowed_'+key
    build()
    bpy.ops.object.select_all(action='SELECT')
    bpy.context.view_layer.objects.active=bpy.context.selected_objects[0]
    bpy.ops.object.convert(target='MESH')
    # Lathed strips are open. Blender's volume heuristic can flip alternate ribs.
    for obj in bpy.context.scene.objects:
        if 'front' in obj or obj.name.startswith('Recessed key') or 'turned' in obj or 'crown' in obj or len(obj.data.polygons)==1:obj.select_set(False)
    bpy.context.view_layer.objects.active=bpy.context.selected_objects[0]
    bpy.ops.object.editmode_toggle()
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.mesh.normals_make_consistent(inside=False)

    bpy.ops.object.editmode_toggle()
    if lod==0:
        # Remove collapsed faces after UV assignment, without welding seams.
        import bmesh
        for obj in bpy.context.scene.objects:
            if not any(f.area==0 for f in obj.data.polygons):continue
            bm=bmesh.new()
            bm.from_mesh(obj.data)
            bmesh.ops.delete(bm,geom=[f for f in bm.faces if f.calc_area()==0],context='FACES')
            bm.to_mesh(obj.data)
            bm.free()
        # The back and rear bevel of the rewind key sit entirely inside the
        # switch guard (Heavy: console). Trim after beveling and normal setup
        # so the visible front, vertical sides and their UVs stay identical.
        # Standard consoles also sink into the larger yellow fascia.
        for part in (('Return key',) if heavy else ('Return key','Console')):
            key=bpy.data.objects[part].data
            bm=bmesh.new()
            bm.from_mesh(key)
            buried=[f for f in bm.faces if f.normal.y < -.1]
            assert buried and max(v.co.y for f in buried for v in f.verts) < min(v.co.y for v in bm.verts)+.004*S
            bmesh.ops.delete(bm,geom=buried,context='FACES')
            bm.to_mesh(key)
            bm.free()
    sdk_ports()

def render():
    scene=bpy.context.scene
    scene.render.engine='CYCLES'
    scene.cycles.samples=32
    scene.cycles.use_denoising=True
    scene.view_settings.look='AgX - Medium High Contrast'
    scene.render.film_transparent=True
    scene.render.resolution_x=scene.render.resolution_y=512
    scene.render.resolution_percentage=100
    scene.world=bpy.data.worlds.new('Studio')
    scene.world.color=(.38,.42,.49)
    def aim(o):o.rotation_euler=(-o.location).to_track_quat('-Z','Y').to_euler()
    for pos,power,size in [((2,3,4),330,3),((-3,2,1),145,2),((1,-3,2),480,2)]:
        bpy.ops.object.light_add(type='AREA',location=pos)
        l=bpy.context.object;l.data.energy=power;l.data.size=size;aim(l)
    if heavy:
        bpy.ops.object.light_add(type='AREA',location=(0,3,.1))
        l=bpy.context.object;l.data.energy=76;l.data.size=1.6;aim(l)
    bpy.ops.object.camera_add(location=(-2.04,4,2.1))
    scene.camera=o=bpy.context.object
    aim(o);o.data.type='ORTHO';o.data.ortho_scale=S*(1.95 if S<1 else 1.74)
    scene.render.filepath=str(assets/(prefix+'.png'))
    bpy.context.preferences.filepaths.save_version=0
    bpy.ops.wm.save_as_mainfile(filepath=str(root/(prefix+'.blend')))
    # Orthographic faces for the final single-material LOD, before the icon badge.
    original=o.matrix_world.copy()
    scale=o.data.ortho_scale
    scene.render.resolution_x=scene.render.resolution_y=320
    scene.cycles.samples=6
    for i,pos in enumerate(((0,4,0),(4,0,0),(0,-4,0))):
        if heavy and i:break
        o.location=pos
        aim(o)
        o.data.ortho_scale=S
        scene.render.filepath=str(root/('Distance%d.png'%(6 if heavy else i+(3 if S>1 else 0))))
        bpy.ops.render.render(write_still=True)
    if heavy:
        # Project each moving part independently. A closed-door bake on
        # the fixed cabinet would leave a phantom head after deployment.
        for tile,head,side in [(7,False,4),(8,True,-4),(9,True,4),(10,False,-4)]:
            for part in scene.objects:
                if part.type=='MESH':
                    part.hide_render=(part.get('section')=='Stowed')!=head or part.get('section')=='Spool'
            o.location=(0,side,0)
            aim(o)
            scene.render.filepath=str(root/f'Distance{tile}.png')
            bpy.ops.render.render(write_still=True)
        for part in scene.objects:part.hide_render=False
    o.matrix_world=original
    o.data.ortho_scale=scale
    scene.render.resolution_x=scene.render.resolution_y=512
    scene.cycles.samples=32
    scene.render.filepath=str(assets/(prefix+'.png'))
    bpy.context.view_layer.update()
    if heavy:
        bpy.ops.render.render(write_still=True)
        return
    # Size hint in icon space only. The game switches meshes with CycleSizeGroup.
    badge=bpy.data.materials.new('Size hint')
    badge.use_nodes=True
    nodes=badge.node_tree.nodes
    emit=nodes.new('ShaderNodeEmission')
    emit.inputs['Strength'].default_value=5
    badge.node_tree.links.new(emit.outputs[0],nodes.get('Material Output').inputs[0])
    axis=o.rotation_euler.to_matrix()
    span=o.data.ortho_scale
    for w,h in ((.133,.033),(.033,.133)):
        bpy.ops.mesh.primitive_cube_add(size=1,location=axis @ Vector((.375*span,.375*span,.95*span)),rotation=o.rotation_euler)
        mark=bpy.context.object
        mark.scale=(w*span,h*span,.001*span)
        mark.data.materials.append(badge)
        mark.visible_shadow=mark.visible_diffuse=mark.visible_glossy=False
    bpy.ops.render.render(write_still=True)

for variant in (('Heavy',) if '--heavy-only' in sys.argv else (50,150,'Heavy')):
    heavy=variant=='Heavy'
    size=150 if heavy else variant
    S=size/100;depth=1 if size==50 else 2/3
    k=1.5/S
    cx,seatY,seatZ,feedY=(-.078,0,.406,0) if S<1 else (-.084,-.059,.104,.091)
    prefix='Hose'+str(variant)
    if heavy:cx,seatY,seatZ=0,0,.393
    for lod,segments in enumerate((32,12,10,8)):
        if "--near-only" in sys.argv and lod:continue
        if "--mid-only" in sys.argv and lod not in (1,2):continue
        prepare()
        for o in bpy.context.scene.objects:
            assert all(abs(q.x)<=S/2+.003 and abs(q.y)<=S*depth/2+.041 and abs(q.z)<=S/2+.003 for q in (o.matrix_world@v.co for v in o.data.vertices)),o.name
        cap={50:(12000,2000,400,32),150:(15000,3250,1050,32)}[size][lod]
        triangles=sum(len(p.vertices)-2 for o in bpy.context.scene.objects for p in o.data.polygons)
        print(prefix,'LOD',lod,'triangle budget',triangles,cap)
        assert triangles<=cap,(prefix,lod,triangles,cap)
        # Native interaction highlights target FBX mesh sections. Keep
        # these in the same fracture and material as the console.
        for o in bpy.context.scene.objects:
            if o.name.startswith(('Return key','Return symbol','Return arrow')):
                o['fracture']=o['section']
                o['section']='HoseRewind'
        for section in sorted(set(o['section'] for o in bpy.context.scene.objects)):
            bpy.ops.object.select_all(action='DESELECT')
            for o in bpy.context.scene.objects:
                if o['section']==section:o.select_set(True)
            bpy.context.view_layer.objects.active=bpy.context.selected_objects[0]
            if len(bpy.context.selected_objects)>1:bpy.ops.object.join()
            bpy.context.object.name=section
        if lod in (1,2):
            slots={o.data.materials[p.material_index].name for o in bpy.context.scene.objects for p in o.data.polygons}
            assert len(slots)<=(8 if lod==1 else 6),(prefix,lod,triangles,slots)
            assert {P,E,'Stowed_Rubber','Stowed_SentryFinish','SentryFinish'}<=slots
            print(prefix,lod,triangles,'triangles',len(slots),'materials')
        bpy.ops.export_scene.fbx(filepath=str(assets/(prefix+'_LOD%d.fbx'%lod)),bake_anim=False,apply_unit_scale=True,apply_scale_options='FBX_SCALE_ALL',use_triangles=True,object_types={'MESH'},use_custom_props=True)
        # Havok matches each named shape to the FBX Group property, not the object name.
        if lod<3:
            parts=set()
            for obj in bpy.context.scene.objects:
                group=obj.get('fracture',obj['section'])
                if group in ('Stowed','Charge','Collar','Spool') or (lod and group=='Fracture_02'):
                    group='Fracture_02' if S<1 else 'Fracture_03'
                obj['Group']=group
                obj['ColliderMeshGroups']=group
                for poly in obj.data.polygons:
                    parts.add(group+'-'+obj.data.materials[poly.material_index].name)
            bpy.ops.export_scene.fbx(filepath=str(assets/(prefix+'_Damage%d.fbx'%lod)),bake_anim=False,apply_unit_scale=True,apply_scale_options='FBX_SCALE_ALL',use_triangles=True,object_types={'MESH'},use_custom_props=True)
            if lod==0:(root/(prefix+'_parts.json')).write_text(json.dumps(sorted(parts),indent=2))
        if lod==0:
            # Decals are parallax cutouts in game. Hide their opaque proxy at icon scale.
            tr=bpy.data.materials[TR]
            tr.use_nodes=True
            tr.node_tree.nodes.get('Principled BSDF').inputs['Alpha'].default_value=0
            for obj in bpy.context.scene.objects:obj.hide_render=False
            render()


