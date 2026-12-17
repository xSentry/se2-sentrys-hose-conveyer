"""Blender 5.2, metres. Design coordinates are right, up, depth behind the face."""
import bpy, math, sys, json
from pathlib import Path
from math import sin,cos,tau
from mathutils import Vector
root=Path(__file__).resolve().parent
assets=root.parent/'Workshop/Assets'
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
    if section=='Stowed':
        # The compact head points out of the bay. Local +Y is the hose tail.
        if S<1:verts=[(cx+(x-cx)*k,seatY-(z-.036)*k,seatZ+(y+.105)*k) for x,y,z in verts]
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
    o['section']=section
    if bevel and lod==0 and name in ('Chassis','Wall flange','Face casting','Shoulder','Console','Reel cassette','Return key','Catch','Grip','Control fascia'):
        mod=o.modifiers.new('Machined edges','BEVEL')
        mod.width=bevel*S
        mod.segments=1
        mod.limit_method='ANGLE'
        mod.angle_limit=.6
    return o

def box(name,x,y,z,w,h,d,m,c=.005,axis=None):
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
    mesh(name,[(x+i,y+j,z+k*d/2) for k in (-1,1) for i,j in pts],
         [list(range(n)),list(reversed(range(n,n*2)))]+[(i,i+n,(i+1)%n+n,(i+1)%n) for i in range(n)],m,min(.003,d*.18),axis)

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
            if lod==1 and S<1 and o.name.startswith('Decals'):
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
                for u in range(4):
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


def build():
    global section
    section='Fracture_01'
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
                machined('Plug neck',[(.125,-.099),(.084,-.082),(.071,.064),(.051,.137)],C,4,axial,16)
                box('Handle',cx+.117,-.098,.034,.03,.12,.035,R,0)
                for t in (-.039,-.153):
                    box('Grip lug',cx+.094,t,.034,.073,.021,.036,Y,0)
            else:
                machined('Plug neck',[(.097,-.099),(.051,.137)],C,4,axial,8)
            machined('Line',[(.051,.13708),(.051,.15162)],R,6,axial,8)
        else:
            axial=lambda x,z,t:(cx+x,t-.105,.036-z)
            sides=14 if near else 8
            def turn(name,profile,m,row):
                machined(name,profile,m,row,axial,sides)
            turn('Ferrule',[(.082,-.087),(.071,-.059),(.071,.07),(.057,.107)],C,4)
            turn('Seal',[(.077,-.122),(.125,-.122),(.125,-.108)],R,7)
            turn('Lock',[(.125,-.108),(.125,-.101),(.082,-.085)],Y,0)
            turn('Pilot',[(.001,-.155),(.077,-.149),(.077,-.121)],C,3)
            turn('Line',[(.051,.13708),(.051,.15162)],R,6)
            turn('Stored sleeve',[(.048,.104),(.048,.138)],R,6)
            for i in range(5 if near else 3):
                t=.108+i*.015
                turn('Rib',[(.052,t),(.052,t+.007)],D,1)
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
        profile=[(.041,-.005),(.041,0)]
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
    for i in range(3):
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
            verts.extend(axis(u*cos(a),u*sin(a),d) for u,d in ((r,z),(s,w)))
        for i in range(n):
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
        if 'projection' in o:
            g.materials[0]=bpy.data.materials['Stowed_SentryFinish' if o['section']=='Stowed' else 'SentryFinish']
            for li,loop in enumerate(g.loops):
                p=g.vertices[loop.vertex_index].co/S
                g.uv_layers.active.data[li].uv=((2232+(1008 if S>1 else 0)-318*p.x)/4096,1-(768-318*p.z)/4096)
            continue
        if 'tile' in o:
            g.materials[0]=bpy.data.materials['SentryFinish']
            a,b,c,d=o['bounds']
            for li,loop in enumerate(g.loops):
                u,v=((a,b),(c,b),(c,d),(a,d))[loop.vertex_index]
                g.uv_layers.active.data[li].uv=((2232+336*o['tile']+318*u)/4096,1-(768-318*v)/4096)
            continue
        if 'crown' in o:
            g.materials[0]=bpy.data.materials['SentryFinish']
            continue
        if 'safety' in o:
            g.materials[0]=bpy.data.materials[atlas]
            continue
        if label in (P,E):continue
        row=o.get('turned',{Y:0,D:1,R:2,C:3,'Stowed_PaintedMetalYellow':0,'Stowed_Chrome':3,'Spool_Chrome':3,'Stowed_Rubber':6}.get(label,1))
        if o.name.startswith('Stored sleeve') or lod==3 and o['section']=='Stowed':mat='Stowed_SentryFinish'
        elif o['section']=='Stowed':mat='Stowed_Rubber' if o.name.startswith(('Bellows','Line')) else 'Stowed_SentryFinish'
        elif o['section']=='Spool':mat='Spool_Chrome'
        elif o['section']=='Charge':mat='Stowed_SentryFinish'
        else:mat='SentryFinish'
        g.materials[0]=bpy.data.materials[mat]
        uv=g.uv_layers.active
        for f in g.polygons:
            for li in f.loop_indices:
                if o.name.startswith(('Hex','Bolt','Console screw')) and label in (C,'Stowed_Chrome'):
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
                    v=.5-(pos.z/S-.101)*9.4
                elif o.name.startswith('Vent') and not o.name.startswith('Vent lip'):
                    idx=g.loops[li].vertex_index
                    u=(3220+(-287 if idx in (0,1) else 287))/4096
                    v=.5+(.382 if idx in (0,3) else -.382)
                    row=2
                elif 'label_v' in o:
                    pos=g.vertices[g.loops[li].vertex_index].co
                    u=(3584+(480 if pos.x<-.396*S else -480))/4096
                    v=(o['label_v']-(96 if pos.z>(.22 if o['label_v']==112 else -.276)*S else -96))/512
                    row=5
                elif o.name=='Console':
                    pos=g.vertices[g.loops[li].vertex_index].co
                    u=.75-pos.z/S*.74
                    v=.5+(-pos.x/S-.396)*5.95
                elif o.name.startswith('Drum well'):
                    pos=g.vertices[g.loops[li].vertex_index].co
                    u=(2560+(-pos.x/S-cx)*840)/4096
                    v=.5+pos.z/S*1.64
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
        o.location=pos
        aim(o)
        o.data.ortho_scale=S
        scene.render.filepath=str(root/('Distance%d.png'%(i+(3 if S>1 else 0))))
        bpy.ops.render.render(write_still=True)
    o.matrix_world=original
    o.data.ortho_scale=scale
    scene.render.resolution_x=scene.render.resolution_y=512
    scene.cycles.samples=32
    scene.render.filepath=str(assets/(prefix+'.png'))
    bpy.context.view_layer.update()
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

for size in (50,150):
    S=size/100;depth=1 if size==50 else 2/3
    k=1.5/S
    cx,seatY,seatZ,feedY=(-.078,0,.406,0) if S<1 else (-.084,-.059,.104,.091)
    prefix='Hose'+str(size)
    for lod,segments in enumerate((32,12,10,8)):
        if "--mid-only" in sys.argv and lod not in (1,2):continue
        prepare()
        for o in bpy.context.scene.objects:
            assert all(abs(q.x)<=S/2+.003 and abs(q.y)<=S*depth/2+.041 and abs(q.z)<=S/2+.003 for q in (o.matrix_world@v.co for v in o.data.vertices)),o.name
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
            # Conservative caps below VRage's surface-area interpolation for these housings.
            cap={50:(2000,400),150:(3250,1050)}[size][lod-1]
            triangles=sum(len(p.vertices)-2 for o in bpy.context.scene.objects for p in o.data.polygons)
            slots={o.data.materials[p.material_index].name for o in bpy.context.scene.objects for p in o.data.polygons}
            assert triangles<=cap and len(slots)<=(8 if lod==1 else 6),(prefix,lod,triangles,slots)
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


