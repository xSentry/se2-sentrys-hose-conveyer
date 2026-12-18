using System;
using System.IO;
using System.Reflection;
using System.Runtime.Loader;
AssemblyLoadContext.Default.Resolving += (ctx,id) => {
 foreach (string dir in args) {
 var file=Path.Combine(dir,id.Name+".dll");
 if(File.Exists(file)) return ctx.LoadFromAssemblyPath(file);
 }
 return null;
};
var type=Assembly.LoadFrom(Path.Combine(args[0],"SentryHose.dll")).GetType("SentryHose.HosePlugin",true);
using var plugin=(IDisposable)Activator.CreateInstance(type,new object[]{null});
var hooks=(System.Collections.IList)type.GetField("hooks",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(plugin);
Console.WriteLine("Hooks active: "+hooks.Count);
if(hooks.Count!=26) Environment.ExitCode=1;
var hint=type.GetField("terminalHint",BindingFlags.NonPublic|BindingFlags.Static)?.GetValue(null) as FieldInfo;
if(hint?.FieldType.Name!="InteractionHintScreenViewModel" || hint.DeclaringType?.Name!="UseTerminalAction")
    throw new MissingFieldException("Cannot override the native inventory prompt");
Console.WriteLine("Native inventory hint binding verified.");


// Exercise the actual game overloads in a disposable process. The renderer is
// disabled so no graphics device or running world is required.
const BindingFlags priv=BindingFlags.Instance|BindingFlags.NonPublic;
var line=type.GetField("current",priv).GetValue(plugin);
var reel=line.GetType().GetField("reel",priv).GetValue(line);
var panel=reel.GetType().GetMethod("Panel",priv);
var uiType=panel.GetParameters()[0].ParameterType;
var ui=System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(uiType);
var frame=panel.GetParameters()[1].ParameterType;
var vec=frame.GetProperty("Origin").PropertyType;
object V(double x,double y,double z)=>Activator.CreateInstance(vec,x,y,z);
var blend=frame.GetMethod("Blend",BindingFlags.Static|BindingFlags.NonPublic);
var ctor=frame.GetConstructors()[0];
var packPose=ctor.Invoke(new object[]{V(0,0,0),V(1,0,0),V(0,1,0),V(0,0,1),1.5});
// Exercise the real Heavy orientation, ferrule registration and axial
// transition without a live scene. An empty gravity field needs no port.
{
    var face=ctor.Invoke(new object[]{V(0,0,0),V(1,0,0),V(0,1,0),V(0,0,1),1.5});
    frame.GetProperty("Heavy",priv).SetValue(face,true);
    object Read(string key)=>line.GetType().GetField(key,priv).GetValue(line);
    void Write(string key,object value)=>line.GetType().GetField(key,priv).SetValue(line,value);
    var start=frame.GetProperty("Outlet",priv).GetValue(face);
    double Axis(object point,string axis)=>(double)vec.GetField(axis).GetValue(point);
    var path=(System.Collections.Generic.List<System.Numerics.Vector3>)Read("returnPath");
    var route=Read("route");
    var points=(System.Collections.Generic.List<System.Numerics.Vector3>)route.GetType().GetField("Path",priv).GetValue(route);
    var rewind=type.GetMethod("ReturnHeavy",priv);
    var tail=frame.GetMethod("Point",priv);
    Write("start",start);
    foreach(double span in new[]{.7,1.6,8,145}){
        path.Clear();path.Add(default);path.Add(new(0,0,(float)span));
        Write("returnLength",(float)span);
        Write("indexing",false);
        var released=ctor.Invoke(new object[]{V(Axis(start,"X"),Axis(start,"Y"),Axis(start,"Z")+span+.20562),
            V(1,0,0),V(0,0,-1),V(0,1,0),1.5});
        Write("nozzle",released);
        double duration=Math.Clamp(640+span*180,810,14000)+195+350;
        Write("motionDuration",duration);
        object last=null;
        for(double ms=Math.Max(0,duration-1450);ms<=duration;ms+=5){
            rewind.Invoke(plugin,new object[]{null,face,released,ms,.005d});
            var pose=Read("nozzle");
            var point=tail.Invoke(pose,new object[]{0d,.13708,0d});
            var origin=frame.GetProperty("Origin").GetValue(pose);
            int i=0;
            foreach(string axis in new[]{"X","Y","Z"}){
                if(Math.Abs(Axis(point,axis)-Axis(start,axis)-points[^1][i++])>.0001)
                    throw new InvalidOperationException("Detached Heavy ferrule");
                if(last!=null && Math.Abs(Axis(origin,axis)-Axis(last,axis))>.055)
                    throw new InvalidOperationException("Heavy return jumped at "+ms);
                if(ms==duration && Math.Abs(Axis(origin,axis)-Axis(frame.GetProperty("Cradle",priv).GetValue(face),axis))>.00001)
                    throw new InvalidOperationException("Heavy coupling missed its cradle");
            }
            last=origin;
        }
    }
    Console.WriteLine("Heavy return continuity and ferrule registration verified on four payouts.");
}
var seatPack=type.GetMethod("BackpackSeat",BindingFlags.Static|BindingFlags.NonPublic);
foreach(var (ms,offset,angle) in new[]{(240d,.125,.52),(438d,0d,.26),(514d,0d,0d),(900d,0d,0d)})
{
    var pose=seatPack.Invoke(null,new object[]{packPose,ms});
    double Axis(string property,string axis) =>
        (double)vec.GetField(axis).GetValue(frame.GetProperty(property).GetValue(pose));
    if(Math.Abs(Axis("Origin","Y")-offset)>1e-6 ||
       Math.Abs(Math.Atan2(Axis("Out","X"),Axis("Out","Z"))-angle)>1e-6)
        throw new InvalidOperationException("Backpack seating or lock rotation changed");
}
Console.WriteLine("Backpack approach, screw motion and locked pose verified.");
foreach(double size in new[]{.5,1.5}){
    var a=ctor.Invoke(new object[]{V(0,0,-3),V(1,0,0),V(0,1,0),V(0,0,1),size});
    var b=ctor.Invoke(new object[]{V(.2,-.2,-.6),V(1,0,0),V(0,0,1),V(0,-1,0),size});
    for(int i=0;i<=40;i++){
        var f=blend.Invoke(null,new object[]{a,b,i/40d});
        reel.GetType().GetMethod("Pose",BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,new object[]{f});
        panel.Invoke(reel,new object[]{ui,f,i%2==0,i/40d});
    }
}
Console.WriteLine("Both coupling transforms and gauge drawing exercised with graphics disabled.");
var core=Assembly.Load("VRage.Core");
var lib=Assembly.Load("VRage.Library");
// Exercise native fixed-point conversions and the bindings used on the host.
const BindingFlags hiddenStatic=BindingFlags.NonPublic|BindingFlags.Static;
var charge=type.GetField("ChargeDefinition",hiddenStatic).GetValue(null) as FieldInfo;
var replay=Assembly.Load("VRage.Multiplayer").GetType("Keen.VRage.Multiplayer.Replications.InProcess.InProcessReplicationSessionComponent");
if(charge?.FieldType.Name!="CharacterChargeStatFromSeatResourceDefinition" ||
   replay?.GetProperty("ReplayContext")?.PropertyType.Name!="ReplayContext")
    throw new MissingMemberException("Backpack supply bindings unavailable");
var fixedType=lib.GetType("Keen.VRage.Library.Mathematics.FixedPoint");
var convert=fixedType.GetMethod("op_Explicit",new[]{typeof(float)});
object Fixed(float value)=>convert.Invoke(null,new object[]{value});
var rate=type.GetMethod("SupplyRate",hiddenStatic);
var amount=type.GetMethod("SupplyAmount",hiddenStatic);
float FrameAmount(object flow)=>(float)amount.Invoke(null,new[]{flow});
foreach(float maximum in new[]{50f,12.5f})
{
    float Charge(float missing)=>FrameAmount(rate.Invoke(null,new object[]{Fixed(maximum),missing}));
    if(Charge(0)!=0 || Charge(-1)!=0 || FrameAmount(Fixed(0))!=0 || FrameAmount(Fixed(-1))!=0 ||
       Math.Abs(Charge(100)-maximum/60)>.001 || Math.Abs(Charge(.01f)-.01f)>.0001 ||
       Math.Abs(FrameAmount(Fixed(maximum/2))-maximum/120)>.001)
        throw new InvalidOperationException("Incorrect suit resource flow");
}
Console.WriteLine("Seat charging bindings, zero supply, partial supply and capacity limits verified.");
var manager=lib.GetType("Keen.VRage.Library.Reflection.MetadataManager");
var instance=manager.BaseType.GetProperty("Instance",BindingFlags.Public|BindingFlags.Static)?.GetValue(null) ?? manager.BaseType.GetField("Instance",BindingFlags.Public|BindingFlags.Static).GetValue(null);
manager.GetMethod("PushContext",new[]{typeof(Assembly[])}).Invoke(instance,new object[]{new Assembly[]{lib,core}});
var bump=lib.GetType("Keen.VRage.Library.Memory.BumpAllocator");
var allocator=bump.GetProperty("Instance").GetValue(null);
bump.GetMethod("Initialize").Invoke(allocator,null);
var archive=Assembly.Load("VRage.Library").GetType("Keen.VRage.Library.Serialization.Binary.BinaryArchiveReader");
var reader=core.GetType("Keen.VRage.Core.Model.Serialization.Binary.VRageBinaryModelReader");
foreach(string path in Directory.GetFiles(Path.Combine(args[0],"Mods","Sentry Hose","Content"),"*.vrm")){
    using var file=File.OpenRead(path);
    using var model=(IDisposable)Activator.CreateInstance(reader,Activator.CreateInstance(archive,file,true));
    dynamic data=reader.GetMethod("ReadModelData").Invoke(model,null);
    Console.WriteLine($"{Path.GetFileName(path)} {data.BoundingBox}");
    if(data.LODs.Length!=4) throw new InvalidDataException(path);
    bool heavy=Path.GetFileName(path).StartsWith("HoseHeavy");
    double width=Path.GetFileName(path).StartsWith("Hose50") ? .5 : 1.5;
    // SDK ModelLimitsChecker, nominal dimensions, zero bias, no fracture allowance.
    int[] limits=width<1 ? [12000,2000,400,32] : [15000,3250,1050,32];
    for(int i=0;i<4;i++){
        using var lod=(IDisposable)reader.GetMethod("ReadLOD").Invoke(model,new object[]{i});
        dynamic mesh=lod.GetType().GetMethod("ReadMeshData").Invoke(lod,null);
        dynamic vertices=lod.GetType().GetMethod("ReadVertexData").Invoke(lod,null);
        Array positions=vertices.Vertices;
        int[] indices=vertices.TriangleIndices;
        if(indices.Length%3!=0 || indices.Length/3>limits[i])
            throw new InvalidDataException($"{path} LOD{i} exceeds {limits[i]} triangles");
        double minX=99,minY=99,minZ=99,maxX=-99,maxY=-99,maxZ=-99;
        foreach(dynamic q in positions){minX=Math.Min(minX,q.X);minY=Math.Min(minY,q.Y);minZ=Math.Min(minZ,q.Z);maxX=Math.Max(maxX,q.X);maxY=Math.Max(maxY,q.Y);maxZ=Math.Max(maxZ,q.Z);}
        Console.WriteLine($"LOD{i} triangles={indices.Length/3} {minX:F3} {maxX:F3} {minY:F3} {maxY:F3} {minZ:F3} {maxZ:F3}");
        double nozzleMin=99,nozzleMax=-99,ribMin=99,ribMax=-99;
        int offset=0;
        var ids=new System.Collections.Generic.HashSet<string>();
        foreach(dynamic part in mesh.Parts){
            string id=part.PartId.ToString();
            var fields=id.Split('-');
            if(i==0 && !path.EndsWith("NonFractured.vrm") && !id.StartsWith("Fracture_"))
                throw new InvalidDataException("Damage mesh missing physics group "+id);
            id=fields[^1];
            ids.Add(id);
            if(i==0 && (id=="Stowed_SentryFinish" || id=="Stowed_Rubber"))
            {
                for(int j=0;j<part.IndicesCount;j++)
                {
                    dynamic v=positions.GetValue(indices[offset+j]);
                    if(id=="Stowed_SentryFinish"){nozzleMin=Math.Min(nozzleMin,width<1||heavy?v.Z:v.Y);nozzleMax=Math.Max(nozzleMax,width<1||heavy?v.Z:v.Y);}
                    else if(heavy){
                        double x=v.X-.125,y=v.Y-.125;
                        double radius=Math.Sqrt(x*x+y*y);
                        ribMin=Math.Min(ribMin,-radius);ribMax=Math.Max(ribMax,radius);
                    }
                    else {ribMin=Math.Min(ribMin,v.X);ribMax=Math.Max(ribMax,v.X);}
                }
            }
            if(id=="ConveyorsAtlas")
            {
                double halfDepth=width>1?.5:.25;
                for(int j=0;j<part.IndicesCount;j++)
                {
                    dynamic v=positions.GetValue(indices[offset+j]);
                    if(Math.Abs(v.X-.125)>width*.5+.003 || Math.Abs(v.Y-.125)>width*.5+.003 || Math.Abs(v.Z-.125)>halfDepth+.003)
                        throw new InvalidDataException($"Conveyor surface exceeds housing {path} LOD{i} {v.X} {v.Y} {v.Z}");
                }
            }
            if(i==0 && id=="EmissiveGreen")
            {
                int levels=width<1?6:10;
                if(part.IndicesCount!=levels*18)throw new InvalidDataException("Gauge segment count");
                int winding=0;
                for(int j=0;j<part.IndicesCount;j+=3)
                {
                    dynamic a=positions.GetValue(indices[offset+j]);
                    dynamic b=positions.GetValue(indices[offset+j+1]);
                    dynamic c=positions.GetValue(indices[offset+j+2]);
                    int sign=Math.Sign((b.X-a.X)*(c.Y-a.Y)-(b.Y-a.Y)*(c.X-a.X));
                    if(sign==0 || (winding!=0 && winding!=sign))throw new InvalidDataException("Inconsistent gauge face orientation");
                    winding=sign;
                }
                double x=0,y=0;
                for(int j=0;j<part.IndicesCount;j++)
                {
                    dynamic v=positions.GetValue(indices[offset+j]);
                    x+=v.X;y+=v.Y;
                }
                if(Math.Abs((.125-x/part.IndicesCount)/width-(heavy?.085:.396))>.004 ||
                   Math.Abs((y/part.IndicesCount-.125)/width+(heavy?-.468:.131))>.004)throw new InvalidDataException("Gauge alignment");
            }
            offset+=part.IndicesCount;
        }
        if(i==0){
            var surfaces=new System.Collections.Generic.HashSet<string>();
            foreach(dynamic section in mesh.Sections)
                if(section.Parts.Length>0)surfaces.Add(section.Name.Id.ToString());
            var required=width<1 ? new[]{"SmallConveyor_Back_01"} :
                new[]{"LargeConveyor_Back_01","SmallConveyor_Left_01","SmallConveyor_Right_01","SmallConveyor_Top_01","SmallConveyor_Bottom_01"};
            if(!surfaces.IsSupersetOf(required))throw new InvalidDataException("Missing native hover sections");
            Console.WriteLine($"Verified {required.Length} native conveyor hover sections");
            Console.WriteLine($"Coupling length {nozzleMax-nozzleMin:F4} m, hose OD {ribMax-ribMin:F4} m");
            // The heavy grip screws extend past its ferrule. Check the
            // axial extent of the rigid parts, excluding the parked ribs.
            double rigidLength=1.5*(heavy ? .150+.143 : .155+.122);
            if(Math.Abs(nozzleMax-nozzleMin-rigidLength)>.001 || Math.Abs(ribMax-ribMin-(heavy?.306:.153))>.001)
                throw new InvalidDataException("Incorrect full-size coupling or hose");
        }
        if(i==0 && !ids.Contains("AtlasDecal_Trims01")) throw new InvalidDataException("Missing casing trim");
        if(offset!=indices.Length || !ids.Contains(i==3?"SentryFinish":"PaintedMetalColorable") || i==3 && (ids.Count!=1 || indices.Length>96)) throw new InvalidDataException(path);
        if(i<3 && !ids.IsSupersetOf(new[]{"Stowed_SentryFinish","Stowed_Rubber","SentryFinish"}))
            throw new InvalidDataException("Missing nozzle geometry");
    }
}
bump.GetMethod("Dispose").Invoke(allocator,null);
