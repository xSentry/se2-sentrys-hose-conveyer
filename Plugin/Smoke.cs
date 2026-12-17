#if HOSE_SMOKE
using Keen.Game2.Simulation.GameSystems;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks.ResourceDistribution.Conveyors;
using Keen.Game2.Client.UI.TerminalScreen.ControlPanel;
using Keen.Game2.Client.UI.TerminalScreen;
using Keen.Game2.Simulation.GameSystems.Definitions;
using Keen.Game2.Simulation.WorldObjects.CubeGrids.ResourceDistribution.Conveyors;
using Keen.VRage.DCS.Definitions;
using Keen.Game2.Simulation.GameSystems.Toolbars;
using Keen.Game2.Simulation.WorldObjects.Tools;
using Keen.VRage.DCS.Components;
using Keen.Game2.Client.UI.HUD.Toolbar.ToolbarState;
using Keen.Game2.Client.GameSystems.BlockPlacement.BlockPlacer;
using Keen.Game2.Client.GameSystems.PlayerControl;
using Keen.Game2.Simulation.GameSystems.Progression;
using Keen.VRage.Core.Game.Components;
using Keen.VRage.Library.Reflection.DependencyInjections;
using Keen.VRage.Library.Utils;
using Keen.VRage.Physics.Data;
using Keen.Game2.Simulation.Utils;
using Keen.VRage.Core.Game.Definitions;
using Keen.VRage.Core.Game.Systems;
using Keen.VRage.Library.Mathematics;
using Keen.VRage.Core;
using Keen.VRage.Core.Game.Data;
using Keen.Game2.Simulation.StreamedUI.Categories;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.VRage.Core.Project;
using Keen.VRage.Core.Worlds;
using Keen.VRage.DCS.ObjectBuilders;
using MonoMod.RuntimeDetour;
using LoadTask=Keen.VRage.Library.Threading.Task;
namespace SentryHose;
public sealed partial class HosePlugin
{
    private int gateTicks;
    private bool gateTested;
    private void TestCargo(Session host, Bridge pair,bool verify=false)
    {
        if(!verify && (step<1 || step>13) && step!=96) return;
        var plate=host.Get<ItemDefinitionPostProcessor>().AllItems.First(i=>i.Guid==new Guid("292eba9e-e5f8-4951-8038-e476a677b584"));
        var a=pair.A.System.IterateAllInventories().First();
        var b=pair.B.System.IterateAllInventories().First();
        if(a.CountItem(plate)!=0 || b.CountItem(plate)!=0)throw new Exception("Nonempty test inventories");
        a.AddItemByDef(plate,null,1);
        foreach(var (from,to) in new[]{(a,b),(b,a)})
        {
            foreach(var reachable in ConveyorSystemComponent.IterateReachableInventories(from,plate))
                if(reachable==to)
                {
                    from.TransferByDef(reachable,plate,null,1,false);
                    break;
                }
            if(from.CountItem(plate)!=0 || to.CountItem(plate)!=1)throw new Exception("Plate transfer failed");
            Log($"Steel plate {(from==a?"out":"back")} source={from.CountItem(plate)} destination={to.CountItem(plate)}");
        }
        if(a.CountItem(plate)==1) a.RemoveItemByDef(plate,1);
        if(b.CountItem(plate)==1) b.RemoveItemByDef(plate,1);
    }

    private static void Inspect(BlockKindDefinition kind)
    {
        foreach(var composite in kind.Blocks) composites[composite.Guid]=composite;
        if (!((string)kind.Name).Contains("Hose Connector")) return;
        hoseKind=kind;
        Log($"Catalog: {kind.Name} {kind.Blocks.Length} server entries");
        foreach (var block in kind.Blocks)
        {
            var def = block.TryGetDefinition<CubeBlockComponent,CubeBlockDefinition>();
            Log($"Block {def?.Guid} size={def?.DisplaySize} ingredients={def?.Items.Length} icon={def?.UIData.Icon}");
        }
    }

    private static readonly Dictionary<Guid,EntityCompositeDefinition> composites = [];
    private static BlockKindDefinition? hoseKind;
    private readonly List<CubeBlockComponent> painted=[];
    private int step, countdown,clientChecks,hostChecks;
    private int paintStep;
    private bool roundTrip, saveRequested;
    private async System.Threading.Tasks.Task SaveTest()
    {
        try {
            var core=(Keen.Game2.Simulation.RuntimeSystems.CoreScenes.GameCoreScene)Singleton<VRageCore>.Instance.Engine.Scene.UserObject;
            var w=core.GameServer!.TryGet<Keen.Game2.Game.SessionComponents.WorldSessionComponent>()!;
            if(w.DisplayName!="HoseGate19" && w.DisplayName!="Concordia Research Facility 2" && w.DisplayName!="Hose QA 090232") { Log("Skipping test save "+w.DisplayName);return; }
            var result=await w.TrySaveWorldSession((w.DisplayName=="HoseGate19"?"HoseRestore":"Hose QA ")+DateTime.Now.ToString("HHmmss"),variant:null);
            Log("QA saved "+result+" "+w.DisplayName);
        } catch(Exception e){Log("QA failed "+e);}
    }
    private static readonly string[] ids = ["d8c7676e-1e5a-5457-9135-e96b9e37e6d0","cfa99ff7-fd8d-4599-8acd-7f9fff4825d8","54489300-85b8-56ad-9c78-8e142133ce8d","86c1fa1c-e6a0-44d8-bbdc-f5604202151c"];
    private readonly List<Vector3D> stations=[];
    private Port? removedReceiver;
    private int stressFrame;
    private string? angleCode;
    private readonly List<Vector3D> showcase=[];
    // Retail scene capture driver. Only the diagnostic binary reads these controls.
    private Line? subject;
    private string shot="",lastRig="";
    private Port? receiver;
    private int settle;
    // Sample a real generator boundary in the loaded world, away from
    // the camera. No diagnostic field override is active for this command.
    private void NativeBoundary(Port port)
    {
        var original=current;
        try{
            foreach(var field in fields.OrderBy(f=>f.Radius)){
                var f=Frame.At(field.Frame,1);
                foreach(var axis in new[]{f.Out,-f.Out,f.Up,-f.Up,f.Right,-f.Right}){
                    var origin=f.Origin+axis*(field.Radius-6);
                    var outside=origin+axis*12;
                    var insideG=GravityAt(origin);
                    if(insideG.Length()<.01 || GravityAt(outside).Length()>.00001)continue;
                    current=new Line();
                    hose.Select(25);
                    start=origin;
                    nozzle=f with {Origin=outside,Size=Frame.HoseSize};
                    for(int i=0;i<120;i++)DropStep(port,1d/120);
                    double drift=(nozzle.Origin-outside).Length();
                    current.velocity=-axis*.5;
                    for(int i=0;i<120;i++)DropStep(port,1d/120);
                    double coast=(nozzle.Origin-outside).Length();
                    current.velocity=default;
                    start=outside;
                    nozzle=nozzle with {Origin=origin};
                    for(int i=0;i<12;i++)DropStep(port,1d/120);
                    Log($"Native field edge radius={field.Radius:F1} inside={insideG.Length():F4} outside={GravityAt(outside).Length():F4} stationary drift={drift:F6} coast={coast:F4} reverse speed={current.velocity.Length():F4} expected={insideG.Length()*.1:F4}");
                    if(Math.Abs(coast-.5)<.001 && Math.Abs(current.velocity.Length()-insideG.Length()*.1)<.01 && drift<1e-6)return;
                }
            }
            Log("No unobstructed native boundary available");
        }finally{current=original;}
    }

    // Straight, unobstructed pull through the live collider and gravity adapters.
    private void CheckReserve(Port port)
    {
        var face=Frame.Socket(port);
        var probe=new Line();
        probe.hose.Select(port.Capacity);
        probe.start=face.Outlet;
        var axis=face.Out*.8+face.Right*.6;
        foreach(double left in port.Capacity==25?new[]{10,6,5,4,2.5,1,.25}:new[]{85,31,30,25,15,5,2,1,.25}){
            double span=probe.hose.Length-left;
            probe.end=probe.start+axis*span;
            probe.nozzle=face.Along(-axis,face.Up) with {Origin=probe.end+axis*(Frame.HoseSize*Frame.Tail),Size=Frame.HoseSize};
            probe.nextProbe=0;
            RouteHose(port,face,probe);
            double bend=0;
            foreach(var p in probe.route.Path){
                var d=World(p);
                bend=Math.Max(bend,(d-axis*Vector3D.Dot(d,axis)).Length());
            }
            Log($"Reserve {port.Capacity} left={left:F2} bend={bend:F3} payout={probe.route.Length:F3} pins={probe.route.Contacts} blocked={probe.obstructed!=0}");
        }
        if(port.Capacity==150){
            foreach(var dir in new[]{-face.Out*.8+face.Up*.6,face.Right,face.Up,-face.Out}){
                probe.end=probe.start+dir*65;
                probe.nozzle=face.Along(-dir,face.Right) with {Origin=probe.end+dir*(Frame.HoseSize*Frame.Tail),Size=Frame.HoseSize};
                probe.nextProbe=0;
                RouteHose(port,face,probe);
                var p=probe.route;
                var mid=p.Length>0?(World(p.At(.5f*p.Length))-World(p.At(.25f*p.Length)+p.At(.75f*p.Length))*.5).Length():0;
                Log($"Pull angle={Vector3D.Dot(dir,face.Out):F2} bend={mid:F3} payout={p.Length:F3} pins={p.Contacts} blocked={probe.obstructed!=0}");
            }
        }
        if(deckRig==null || PhysicsField?.GetValue(port.Socket) is not Keen.VRage.Physics.IPhysics sim)return;
        using var sphere=sim.AllocateCollider(new Keen.VRage.Physics.Colliders.SphereColliderArgs(.081f));
        var origin=orbitBasis.Point(-6,28,5);
        var along=HoseView.Local(orbitBasis.Right);
        var down=HoseView.Local(-orbitBasis.Up);
        float Cast(System.Numerics.Vector3 a,System.Numerics.Vector3 b)=>SweepSphere(sim,sphere,origin+World(a),World(b-a));
        foreach(float fall in new[]{0f,2f}){
            var route=new Route();
            var ok=route.Solve(along*.5f,along*11.8f,along*12,down,default,.081f,port.Capacity,
                (float)probe.hose.Sag(12),Cast,p=>HoseView.Local(GravityAt(origin+World(p))),bow:down,reel:probe.hose,fall:fall);
            int hits=0,ground=0;
            for(int j=1;j<route.Path.Count;j++)if(Cast(route.Path[j-1],route.Path[j])<1)hits++;
            for(int i=1;i<100 && ok;i++){
                var p=route.At(i*route.Length/100);
                if(Cast(p,p+down*.05f)<1)ground++;
            }
            Log($"Deck {port.Capacity} drop={fall} ok={ok} hits={hits} contact={ground}/99 length={route.Length:F3} g={GravityAt(origin).Length():F2} floor={Cast(default,down*3)*3:F2}");
        }
    }

    private Frame orbitBasis;
    private int orbit;
    private readonly System.Numerics.Vector3[] motionSamples=new System.Numerics.Vector3[21];
    private void Orbit()
    {
        var old=camera;
        var view=orbitBasis;
        var center=showcase[1];
        if(orbit==0)current.eased.Clear();
        if(orbit>0 && orbit>(shot.Contains("double")?720:360)){current.handVelocity=current.handSpin=default;return;}
        int total=shot.Contains("double")?720:360;
        var k=Math.Min(orbit,total-orbit)*(shot.Contains("reverse")?-1:1);
        double angle=Math.Tau*k/180;
        var ray=view.Right*Math.Cos(angle)-view.Out*Math.Sin(angle);
        double distance=shot.Contains("close")?1.19:1.75;
        var aim= -ray;
        var right=Vector3D.Cross(aim,view.Up);
        var rotate=Quaternion.CreateFromForwardUp((Vector3)aim,(Vector3)view.Up);
        var eye=center+ray*distance-WorldTransform.Transform(new Vector3D(.32,-.172,-1.04),new WorldTransform(Vector3D.Zero,rotate));
        camera=new WorldTransform(eye,Quaternion.CreateFromForwardUp((Vector3)aim,(Vector3)view.Up));
        try{
            UpdatePose();
            var err=(WorldTransform.Transform(new Vector3D(.32,-.172,-1.04),camera)-nozzle.Origin).Length();
            if(PhysicsField?.GetValue(source!.Socket) is not Keen.VRage.Physics.IPhysics sim)return;
            using var sleeve=sim.AllocateCollider(new Keen.VRage.Physics.Colliders.SphereColliderArgs(.077f));
            var pp=current.Routed.Path;
            double turns=0;
            int blocked=0;
            for(int j=1;j<pp.Count;j++){
                var p=start+World(pp[j-1])-center;var q=start+World(pp[j])-center;
                var x=Vector3D.Dot(p,view.Right);var y=Vector3D.Dot(p,view.Out);var u=Vector3D.Dot(q,view.Right);var v=Vector3D.Dot(q,view.Out);
                turns+=Math.Atan2(y*u-x*v,x*u+y*v);
                if((p.Length()<1.7 || q.Length()<1.7) && SweepSphere(sim,sleeve,center+p,q-p)<1)blocked++;
            }
            float jump=0;
            for(int j=1;j<20;j++){
                var point=current.Routed.At(current.Routed.Length*j/20);
                if(orbit>0)jump=Math.Max(jump,System.Numerics.Vector3.Distance(point,motionSamples[j]));
                motionSamples[j]=point;
            }
            if(jump>.48)Log("Transition "+string.Join(" ",new[]{current.route,current.eased}.Select(shape=>string.Join(";",Enumerable.Range(1,9).Select(i=>{
                var w=start+World(shape.At(shape.Length*i/10))-center;
                return $"{Vector3D.Dot(w,view.Right):F1},{Vector3D.Dot(w,view.Up):F1},{Vector3D.Dot(w,view.Out):F1}";
            })))));
            Log($"Orbit {orbit} jump={jump:F4} reset={current.eased.ResetAt} guide={current.route.Contacts} len={current.Routed.Length:F3} turns={turns/Math.Tau:F3} hit={blocked} err={err:F3}");
            if(orbit<=total && (shot.StartsWith("orbit") || ++settle>15))orbit++;
        }finally{camera=old;}
    }

    private long driveTime;
    private Vector3D destination;
    private WorldTransform RampCamera(Port port){
        var view=rampFrame;
        double t=Math.Clamp((Environment.TickCount64-driveTime-300)/2600d,0,1);
        var from=Frame.Socket(port).Outlet-view.Right*1.35+view.Up*.18;
        var to=destination;
        var grip=from+(to-from)*Hose.Rewind(t)+view.Up*(Math.Sin(t*Math.PI)*2.65);
        var aim=to-from;
        aim-=view.Up*Vector3D.Dot(aim,view.Up);
        aim/=aim.Length();
        var rotate=Quaternion.CreateFromForwardUp((Vector3)aim,(Vector3)view.Up);
        var eye=grip-WorldTransform.Transform(new Vector3D(.32,-.172,-1.04),new WorldTransform(Vector3D.Zero,rotate));
        return new WorldTransform(eye,rotate);
    }
    private string? rampCmd;
    private Frame rampFrame;
    private string ReadTrial(string name)
    {
        try{return File.ReadAllText(Path.Combine(Root,name)).Trim();}
        catch(IOException){return "";}
    }
    private void RampCheck(){
        if(clientChecks%15!=0 || camera.Position.Length()<1 || !File.Exists(Path.Combine(Root,"Ramp")))return;
        var ports=cached.Where(p=>p.Reel).OrderBy(p=>(p.Position-camera.Position).Length()).ToArray();
        if(ports.Length==0)return;
        var cmd=ReadTrial("Ramp");
        if(cmd.Length==0)return;
        if(rampCmd==null){
            var v=Frame.At(camera,1);
            var g=GravityAt(camera.Position);
            if(g.Length()<.01)return;
            var up=-g/g.Length();
            var right=Vector3D.Cross(v.Out,up);right/=right.Length();
            rampFrame=new Frame(camera.Position,right,up,Vector3D.Cross(up,right),1);
        }
        var view=rampFrame;
        string Pos(Vector3D p){
            var x=p-view.Origin;
            return $"{Vector3D.Dot(x,view.Right):F2},{Vector3D.Dot(x,view.Up):F2},{Vector3D.Dot(x,view.Out):F2}";
        }
        var down=-view.Up;
        var port=ports.FirstOrDefault(p=>p.Capacity==150);
        if(port==null || PhysicsField?.GetValue(port.Socket) is not Keen.VRage.Physics.IPhysics sim)return;
        using var sphere=sim.AllocateCollider(new Keen.VRage.Physics.Colliders.SphereColliderArgs(.078f));
        double Gap(Vector3D p)=>SweepSphere(sim,sphere,p,down*6)*6;
        var existing=lines.FirstOrDefault(l=>l.held?.Socket==port.Socket);
        if(existing!=null)current=existing;
        if(cmd!=rampCmd){
            rampCmd=cmd;
            foreach(var p in ports.Take(5))Log($"Ramp port {p.Capacity} at {Pos(Frame.Socket(p).Outlet)} dir {Pos(view.Origin+Frame.Socket(p).Out)}");
            if(cmd=="map"){
                for(int z=0;z<17;z++){
                    var row=new List<string>();
                    for(int x=-10;x<=10;x++)row.Add($"{3-Gap(view.Point(x,3,z)):F1}");
                    Log($"Map z={z} "+string.Join(" ",row));
                }
                return;
            }
            var parts=cmd.Split(' ');
            if(parts.Length<3)return;
            hose.Reset();current.nextProbe=0;current.obstructed=0;
            held=port;hose.Select(port.Capacity);BeginPickup(Frame.Socket(port).Parked);hose.Grab();
            nozzle=view.Along(-view.Right+view.Up*.18,view.Out) with {Origin=view.Point(double.Parse(parts[0]),double.Parse(parts[1]),double.Parse(parts[2])),Size=Frame.HoseSize};
            current.handSpin=current.handVelocity=default;
            destination=nozzle.Origin;
            if(parts.Length>3)driveTime=Environment.TickCount64;
            else {driveTime=0;LeaveEnd();}
            current.route.Clear();current.eased.Clear();current.cable.Reset();current.cableTime=0;
            Log($"Ramp start {cmd} head={Pos(nozzle.Origin)}");
        }
        if(driveTime!=0 && hose.Phase==HosePhase.Carrying && Environment.TickCount64-driveTime>3300){
            Log($"Ramp release {cmd} head={Pos(nozzle.Origin)} velocity={current.handVelocity.Length():F2}");
            driveTime=0;LeaveEnd();
        }
        if(clientChecks%60!=0 || hose.Phase!=HosePhase.Dropped)return;
        var path=current.Routed;
        var row2=new List<string>();
        int ground=0,hits=0;double worst=0;int contacts=0;double gap=0;double central=0;int samples=0;
        for(int i=1;i<path.Path.Count;i++){
            if(path.Path[i-1].Length()>.45 && SweepSphere(sim,sphere,start+World(path.Path[i-1]),World(path.Path[i]-path.Path[i-1]))<1)hits++;
        }
        for(int i=1;i<100;i++){
            var w=start+World(path.At(path.Length*i/100));var h=Gap(w);
            if(h<.05)ground++;
            if(Math.Abs(Vector3D.Dot(w-view.Origin,view.Right)+.35)<.85 && Vector3D.Dot(w-view.Origin,view.Out)<8.6){
                central=Math.Max(central,h);samples++;
            }
            if(i>=12 && i<=90){
                double near=h;
                if(h>.05){
                    foreach(var dir in new[]{view.Right,-view.Right,view.Out,-view.Out}){
                        near=Math.Min(near,2*SweepSphere(sim,sphere,w,dir*2));
                    }
                }
                gap=Math.Max(gap,near);
                if(near<.05)contacts++;
            }
            if(i%5==0)row2.Add($"{Pos(w)}:{h:F2}");
            if(i>=12 && i<=90)worst=Math.Max(worst,h);
        }
        Log($"Rib sample {current.reel.TakeMetrics()} length={path.Length:F6} guide={current.route.Length:F6} peak={current.cable.Peak:F6} quiet={current.quiet} bumpAge={Environment.TickCount64-current.lastBump}");
        Log($"Ramp result {cmd} head={Pos(nozzle.Origin)} len={path.Length:F2} quiet={current.quiet} hits={hits} ground={ground} contact={contacts}/79 ramp={central:F3}/{samples} gap={gap:F3} worst={worst:F2} settle={current.route.SettleResult} "+string.Join(" ",row2));
    }

    private void MotionReview(Session world)
    {
        if(networkPass!=54 || showcase.Count!=2)return;
        var cmdFile=Path.Combine(Root,"Pose");
        if(clientChecks%3==0)
        {
            string cmd;
            try {cmd=File.ReadAllText(cmdFile).Trim();}catch(IOException){return;}
            if(cmd.Length!=0 && (shot!=cmd || lastRig!=angleCode))
            {
                if(lastRig!=angleCode)
                {
                    if(subject!=null && subject.hose.Phase!=HosePhase.Stowed)return;
                    var ends=showcase.Select(pos=>Ports(world).MinBy(p=>(p.Position-pos).Length())).ToArray();
                    if(ends.Where((p,i)=>p==null || (p.Position-showcase[i]).Length()>.14 || !p.Free).Any())return;
                    receiver=angleCode!.Contains("hatch")?Port.Faces(ends[1]!.Entity).Single(p=>p.Small):ends[1]!;
                    subject=new Line();
                    lines.Add(subject);
                    lastRig=angleCode;
                    subject.held=ends[0];
                    subject.hose.Select(ends[0]!.Capacity);
                    if(angleCode!.Contains("orbit"))CheckReserve(ends[0]!);
                    Log($"Rig {lastRig} fields={fields.Count} capacity={subject.hose.Length}");
                }
                current=subject!;
                switch(cmd.Split(' ')[0]){
                    case "grab":
                        if(held==null)held=Ports(world).MinBy(p=>(p.Position-showcase[0]).Length());
                        BeginPickup(Frame.Socket(held!).Parked);hose.Grab();break;
                    case "falltail":case "fallgrip":case "fallsteep":
                        var eyeFrame=Frame.At(camera,1);
                        var pitch=cmd=="fallsteep"?1.5:.74;
                        nozzle=nozzle.Along(eyeFrame.Right-eyeFrame.Up*pitch,eyeFrame.Out);
                        if(cmd=="fallgrip")nozzle=nozzle.Roll(Math.PI);
                        current.handVelocity=current.handSpin=default;
                        LeaveEnd();break;
                    case "floatthrow":case "float":case "split":case "fall":LeaveEnd();break;
                    case "drop":LeaveEnd();break;
                    case "recover" when hose.Phase==HosePhase.Dropped:BeginPickup(nozzle);hose.Recover();break;
                    case "attach" when held!=null && hose.Phase==HosePhase.Carrying:Connect(receiver!);break;
                    case "unlock" when display!=null:held=display.A;resumeCarry=true;BeginPickup(nozzle);hose.Release();break;
                    case "return":StartRewind();break;
                }
                orbit=0;shot=cmd;
                if(cmd=="native" && held!=null)NativeBoundary(held);
                settle=0;
            }
        }
        if(subject==null)return;
        current=subject;
        if(clientChecks%60==0 && subject!=null)Log("Fixture ribs "+subject.reel.TakeMetrics());
        if(shot is "glow" or "button" && source!=null)highlight=(source.Entity,shot=="button"?"HoseRewind":"Stowed");
        if(shot=="loose")selectedEnd=reel;
        if(shot is "usegrip" or "useswitch" && source!=null){
            var frame=Frame.Socket(source);bool key=shot=="useswitch";
            highlight=(source.Entity,key?"HoseRewind":"Stowed");
            ShowPrompt(source,key?frame.Button:frame.Cradle,key?frame.Size*.065:.17,"Hose",
                key?$"Press {UseGlyph} to retract hose":$"Press {UseGlyph} to grab hose");
        }
        if(hose.Phase==HosePhase.Stowed)return;
        ValidateLine();
        if(releasing)ReleaseSide(ref display);
        if(resumeOnClient){resumeOnClient=false;StartRewind(unlock:true);}
        if(releasing || source==null)return;
        var words=shot.Split(' ');
        if(words.Length>1 && int.TryParse(words[1],out int time)){
            if(hose.Phase==HosePhase.Retracting)motionTime=Environment.TickCount64-(long)(time*motionDuration/100);
            else transitionStart=Environment.TickCount64-time;
        }
        if(angleCode!.Contains("orbit") && hose.Phase==HosePhase.Carrying){Orbit();return;}
        UpdatePose();
        if(shot is "deny" or "size" or "hint"){
            var anchor=Frame.Socket(receiver!);
            ShowPrompt(receiver!,anchor.Origin,anchor.Size*.28,shot=="size"?"Connector 1.5 m":"Connector 0.5 m",
                $"{UseGlyph} Drop hose    ·    {Math.Max(0,hose.Length-current.route.Length):0.0} m left",
                shot=="deny"?"Use a different grid":shot=="size"?"Use a 0.5 m port":ClientBridge(held!,receiver!).Refusal(hose.Length));
        }
        if(hose.Phase==HosePhase.Retracting && current.route.Length==0 && (end-start).Length()>.25)
            Log($"Empty rewind {(end-start).Length():F3}");
        if(++settle==5 || settle%60==0){
            double angle=0;
            var pp=current.Routed.Path;
            for(int j=2;j<pp.Count;j++){
                var a=System.Numerics.Vector3.Normalize(pp[j-1]-pp[j-2]);
                var b=System.Numerics.Vector3.Normalize(pp[j]-pp[j-1]);
                angle=Math.Max(angle,Math.Acos(Math.Clamp(System.Numerics.Vector3.Dot(a,b),-1f,1f))*180/Math.PI);
            }
            if(settle==5 && source!=null && PhysicsField?.GetValue(source.Socket) is Keen.VRage.Physics.IPhysics phys){
                var eye=Frame.At(camera,1);
                var diff=nozzle.Origin-camera.Position;
                var g=GravityAt(nozzle.Origin);
                var down=g/Math.Max(.001,g.Length());
                Log($"Field {shot} reel={GravityAt(start).Length():F3} mid={GravityAt((start+end)*.5).Length():F3} head={g.Length():F3} speed={current.velocity.Length():F3}");
                Log($"Deck distance={Sweep(phys,nozzle.Origin,down,.02)} hand={Vector3D.Dot(diff,eye.Right):F3},{Vector3D.Dot(diff,eye.Up):F3},{Vector3D.Dot(diff,eye.Out):F3} floor={Vector3D.Dot(down,eye.Up):F3} toGrip={Vector3D.Dot(nozzle.Right,down):F3}");
            }
            if(hose.Phase==HosePhase.Dropped && GravityAt(nozzle.Origin).Length()>.01 && source!=null &&
                PhysicsField?.GetValue(source.Socket) is Keen.VRage.Physics.IPhysics floorPhysics){
                var gravity=GravityAt(nozzle.Origin);var downAxis=gravity/gravity.Length();
                var across=downAxis-nozzle.Up*Vector3D.Dot(downAxis,nozzle.Up);
                across/=Math.Max(.000001,across.Length());
                var rim=nozzle.Origin-nozzle.Up*.165+across*.144;
                Log($"Landing {shot} rim clearance mm={1000*Sweep(floorPhysics,rim,downAxis,.010)-32:F1} tilt={Vector3D.Dot(nozzle.Up,downAxis):F3} quiet={current.quiet}");
            }
            Log($"Pose {shot} {hose.Phase} blocked={current.obstructed!=0} curve={current.Routed.Length:F3} wave={current.cable.Peak:F4} spin={current.spin.Length():F3} maxTurn={angle:F2} speed={current.velocity.Length():F3} guide={current.route.Length:F3} center={nozzle.Origin-camera.Position} axis={nozzle.Up}");
        }
    }
    private bool PreviewLink(Session world)
    {
        if(networkPass!=54 || angleCode?.Contains("link")!=true || showcase.Count!=2)return false;
        if(trial.Count!=0)
        {
            if(clientChecks%120==0)Log($"Display span={(trial[0].sourcePivot-trial[0].targetPivot).Length():F3} curve {trial[0].route.Length:F3}m nodes={trial[0].route.Path.Count} PBR={trial[0].reel.DetailEnd:F3}");
            return true;
        }
        var ends=showcase.Select(pos=>Ports(world).MinBy(p=>(p.Position-pos).Length())).ToArray();
        if(ends.Any(p=>p==null) || ends.Where((p,i)=>(p!.Position-showcase[i]).Length()>.14 || !p.Free).Any())return false;
        var receiver=angleCode.Contains("hatch")?Port.Faces(ends[1]!.Entity).Single(p=>p.Small):ends[1]!;
        var pair=new Bridge(ends[0]!,receiver);
        if(!pair.Attach(ends[0]!.Capacity))return false;
        var line=new Line{display=pair,sourcePivot=pair.A.Position,targetPivot=pair.B.Position,visible=true};
        line.hose.Select(pair.A.Capacity);line.hose.Grab();line.hose.RequestLink();
        lines.Add(line);
        trial.Add(line);
        Log("Showcase connected");
        return true;
    }
    private readonly List<Entity> fixtures=[];
    private string? powerCmd;
    private void PowerQA(Session host)
    {
        if(angleCode?.Contains("power")!=true || fixtures.Count!=2)return;
        string cmd;
        try{cmd=File.ReadAllText(Path.Combine(Root,"Pose")).Trim();}catch(IOException){return;}
        if(cmd==powerCmd || cmd.Length==0)return;
        powerCmd=cmd;
        if(cmd.StartsWith("floatbump") && subject!=null){
            var eye=Frame.At(camera,1);
            var ball=new GridBuilder(host);
            ball.SetMotionType(BodyArgs.Motion.Dynamic);
            ball.SetRotation((Vector3)(-eye.Out),(Vector3)eye.Up);
            var target=cmd.Contains("span")?subject.start+World(subject.Routed.At(subject.Routed.Length*.5f)):subject.nozzle.Origin;
            ball.SetPosition(target+eye.Up*.68-(eye.Right+eye.Up+eye.Out)*.125);
            ball.SetBuildProgress(ball.AddBlock(Vector3I.Zero,IntegerOrientation.Identity,host.Get<DefaultPrefabsPostProcessor>().GetDefaultPrefabFor(composites[new Guid("580afeb0-9a1d-4a80-b2d0-35daa096d79f")])),1);
            var body=ball.BuildOne();
            body.Data.GetWritePtr<RigidBodyData>().LinearVelocity=(Vector3)(-eye.Up*1.5);
            Log("Dynamic grid released");
        }
        var pair=Ports(host).Where(p=>showcase.Any(x=>(p.Position-x).Length()<.2)).OrderByDescending(p=>p.Reel).ToArray();
        if(cmd.StartsWith("check")){
            foreach(var e in host.GetEntitiesOfType<PowerableBlockComponent>()){
                var b=e.Get<PowerableBlockComponent>();
                if(b.Grid==null || (e.Data.GetWorldTransform().Position-camera.Position).Length()>4)continue;
                Log($"Power grid={fixtures.IndexOf(b.Grid.Entity)} {b.Definition.Guid.ToString()[..4]} bounds={b.AABB} supplied={b.Supplied} working={b.Working}");
            }
        }
        if(pair.Length!=2){
            Log($"QA {cmd} remaining={pair.Length} free={pair.FirstOrDefault()?.Free} phase={subject?.hose.Phase} linked={subject?.simulation?.Linked} visible={subject?.visible} mesh={subject?.deployed!=null}");
            return;
        }
        var port=pair[cmd.EndsWith("B")?1:0];
        var block=port.Entity.Get<PowerableBlockComponent>();
        var label=cmd[..^1];
        Log($"QA {cmd} powered={pair[0].Powered}/{pair[1].Powered} grid={block.Grid.GridIsTurnedOn} enabled={block.Enabled} supplied={block.Supplied} infinite={Keen.Game2.Simulation.GameFeatureConfig.InfiniteResources} free={pair[0].Free}/{pair[1].Free} phase={subject?.hose.Phase} linked={subject?.simulation?.Linked} visible={subject?.visible} mesh={subject?.deployed!=null}");
        if(label=="off")block.Enabled=false;
        if(label=="on")block.Enabled=true;
        if(label=="cut")block.Grid.SetGridPower(false);
        if(label=="live")block.Grid.SetGridPower(true);
        if(label=="remove")block.Grid.RemoveBlock(block);
        if(label=="grind")block.ChangeBuildProgress(.02f-block.EffectiveBuildProgress);
    }
    private void UpdateComparison(Session host)
    {
        var mode=ReadTrial("Compare");
        if(mode.Length==0)return;
        if(mode==angleCode)return;
        angleCode=mode;
        // Retiring only the ports leaves loose batteries falling into the
        // next drop test. Clear the complete diagnostic stand before reuse.
        var retired=host.GetEntitiesOfType<CubeBlockComponent>().Select(x=>x.Get<CubeBlockComponent>())
            .Where(c=>c.Grid!=null && fixtures.Contains(c.Grid.Entity)).ToArray();
        foreach(var block in retired)block.Grid?.RemoveBlock(block);
        fixtures.Clear();
        var view=Frame.At(camera,1);orbitBasis=view;
        bool large=!mode.Contains("small");
        for(int i=0;i<2;i++)
        {
            double sign=i==0?1:-1;
            double angle=mode.Contains("side")?sign*1.22:mode.Contains("rear")?0:mode.Contains("front")?Math.PI:0;
            var grid=new GridBuilder(host);
            grid.SetMotionType(BodyArgs.Motion.Static);
            if(mode.Contains("hover-side"))angle=Math.PI/2;
            if(mode.Contains("angle"))angle=2.56;
            if(mode.Contains("link")) angle=Math.PI+sign*.82;
            if(mode.Contains("bend"))angle=Math.PI+sign*.29;
            if(mode.Contains("close"))angle=Math.PI+sign*.65;
            if(mode.Contains("hatch") && i==1)angle-=Math.PI;
            if(mode.Contains("motion")){
                angle=Math.PI+sign*(i==0?.62:1.04);
                if(mode.Contains("profile"))angle=Math.PI+sign*(i==0?.9:1.45);
                if(mode.Contains("flip"))angle=2*Math.PI-angle;
                if(mode.Contains("hatch") && i==1)angle-=Math.PI;
            }
            var dir=view.Out*Math.Cos(angle)+view.Right*Math.Sin(angle);
            var center=view.Point((large?.967:.395)*sign,.025,large?2.45:1.04);
            if(mode.Contains("review")){
                center=view.Point(sign*(large?.87:.313),.015,large?1.99:.77);
                if(mode.Contains("single")){
                    if(i==1)break;
                    center=view.Point(.022,.025,large?1.74:.68);
                }
            }
            if(mode.Contains("pair"))
                center=view.Point(i==0?.4:-.85,.025,i==0?2.45:2.2);
            if(mode.Contains("link"))
                center=view.Point(sign*(large?1.15:.66),large?1.03:.31,large?3.5:1.79);
            if(mode.Contains("motion")){
                double swap=mode.Contains("flip")?-1:1;
                center=i==0?view.Point(swap*(large?1.46:.77),large?.58:.15,large?2.49:1.51):
                    view.Point(-swap*.61,.085,1.08);
            }
            if(mode.Contains("room") && i==1)
                center=view.Point(mode.Contains("flip")?.99:-.99,.23,1.51);
            if(mode.Contains("hover") || mode.Contains("angle")){
                if(i==1)break;
                center=view.Point(mode.Contains("hover-side")?.25:0,mode.Contains("angle")?.29:0,large?2.1:.88);
            }
            if(mode.Contains("distant")){
                var z=mode.Contains("long")?50:mode.Contains("mid")?19:7;
                center=view.Point(sign*(large?1.05:.39),z*.145,z);
                dir=mode.Contains("side")?view.Right:mode.Contains("back")?view.Out:-view.Out;
            }
            if(mode.Contains("bay")){
                center=i==0?view.Point(.1,-.04,1.34):view.Point(-1.6,.02,1.55);
                if(i==0)dir=-view.Out;
            }
            if(mode.Contains("faceview") && i==0){
                dir=-view.Out;
                center=view.Point(0,0,large?2.36:1.04);
            }
            if(mode.Contains("orbit")){
                center=view.Point(i==0?5:0,38,4);
                dir=i==0?-view.Right:view.Out;
            }
            var right=Vector3D.Cross(dir,view.Up);
            if(mode.Contains("far"))center=view.Point(sign*1.15,10,26);
            var upright=view.Up;
            if(mode.Contains("tilt") && i==1){
                center+=view.Up*.36;
                dir=dir*Math.Cos(.74)-upright*Math.Sin(.74);
                upright=Vector3D.Cross(right,dir);
            }
            if(mode.Contains("roof") || mode.Contains("belly")){
                if(i==1)break;
                dir=mode.Contains("roof")?-view.Up:view.Up;
                upright=view.Out;
                right=Vector3D.Cross(dir,upright);
                center=view.Point(0,0,2.4);
            }
            grid.SetPosition(center-(right+upright-dir)*.125);
            grid.SetRotation((Vector3)dir,(Vector3)upright);
            grid.SetBuildProgress(grid.AddBlock(Vector3I.Zero,IntegerOrientation.Identity,host.Get<DefaultPrefabsPostProcessor>().GetDefaultPrefabFor(composites[new Guid(ids[mode.Contains("pair")?(i==0?2:0):mode.Contains("link")&&i==1?(mode.Contains("orbit")?3:1):(large?2:0)+i])])),1);
            // The orbit obstacle occupies the battery cell. It only supplies
            // collision geometry and has no powered receiver in this fixture.
            if(mode.Contains("power") && !mode.Contains("bare") && !(i==1 && mode.Contains("orbit"))){
                var battery=new Vector3I(0,i==0 && large?4:2,i==0 && large?1:0);
                if(mode.Contains("under"))battery=new Vector3I(0,i==0 && large?-4:-2,0);
                grid.SetBuildProgress(grid.AddBlock(battery,IntegerOrientation.Identity,host.Get<DefaultPrefabsPostProcessor>().GetDefaultPrefabFor(composites[new Guid("03aa68ed-c169-45e6-ae4b-3c0af3665f89")])),1);
            }
            fixtures.Add(grid.BuildOne());
        }
        if(mode.Contains("blue"))
            foreach(var p in Ports(host).Where(p=>p.Reel && fixtures.Contains(p.Conveyor.Block.Grid.Entity)))
                p.Conveyor.Block.Color=new ColorHSV(.60f,.87f,.9f,1f);
        showcase.Clear();
        if(mode.Contains("link"))
            foreach(var e in fixtures)showcase.Add(Ports(host).Single(p=>p.Conveyor.Block.Grid.Entity==e).Position);
        if(mode.Contains("deckcheck") && deckRig==null){
            var deck=new GridBuilder(host);
            deck.SetMotionType(BodyArgs.Motion.Static);
            deck.SetRotation((Vector3)(-view.Out),(Vector3)view.Up);
            deck.SetPosition(view.Point(0,26.6,5));
            for(int i=-14;i<=14;i++)for(int j=-2;j<=2;j++)for(int y=0;y<=(i==0?1:0);y++)
                deck.SetBuildProgress(deck.AddBlock(new Vector3I(i*2,y*2,j*2),IntegerOrientation.Identity,host.Get<DefaultPrefabsPostProcessor>().GetDefaultPrefabFor(composites[new Guid("580afeb0-9a1d-4a80-b2d0-35daa096d79f")])),1);
            deckRig=deck.BuildOne();
        }
        if(mode.Contains("floor") && floorRig==null)
        {
            var deck=new GridBuilder(host);
            deck.SetMotionType(BodyArgs.Motion.Static);
            deck.SetRotation((Vector3)(-view.Out),(Vector3)view.Up);
            deck.SetPosition(view.Point(-.58,-.881,.588));
            for(int j=0;j<2;j++)for(int i=0;i<2;i++)
                deck.SetBuildProgress(deck.AddBlock(new Vector3I(i*2,0,j*2),IntegerOrientation.Identity,host.Get<DefaultPrefabsPostProcessor>().GetDefaultPrefabFor(composites[new Guid("580afeb0-9a1d-4a80-b2d0-35daa096d79f")])),1);
            floorRig=deck.BuildOne();
        }
        if(mode.Contains("shadow") && shadeRig==null)
        {
            var shade=new GridBuilder(host);
            shade.SetMotionType(BodyArgs.Motion.Static);
            shade.SetRotation((Vector3)(-view.Out),(Vector3)view.Up);
            shade.SetPosition(view.Point(.60,-1.12,8.5));
            for(int i=-1;i<=1;i++)for(int j=-1;j<=1;j++)
                shade.SetBuildProgress(shade.AddBlock(new Vector3I(i*6,j*6,0),IntegerOrientation.Identity,host.Get<DefaultPrefabsPostProcessor>().GetDefaultPrefabFor(composites[new Guid(ids[3])])),1);
            shadeRig=shade.BuildOne();
        }
        Log("View "+mode);
    }
    private Entity? deckRig,floorRig,shadeRig;
    private int benchTime;
    private readonly List<Entity> bench=[];
    private void BuildBench(Session host)
    {
        const string junction="580afeb0-9a1d-4a80-b2d0-35daa096d79f";
        void Rig(params (string id,Vector3I offset)[] parts)
        {
            var grid=new GridBuilder(host);
            var view=Frame.At(camera,1);
            grid.SetMotionType(BodyArgs.Motion.Static);
            grid.SetPosition(bench.Count switch {
                12=>view.Point(15,88,35), 13=>view.Point(20,88,160),
                _=>view.Point(10+(bench.Count%3)*5,78+(bench.Count/3)*5,12)});
            grid.SetRotation((Vector3)(-view.Out),(Vector3)view.Up);
            foreach(var part in parts)
                grid.SetBuildProgress(grid.AddBlock(part.offset,IntegerOrientation.Identity,host.Get<DefaultPrefabsPostProcessor>().GetDefaultPrefabFor(composites[new Guid(part.id)])),1);
            int y=bench.Count is 0 or 2 or 5 or 8?4:2;
            grid.SetBuildProgress(grid.AddBlock(new Vector3I(y==4?-2:0,y,y==4?1:bench.Count is 3 or 6?-2:0),IntegerOrientation.Identity,host.Get<DefaultPrefabsPostProcessor>().GetDefaultPrefabFor(composites[new Guid("03aa68ed-c169-45e6-ae4b-3c0af3665f89")])),1);
            bench.Add(grid.BuildOne());
        }
        Rig((ids[2],default),(junction,new(4,0,1)),("cc4a9c59-2f2d-44fe-a607-c20c2645fd7b",new(0,0,7)));
        Rig((ids[0],default),(junction,new(0,0,2)));
        Rig(("331908ae-5a66-4479-a790-1ef5c19316ef",default));
        Rig((junction,default),("b37eaf8a-c225-48e0-bdc6-5ac959ad179b",new(0,0,2)),(ids[0],new(0,0,-2)));
        Rig((ids[1],default));
        Rig((ids[3],default));
        Rig(("795d9455-901a-4065-a212-f17791b6f3f3",default),(ids[0],new(0,0,-2)));
        Rig((ids[0],default));
        Rig((ids[2],default));
        Rig((ids[1],default),(junction,new(0,0,2)));
        Rig((ids[0],default),(junction,new(0,0,2)));
        Rig((junction,default),(ids[0],new(0,0,-2)));
        Rig((ids[1],default));
        Rig((ids[1],default));
    }
    private void VerifyBench(Session host)
    {
        int total=0;
        var sources=Ports(host).Where(p=>p.Reel && bench.IndexOf(p.Conveyor.Block.Grid.Entity) is 7 or 8).ToArray();
        foreach(var c in host.GetEntitiesOfType<CubeBlockComponent>().Select(x=>x.Get<CubeBlockComponent>()).Where(c=>c.Grid!=null && bench.Contains(c.Grid.Entity)))
            Log($"Electrical bench {bench.IndexOf(c.Grid.Entity)} {c.Definition.Guid.ToString()[..4]} bounds={c.AABB} powered={c.Entity.TryGet<PowerableBlockComponent>()?.Supplied} stats={c.Grid.Entity.TryGet<Keen.Game2.Simulation.WorldObjects.CubeGrids.ResourceDistribution.Resources.ResourceDistributorComponent>()?.TryGetResourceStats(StringId.Get("ResourceElectricity"))}");
        if(sources.Length!=2)throw new Exception("Test sources missing");
        for(int i=0;i<7;i++)
        {
            var blocks=host.GetEntitiesOfType<ConveyorComponent>().Where(e=>e.Get<ConveyorComponent>().Block.Grid.Entity==bench[i]).ToArray();
            int groups=blocks.Select(e=>e.Get<ConveyorComponent>().ConveyorSystem.TryGetGroup(e.DEntity)).Distinct().Count();
            Log($"Bench {i} blocks={blocks.Length} groups={groups}");
            if(groups!=1 || blocks.Length!=new[]{3,2,1,3,1,1,2}[i]){Log("Incorrect fixture "+i);continue;}
            foreach(var e in blocks)
            {
                var ports=Port.Faces(e).Where(p=>p.Small).ToList();
                if(Port.From(e) is {Reel:false} socket)
                {
                    if(socket.Small)ports.Add(socket);
                    else Log("Large ring rejected "+new Bridge(sources[0],socket).Refusal(25));
                }
                foreach(var test in ports)
                {
                    if(test.Face!=null)
                    {
                        var t=test.Conveyor.Data.Get<RelativeTransform>()*test.Face.Transform.Transform;
                        if(test.Conveyor.Block.Grid.GetBlock(Vector3I.Round(t.Position*4+t.Orientation.GetForward()*.5f))!=null)continue;
                    }
                    foreach(var reel in sources)
                    {
                        networkCases.Enqueue((reel.Position,test.Position,test.Face?.Name,reel.Capacity));
                        var link=new Bridge(reel,test);
                        Log($"Bench {i} {reel.Capacity}m target={test.Face?.Name??"ring"}");
                        if(!link.Attach(reel.Capacity))throw new Exception("Attach "+link.Refusal(reel.Capacity));
                        try{TestCargo(host,link);}
                        finally{link.Release();}
                        if(!reel.Free || !test.Free || link.Linked)throw new Exception("Unlink failed");
                        foreach(var inv in ConveyorSystemComponent.IterateReachableInventories(reel.Node,reel.System,null))
                            if(test.System.IsInventoryRegistered(inv))throw new Exception("Stale inventory route");
                        total++;
                    }
                }
            }
        }
        foreach(var reel in sources)
        {
            var receiver=Ports(host).Single(p=>bench.IndexOf(p.Conveyor.Block.Grid.Entity)==(reel.Capacity==25?12:13));
            var link=new Bridge(reel,receiver);
            Log($"Range check {reel.Capacity}m span={link.Span:F3}");
            if(Math.Abs(link.Span-(reel.Capacity-2))>.6 || link.Refusal(reel.Capacity-3)==null || !link.Attach(reel.Capacity))
                throw new Exception("Long link range");
            try{ TestCargo(host,link); } finally{ link.Release(); }
            networkCases.Enqueue((reel.Position,receiver.Position,null,reel.Capacity));
            total++;
        }
        Log($"Bench complete round trips={total}");
    }
    private readonly Queue<(Vector3D from,Vector3D to,string? name,int capacity)> networkCases=[];
    private Line? benchLine;
    private int networkPass,networkFrames;
    private void VerifyClient(Session world)
    {
        if(benchTime<180 || networkCases.Count==0 && benchLine==null)return;
        var old=current;
        try
        {
            if(benchLine!=null)
            {
                current=benchLine;
                if(++networkFrames>120)throw new Exception("Stalled handshake");
                if(releasing)
                {
                    ReleaseSide(ref display);
                    return;
                }
                if(hose.Phase==HosePhase.Connected)
                {
                    if(display?.Linked!=true || simulation?.Linked!=true ||
                        !simulation.Reaches(simulation.A,simulation.B) || !simulation.Reaches(simulation.B,simulation.A))
                        throw new Exception($"Route missing client={display?.Linked} server={simulation?.Linked}");
                    if(networkPass==0)Log($"Client inventory counts local={display.A.System.IterateAllInventories().Count()} remote={display.B.System.IterateAllInventories().Count()}");
                    networkPass++;
                    Drop("QA release");
                    return;
                }
                if(hose.Phase!=HosePhase.Stowed)return;
                lines.Remove(benchLine);
                benchLine=null;
                if(networkCases.Count==0){Log($"Client/server round trips={networkPass}");return;}
            }
            var item=networkCases.Dequeue();
            var a=Ports(world).Single(p=>p.Reel && (p.Position-item.from).Length()<.1);
            var b=item.name==null ? Ports(world).Single(p=>!p.Reel && (p.Position-item.to).Length()<.1) :
                FindSurface(world,item.to,item.name)??throw new Exception("Surface missing "+item.name);
            if(b.Face!=null && Port.Surface(b.Entity,b.Face)!=b)throw new Exception("Hover resolution failed");
            var f=Frame.Socket(a);
            lines.Add(current=benchLine=new Line{held=a,nozzle=f with {Origin=f.Cradle}});
            networkFrames=0;
            hose.Select(a.Capacity);
            hose.Grab();
            Connect(b);
            if(display==null)throw new Exception("Client link failed "+item.name);
        }
        catch(Exception ex)
        {
            Log("Client case failed "+ex);
            networkCases.Clear();benchLine=null;
        }
        finally{current=old;}
    }
    private bool soak;
    private long nextSample;
    private int frames;
    private void Sample()
    {
        frames++;
        if(Environment.TickCount64<nextSample)return;
        nextSample=Environment.TickCount64+60000;
        int connected=trial.Count(l=>l.simulation?.Linked==true && l.display?.Linked==true && l.deployed!=null);
        int routes=trial.Count(l=>l.simulation is {} p && p.Reaches(p.A,p.B) && p.Reaches(p.B,p.A));
        Log($"Endurance frames={frames} links={connected} routes={routes} managed={GC.GetTotalMemory(false)}");
    }
    private readonly List<Line> trial=[];
    private void VisualTrial()
    {
        if(step==99 && stressFrame>165 && removedReceiver is {} stale)
        {
            removedReceiver=null;
            cached.Add(stale);
            Scan();
            Log("Removed receiver evicted "+!cached.Contains(stale));
        }
        if(step!=99 || stressFrame<100 || stressFrame>122 || trial.Count!=0)return;
        var ports=stations.Select(pos=>cached.MinBy(p=>(p.Position-pos).Length())!).ToArray();
        if(ports.Any(p=>p==null) || ports.Distinct().Count()!=40 ||
            ports.Where((p,i)=>(p.Position-stations[i]).Length()>1 || !p.Free).Any()) return;
        for(int i=0;i<40;i+=2)
        {
            var receiver=soak && i%8>=4?Port.Faces(ports[i+1].Entity).Single(p=>p.Small):ports[i+1];
            var pair=ClientBridge(ports[i],receiver);
            if(!pair.Attach(pair.A.Capacity))continue;
            var line=new Line{display=pair,sourcePivot=pair.A.Position,targetPivot=pair.B.Position,visible=true};
            if(soak)line.indexAngle=Math.PI/4;
            line.hose.Select(pair.A.Capacity);line.hose.Grab();line.hose.RequestLink();
            lines.Add(line);
            trial.Add(line);
        }
        Log("Client attached "+trial.Count);
    }
    private void Stress(Session host)
    {
        if(++stressFrame==1)
        {
            soak=File.Exists(Path.Combine(Root,"Endurance"));
            var frame=Frame.At(camera,1);
            for(int i=0;i<40;i++)
            {
                var point=frame.Point((i/2%5-2)*6+(i%2)*2.65,33+(i/10)*4,9);
                stations.Add(point);
                var grid=new GridBuilder(host);
                grid.SetMotionType(BodyArgs.Motion.Static);
                grid.SetPosition(point);
                grid.SetRotation((Vector3)(-frame.Out),(Vector3)frame.Up);
                grid.SetDebugName("Hose load test "+i);
                bool big=i%4==2;
                grid.SetBuildProgress(grid.AddBlock(Vector3I.Zero,IntegerOrientation.Identity,host.Get<DefaultPrefabsPostProcessor>().GetDefaultPrefabFor(composites[new Guid(ids[big?2:i%2])])),1);
                grid.SetBuildProgress(grid.AddBlock(new Vector3I(0,big?4:2,big?1:0),IntegerOrientation.Identity,host.Get<DefaultPrefabsPostProcessor>().GetDefaultPrefabFor(composites[new Guid("03aa68ed-c169-45e6-ae4b-3c0af3665f89")])),1);
                grid.BuildOne();
            }
            Log("Stress spawned 40 grids");
        }
        if(stressFrame==60)
        {
            var all=Ports(host).ToArray();
            var ports=stations.Select(pos=>all.MinBy(p=>(p.Position-pos).Length())!).ToArray();
            if(ports.Distinct().Count()!=40 || ports.Where((p,i)=>(p.Position-stations[i]).Length()>1).Any())
                throw new Exception("Test grid missing");
            var pairs=Enumerable.Range(0,20).Select(i=>new Bridge(ports[i*2],ports[i*2+1])).ToList();
            var plate=host.Get<ItemDefinitionPostProcessor>().AllItems.First(i=>i.Guid==new Guid("292eba9e-e5f8-4951-8038-e476a677b584"));
            foreach(var pair in pairs)pair.A.System.IterateAllInventories().Single().AddItemByDef(plate,null,1);
            for(int round=0;round<50;round++)
            {
                foreach(var pair in pairs)
                    if(!pair.Attach(pair.A.Capacity))throw new Exception("Link failed in round "+round+" "+pair.Refusal(pair.A.Capacity));
                foreach(var pair in pairs)
                {
                    if(!pair.Linked) throw new Exception("Lost concurrent route");
                    var a=pair.A.System.IterateAllInventories().First();
                    var b=pair.B.System.IterateAllInventories().First();
                    foreach(var (from,to) in new[]{(a,b),(b,a)})
                    {
                        foreach(var inv in ConveyorSystemComponent.IterateReachableInventories(from,plate))
                            if(inv==to){from.TransferByDef(inv,plate,null,1,false);break;}
                        if(from.CountItem(plate)!=0 || to.CountItem(plate)!=1)throw new Exception("Inventory mismatch "+round);
                    }
                }
                foreach(var pair in pairs)
                {
                    pair.Release();
                    if(!pair.A.Free || !pair.B.Free)throw new Exception("Leaked route");
                }
            }
            Log("Stress passed: 20 concurrent server pairs, 1000 link cycles, 2000 transfers with counts verified");
            foreach(var pair in pairs)pair.A.System.IterateAllInventories().Single().RemoveItemByDef(plate,1);
            foreach(var line in lines)
                if(line.simulation is {} link)link.A.Socket.RequestDisconnect();
        }
        if(stressFrame==75)
        {
            Log("Terminal disconnect remaining "+lines.Count(l=>l.simulation!=null));
            foreach(var reel in Ports(host).Where(p=>p.Reel && (p.Position-camera.Position).Length()<5))
                reel.Socket.RequestConnect();
        }
        if(stressFrame==145)
        {
            Log("Rendered link count "+trial.Count(l=>l.display?.Linked==true && l.simulation?.Linked==true && l.deployed!=null));
            if(soak){
                if(File.Exists(Path.Combine(Root,"SaveGate")) && trial.Count==20){
                    manual.Add(trial[0].display!.A.Socket);
                    var focus=current;
                    foreach(var drop in trial.TakeLast(2)){
                        current=drop;
                        DetachEnd("QA drop before save");
                    }
                    current=focus;
                }
                return;
            }
            if(trial.Count==20 && trial[0].simulation is {} link)
            {
                try
                {
                    var names=host.SessionComponents!.TryGet<EntityNameSessionComponent>()!;
                    for(int iteration=0;iteration<100;iteration++)
                    {
                        var ob=new EntityNameSessionComponentObjectBuilder();
                        SaveLines((_,_)=>{},names,ob);
                        var copy=Decode(ob);
                        foreach(var hoseLine in trial)
                        {
                            var route=hoseLine.simulation!;
                            if(!copy.Any(entry=>entry.Source==route.A.Socket.Entity && entry.Target==route.B.Socket.Entity &&
                                entry.Length==hoseLine.hose.Length && entry.Address==Address(route.A)+";"+Address(route.B)))
                                throw new Exception("Save data mismatch");
                        }
                    }
                    Log("100 in-memory save record round trips verified with 20 pairs");
                }catch(Exception e){Log("Persistence QA "+e);}
                var panelSocket=link.A.Socket;
                Avalonia.Threading.Dispatcher.UIThread.Post(()=>
                {
                    try {
                        var config=(TerminalScreenConfiguration)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(TerminalScreenConfiguration));
                        var inspector=new TerminalInspectorViewModel(null!,config,new(),null!);
                        var control=Populate(inspector,panelSocket);
                        control.Status();
                        Log("Native terminal inspector created all six controls");
                    }catch(Exception e){Log("Panel QA "+e);}
                });
                removedReceiver=trial[0].display!.B;
                var block=link.B.Socket.Entity.Get<CubeBlockComponent>();
                block.Grid.RemoveBlock(block);
                Log("Removed QA receiver");
            }
        }
        if(stressFrame==171 && trial.Count==20 && trial[1].simulation is {} off)
        {
            Log("Before power switch remaining "+trial.Count(l=>l.simulation!=null));
            off.A.Socket.Entity.Get<PowerableBlockComponent>().Enabled=false;
        }
        if(stressFrame==195)
        {
            Log("Links after removal and power off "+trial.Count(l=>l.simulation!=null));
            foreach(var l in trial)l.simulation?.A.Socket.RequestDisconnect();
        }
        if(stressFrame==265)Log("After simultaneous rewind "+trial.Count(l=>l.display!=null || l.simulation!=null || l.deployed!=null));
        if(stressFrame==100)Log("Terminal reconnected "+lines.Count(l=>l.simulation?.Linked==true));
    }
    private void SpawnSmoke(Session host)
    {
        if(File.Exists(Path.Combine(Root,"VerifyGate")) && ++gateTicks%120==0 && camera.Position.Length()>1){
            var links=lines.Where(l=>l.display?.Linked==true && l.simulation?.Linked==true).ToArray();
            Log($"Gate restored={links.Length} small={links.Count(l=>l.hose.Length==25)} large={links.Count(l=>l.hose.Length==150)} visible={links.Count(l=>l.deployed!=null)} manual={links.Count(l=>manual.Contains(l.display!.A.Socket))} routes={links.Count(l=>l.simulation!.Reaches(l.simulation.A,l.simulation.B) && l.simulation.Reaches(l.simulation.B,l.simulation.A))} loose={lines.Count(l=>l.hose.Phase==HosePhase.Dropped || l.hose.Phase==HosePhase.Carrying)} faces={links.Count(l=>l.display!.B.Face!=null)} roll={links.Count(l=>Math.Abs(l.indexAngle-Math.PI/4)<.001)}");
            if(links.Length>0 && !gateTested){
                gateTested=true;
                foreach(var line in links)TestCargo(host,line.simulation!,true);
                Log($"Gate transfer passed {links.Length*2}");
            }
        }
        if(step==96)
        {
            // The game can convert an unanchored platform into a dynamic
            // grid. Hold the test stand fixed while the impactor stays free.
            if(deckRig!=null && host.Entities.Contains(deckRig))
                deckRig.TryGet<Keen.Game2.Simulation.WorldObjects.CubeGrids.Physicss.GridPhysicsComponent>()?.SetGridMotion(true);
            if(floorRig!=null && host.Entities.Contains(floorRig))
                floorRig.TryGet<Keen.Game2.Simulation.WorldObjects.CubeGrids.Physicss.GridPhysicsComponent>()?.SetGridMotion(true);
            foreach(var e in fixtures)
                if(host.Entities.Contains(e))e.TryGet<Keen.Game2.Simulation.WorldObjects.CubeGrids.Physicss.GridPhysicsComponent>()?.SetGridMotion(true);
            if(benchTime%5==0)try{if(benchTime%15==0)UpdateComparison(host);PowerQA(host);}catch(IOException){}catch(Exception ex){Log("View "+ex);}
            if(benchTime is 1 or 2 or 25 or 50 or 85 or 115 or 360)
            {
                var layout=host.GetEntitiesOfType<ConveyorComponent>().Select(e=>e.Get<ConveyorComponent>()).Where(c=>c.Block.Grid!=null).ToArray();
                if(benchTime is 1 or 25)
                    foreach(var c in layout.Where(c=>c.Entity.TryGet<Keen.Game2.Simulation.WorldObjects.CubeBlocks.MechanicalBlocks.ConnectorComponent>()!=null && (c.Entity.Data.GetWorldTransform().Position-camera.Position).Length()>64))
                        Log($"Grid check id={c.Block.Definition.Guid.ToString()[..4]} grid={bench.IndexOf(c.Block.Grid.Entity)} pos={c.Entity.Data.GetWorldTransform().Position} block={c.Block.AABB}");
                Log($"Bench frame {benchTime} "+string.Join(" ",bench.Select((g,i)=>i+"="+string.Join(",",layout.Where(c=>c.Block.Grid.Entity==g).Select(c=>c.Block.Definition.Guid.ToString()[..4])))));
            }
            if(++benchTime==120)try{VerifyBench(host);}catch(Exception ex){Log("Bench verify "+ex);}
            return;
        }
        if(step==97)
        {
            if(++benchTime==40)try{VerifyBench(host);}catch(Exception ex){Log("Bench verify "+ex);}
            return;
        }
        if(step==98){try{if(++hostChecks==42)VerifyCopies(host);if(hostChecks==88)LinkCopies(host);if(hostChecks==125)MoveReceivers(host);if(hostChecks==165)VerifyMerge(host);}catch(Exception e){Log("QA copy "+e);}return;}
        if(step==99 && soak && stressFrame>=145){
            if(++stressFrame==210 && File.Exists(Path.Combine(Root,"SaveGate"))){
                Log($"Gate saving linked={trial.Count(l=>l.simulation?.Linked==true)} loose={trial.Count(l=>l.hose.Phase==HosePhase.Dropped)} faces={trial.Count(l=>l.display?.B.Face!=null)}");
                _=SaveTest();
            }
            Sample();return;
        }
        if(step==99){if(stressFrame<265)try {Stress(host);}catch(Exception e){Log("Stress failed "+e);stressFrame=266;}return;}
        if(saveRequested){saveRequested=false;_=SaveTest();}
        if(++hostChecks%600==1)Log($"Host camera={camera.Position} root={Root} marker={File.Exists(Path.Combine(Root,"TestWorldReady"))}");
        if(step>=1 && step<=13 && step>paintStep)
        {
            paintStep=step;
            if(step==7 || step==13)
            {
                foreach(var block in painted) block.Color=step==7 ? new ColorHSV(.6f,.87f,.9f,1f) : null;
                Log($"Smoke: painted {painted.Count}, reset={step==13}");
            }
        }
        if(step==-2){
            if(lines.Any(l=>l.hose.Phase!=HosePhase.Stowed)) return;
            foreach(var p in Ports(host).Where(p=>p.Reel && (p.Position-camera.Position).Length()<5))painted.Add(p.Socket.Entity.Get<CubeBlockComponent>());
            lengths.Clear();step=1;return;
        }
        if (step!=0 || camera.Position.Length()<1 || ++countdown%36!=0 || !File.Exists(Path.Combine(Root,"TestWorldReady"))) return;
        if(File.Exists(Path.Combine(Root,"Compare")))
        {
            step=96;
            try
            {
                BuildBench(host);
                UpdateComparison(host);
                Log("Comparison placed");
            }catch(Exception e){Log("Comparison placement "+e);}
            return;
        }
        if(File.Exists(Path.Combine(Root,"Ux")))
        {
            foreach(var l in lines)l.simulation?.A.Socket.RequestDisconnect();
            foreach(var port in Ports(host).Where(p=>(p.Position-camera.Position).Length()<6))
                if(port.Socket.Entity.TryGet<PowerableBlockComponent>() is {} power)
                {
                    power.Enabled=false;
                    Log($"QA disabled reel={port.Reel} enabled={power.Enabled} free={port.Free}");
                }
            try{BuildBench(host);}catch(Exception ex){Log("Bench create "+ex);}
            step=97;
            return;
        }
        if(File.Exists(Path.Combine(Root,"Integration"))){step=98;hostChecks=0;try{Integration(host);}catch(Exception e){Log("QA integration "+e);}return;}
        if(File.Exists(Path.Combine(Root,"StressTest"))){step=99;return;}
        if(lines.Any(l=>l.simulation!=null)){
            foreach(var l in lines)l.simulation?.A.Socket.RequestDisconnect();
            step=-2;return;
        }
        roundTrip=File.Exists(Path.Combine(Root,"MultiTest"));
        step=-1;
        Log("Smoke: starting grid test");
        try
        {
            var tile=new BlockKindToolbarTile { BlockKind=hoseKind! };
            var groups=host.Get<SizeGroupDefinitionPostProcessor>()!;
            foreach(var item in tile.GetAllBlocks())
            {
                tile.LastSelectedBlock=item;
                bool ok=tile.TryResolveCurrent(groups,null,out int group,out var blocks,out int index);
                Log($"Toolbar: {ok} group={group} selected={blocks?[index]?.Guid} expected={item.Guid}");
            }
        }
        catch(Exception ex){Log("Toolbar: "+ex);}
        var eye=Frame.At(camera,1);
        if(Ports(host).Count(p=>(p.Position-camera.Position).Length()<5)==4) {step=1;return;}
        for(int i=0;i<4;i++)
        {
            var grid=new GridBuilder(host);
            grid.SetMotionType(BodyArgs.Motion.Static);
            grid.SetPosition(eye.Point(new double[]{.53,1.52,-.65,-2.31}[i],-.125,3.15));
            grid.SetRotation((Vector3)(-eye.Out),(Vector3)eye.Up);
            grid.SetDebugName("Sentry test "+i);
            grid.SetBuildProgress(grid.AddBlock(Vector3I.Zero,IntegerOrientation.Identity,host.Get<DefaultPrefabsPostProcessor>().GetDefaultPrefabFor(composites[new Guid(ids[i])])),1);
            grid.BuildOne();
            if(i%2==0){
                var block=Ports(host).Where(p=>p.Reel).MinBy(p=>(p.Position-eye.Point(new double[]{.53,1.52,-.65,-2.31}[i],0,3.15)).Length());
                if (block?.Socket.Entity.TryGet<CubeBlockComponent>() is {} b && (block.Position-eye.Origin).Length()<5) painted.Add(b);
            }
            Log("Smoke: placed "+ids[i]);
        }
        step=1;
    }

    private BlockKindToolbarTile? probeTile;
    private ToolbarSelection savedSelection;
    private ToolbarTile? prior;
    private bool Exercise(Session local,out Vector3D point,out string action)
    {
        point=default;action="";
        if(step<1 || step>17 || ++countdown%(step>13?210:36)!=0) return false;
        int n=step++;
        var ports=Ports(local).Where(p=>(p.Position-camera.Position).Length()<5).ToArray();
        Log($"Smoke: step {n}, {ports.Length} sockets, {hose.Phase}, simulation={simulation?.Linked} client={display?.Linked} length={hose.Length}");
        if(n==1 || n==8 || n==13)
            foreach(var p in ports) Log($"  reel={p.Reel} size={Frame.Socket(p).Size} color={p.Socket.Entity.TryGet<CubeBlockComponent>()?.Color} node={p.Node} free={p.Free} offset={p.Position-camera.Position}");
        if(n>=13)
        {
            var bar=local.Get<PlayerToolbarStateSessionComponent>();
            if(n==13 && bar.Tiles[0][8] is null or EmptyToolbarTile)
            {
                savedSelection=bar.Selection;
                prior=bar.Tiles[0][8];
                probeTile=new BlockKindToolbarTile { BlockKind=hoseKind! };
                var sizes=BlockEquipHelper.GetEquippableSizeGroups(probeTile,local.Get<SizeGroupDefinitionPostProcessor>(),0,local.Get<ProgressionSessionComponent>(),local.Get<ClientPlayersSessionComponent>(),true);
                Log("Equip groups: "+string.Join(",",sizes.Select(s=>s.Item1)));
                bar.Tiles[0][8]=probeTile;
                bar.Selection=new ToolbarSelection(0,8);
            }
            else if(n==17 && probeTile!=null)
            {
                bar.Selection=savedSelection;
                if(bar.Tiles[0][8]==probeTile) bar.Tiles[0][8]=prior;
                Log("Toolbar restored");
            }
            else if(probeTile!=null)
            {
                var placer=local.GetEntitiesOfType<BlockPlacerEntityComponent>().FirstOrDefault()?.TryGet<BlockPlacerEntityComponent>();
                Log($"Block placer present={placer!=null} selection={bar.Selection.TileIndex}");
                if(placer!=null && n<=15)
                {
                    var cycle=typeof(BlockPlacerEntityComponent).GetMethod("CycleSizeGroup",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic)!;
                    Log($"Game size cycle={cycle.Invoke(placer,[probeTile,1])}, block={probeTile.LastSelectedBlock?.Guid}");
                }
            }
            return false;
        }
        if(ports.Length<4) return false;
        var a=ports.First(p=>p.Reel && Frame.Socket(p).Size==(n<=6?.5:1.5));
        var b=ports.First(p=>!p.Reel && a.Socket.IsAllowedCounterpart(p.Socket));
        if(roundTrip && n==6) return false;
        if(roundTrip && n==12) {
            Log("Live linked pairs "+lines.Count(l=>l.simulation?.Linked==true && l.display?.Linked==true));
            saveRequested=true; step=18; return false;
        }
        var focus=lines.Find(l=>l.Busy(a.Socket.Entity))??lines.Find(l=>l.hose.Phase==HosePhase.Stowed);
        if(focus==null) lines.Add(focus=new());
        current=focus;
        var face=Frame.Socket(a);
        (point,action)=((n-1)%6) switch {
            0=>(face.Cradle,"Length"),
            1=>(face.Cradle,"F"),
            2=>(camera.Position+face.Up,"F"),
            3=>(nozzle.Origin,"F"),
            4=>(b.Position,"F"),
            _=>(face.Button,"F")
        };
        return true;
    }
}
#endif






