using Keen.Game2.Simulation.WorldObjects.CubeBlocks.Models;
using Keen.Game2.Client.WorldObjects.CubeBlocks.MechanicalBlocks;
using Keen.Game2.Simulation;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.VRage.Render.Contracts;
using Keen.VRage.Render.Data;
using Keen.VRage.Game.Client.Render;
using Keen.VRage.Core.Model;
using Keen.VRage.Core.Game.Components;
using Keen.VRage.Library.Reflection.DependencyInjections;
using Keen.Game2.Client.WorldObjects.CubeBlocks.Render;
using Keen.VRage.Physics;
using Keen.VRage.Physics.Queries;
using Keen.VRage.Core.Game.GameSystems.Queries;
using Keen.VRage.Library.Memory;
using Keen.VRage.Audio;
using Keen.VRage.Audio.Components;
using Keen.VRage.Core.Game.GameSystems.Audio;
using System.Reflection;
using Keen.Game2.Client.GameSystems.PlayerControl;
using Keen.Game2.Simulation.WorldObjects.Characters;
using Keen.VRage.Core.Game.GameSystems.Gravity;
using Keen.Game2.Simulation.GameSystems.RangedAffectGenerators.Gravity;
using Keen.Game2.Simulation.GameSystems.RangedAffectGenerators;
using Keen.VRage.Core.Input;
using Keen.Game2.Client.GameSystems.CameraSystems;
using Keen.Game2.Client.GameSystems.UI3D;
using Keen.Game2.Game.SessionComponents;
using Keen.Game2.Simulation.RuntimeSystems.CoreScenes;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks.MechanicalBlocks;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks.ResourceDistribution.Conveyors;
using Keen.Game2.Simulation.WorldObjects.CubeGrids.ResourceDistribution.Conveyors;
using Keen.VRage.Core;
using Keen.VRage.Core.Game.Data;
using Keen.VRage.Core.Game.Systems;
using Keen.VRage.Core.Platform;
using Keen.VRage.Core.Plugins;
using Keen.VRage.DCS.Components;
using Keen.VRage.DCS.Scenes;
using Keen.VRage.Input;
using Keen.VRage.Input.EngineComponents;
using Keen.VRage.Library.Mathematics;
using Keen.VRage.Library.Utils;
using MonoMod.RuntimeDetour;

namespace SentryHose;

public sealed partial class HosePlugin : IPlugin, IDisposable
{
    private readonly List<Hook> hooks = [];
    private readonly object gate = new();
    private Session? client, server;
    // The scene hooks execute under gate. Only the focused line consumes input.
    private sealed class Line
    {
        internal Bridge? display;
        internal Bridge? simulation;
        internal CharacterComponent? wearer;
        internal bool backpackTransition;
        internal Vector3D transitionBody;
        internal Port? held;
        internal Hose hose = new();
        internal Reel reel = new();
        internal Frame nozzle,face;
        internal readonly Route route=new(),roller=new();
        internal readonly List<System.Numerics.Vector3> lastClear=[];
        internal bool showPayout;
        internal const int LockCompleteMs=Hose.LockCompleteMs;
        internal bool Locked => hose.Phase==HosePhase.Connected &&
            Environment.TickCount64-transitionStart>=LockCompleteMs;
        internal long obstructed;
        internal Vector3D lastOrigin;
        internal System.Numerics.Vector3 lead,tail;
        internal readonly List<System.Numerics.Vector3> returnPath=[];
        internal Vector3D motionStart;
        internal long motionTime;
        internal double motionDuration;
        internal bool resumeOnClient;

        internal bool resumeCarry;
        internal bool rewindAfterRelease;
        internal bool visible;
        internal Vector3D start;
        internal Vector3D end;
        internal Vector3D sourcePivot;
        internal Vector3D targetPivot;
        internal BlockRenderComponent? deployed;
        internal Frame transitionFrom;
        internal long transitionStart;
        internal long overstretched;
        internal Vector3D separation,velocity,spin,handSpin,cableOrigin;
        internal Frame lastGrip,indexFrom,indexFace;
        internal bool indexing,sleeping;
        internal Vector3D supportOffset,wallOffset;
        internal long cableTime,lastBump;
        internal int quiet;
        internal Vector3D restingGravity;
        internal System.Numerics.Vector3 freeBow;
        internal int group;
        internal readonly Cable cable=new();
        internal readonly Route eased=new();
        internal Route.Shoulder shoulder;
        internal System.Numerics.Vector3 packUp;
        internal readonly RestPose restingLine=new();
        internal HoseContacts? contacts;
        internal bool touching;
        internal Route Routed=>touching?contacts!.Shape:cableTime!=0 && eased.Length>0 && hose.Phase is HosePhase.Carrying or HosePhase.Dropped or HosePhase.Backpack ?eased:cable.Shape.Length>0?cable.Shape:route;
        internal long lastStep,nextProbe,handTime,nextDrape;
        internal double rewindElapsed;
        internal Vector3D handVelocity;
        internal double indexAngle,appliedTurn;
        internal float returnLength;
        internal bool unseating,fromCradle,fallAfterRelease;
        internal bool Busy(Entity e) => held?.Entity == e ||
            display?.Contains(e) == true || simulation?.Contains(e) == true;
    }
    private Line current = new();
    private readonly List<Line> lines = [];
    private ref Bridge? display => ref current.display;
    private ref Bridge? simulation => ref current.simulation;
    private ref Port? held => ref current.held;
    private ref Hose hose => ref current.hose;
    private ref Reel reel => ref current.reel;
    private ref Frame nozzle => ref current.nozzle;

    private ref Vector3D motionStart => ref current.motionStart;
    private ref long motionTime => ref current.motionTime;
    private ref double motionDuration => ref current.motionDuration;
    private ref bool resumeOnClient => ref current.resumeOnClient;

    private ref bool resumeCarry => ref current.resumeCarry;
    private ref bool rewindAfterRelease => ref current.rewindAfterRelease;
    private ref bool visible => ref current.visible;
    private ref Vector3D start => ref current.start;
    private ref Vector3D end => ref current.end;
    private ref Vector3D sourcePivot => ref current.sourcePivot;
    private ref Vector3D targetPivot => ref current.targetPivot;
    private ref BlockRenderComponent? deployed => ref current.deployed;
    private ref Frame transitionFrom => ref current.transitionFrom;
    private ref long transitionStart => ref current.transitionStart;

    private readonly record struct Field(GravityGeneratorComponent Source,WorldTransform Frame,double Radius,bool Spherical);
    private readonly List<Field> fields=[];
    private readonly List<GravityGeneratorComponent> generators=[];
    private Session? fieldWorld;
    private long nextFieldScan;
    private static readonly FieldInfo? activeArea=typeof(GeneratorBaseComponent).GetField("_effectArea",BindingFlags.Instance|BindingFlags.NonPublic);

    private void RefreshFields(Session world)
    {
        long now=Environment.TickCount64;
        if(world!=fieldWorld || now>=nextFieldScan){
            generators.Clear();
            fieldWorld=world;
            nextFieldScan=now+200;
            foreach(var entity in world.GetEntitiesOfType<GravityGeneratorComponent>())
                foreach(var field in entity.All<GravityGeneratorComponent>())generators.Add(field);
        }
        // Snapshot each moving volume once per tick, independent of reel count.
        fields.Clear();
        foreach(var field in generators){
            if(field.Entity?.CompositionData==null || activeArea?.GetValue(field)==null || field.AffectDistance<=0)continue;
            fields.Add(new(field,field.Entity.Data.GetWorldTransform(),field.AffectDistance,field.GravityShape==GravityShapeType.Spherical));
        }
    }

    private Vector3D GravityAt(Vector3D point)
    {
#if HOSE_SMOKE
        if(step==96 && shot.StartsWith("float"))return default;
        if(step==96 && shot.StartsWith("fall"))return -Frame.At(camera,1).Up*9.81;
        if(step==96 && shot.StartsWith("split") && (point-camera.Position).Length()<1.45)return default;
#endif
        Vector3D sum=default;
        foreach(var (field,frame,radius,spherical) in fields){
            var delta=point-frame.Position;
            if(spherical){
                if(Vector3D.Dot(delta,delta)>radius*radius)continue;
            }else{
                var local=WorldTransform.TransformInv(point,frame);
                if(Math.Max(Math.Abs(local.X),Math.Max(Math.Abs(local.Y),Math.Abs(local.Z)))>radius)continue;
            }
            // The game computes direction and falloff. Its single-generator
            // evaluation assumes membership in the trigger, checked above.
            var g=(Vector3D)field.GetGravityAtPoint(point).GravitySum;
            if(double.IsFinite(Vector3D.Dot(g,g)))sum+=g;
        }
        return sum;
    }
    private bool useDown, cancelDown;
    private volatile bool captureUse, carryingInput, captureBackpack;
    private long lastUse;
    // Vanilla UseConveyorAction, effect 9c36070a-6bad-40dc-9dc7-a8514e5e8657.
    internal static readonly HighlightProperties ConveyorGlow=new(new ColorSRGB {PackedValue=218169343},3);
    private (Entity Entity,string Section)? highlight,litSection;
    private IDisposable? sectionLease;
    private Reel? litEnd,selectedEnd;
    private void SyncGlow(Session? world)
    {
        if(litEnd!=selectedEnd){
            litEnd?.ClearGlow();
            litEnd=selectedEnd;
        }
        if(litEnd!=null && world!=null)litEnd.Glow(world.Get<RenderContracts>());
        if(litSection==highlight)return;
        sectionLease?.Dispose();
        sectionLease=null;litSection=null;
        if(highlight is {} target && target.Entity.TryGet<BlockRenderComponent>() is IHighlightable render){
            sectionLease=render.AddHighlight(ConveyorGlow,new MeshSectionId(StringId.Get(target.Section)));
            if(sectionLease!=null)litSection=target;
        }
    }


    private readonly Dictionary<ConnectorComponent,int> lengths = [];
    private static readonly FieldInfo? PhysicsField = typeof(ConnectorComponent)
        .GetField("_physics", BindingFlags.Instance | BindingFlags.NonPublic);
    private Port? source => held ?? display?.A;
    private string message = "";
    private long expires;
    private WorldTransform camera,renderCamera;
    private readonly HoseView view = new();

    private static void PreparePhysics()
    {
        const BindingFlags flags=BindingFlags.Instance|BindingFlags.Static|BindingFlags.Public|
            BindingFlags.NonPublic|BindingFlags.DeclaredOnly;
        try{
            foreach(var type in new[]{typeof(Route),typeof(Cable),typeof(Contact),typeof(HoseContacts),typeof(SweepCache),
                                      typeof(Bellows),typeof(Reel),typeof(Tube),typeof(Frame),typeof(HoseView),typeof(HosePlugin)}){
                foreach(var method in type.GetMethods(flags)){
                    if(type==typeof(HosePlugin) && method.Name is not (
                        nameof(UpdatePose) or nameof(RouteHose) or nameof(UpdateCable) or
                        nameof(IntegrateDrop) or nameof(DropStep) or nameof(AdvanceHead) or
                        nameof(SweepSphere) or nameof(WorldHit) or nameof(Bump) or
                        nameof(Crossings) or nameof(HeadContact) or
                        nameof(SyncMesh) or nameof(LeaveEnd) or nameof(BeginPickup)))continue;
                    if(!method.ContainsGenericParameters)
                        System.Runtime.CompilerServices.RuntimeHelpers.PrepareMethod(method.MethodHandle);
                }
            }
            // Hot solver loops opt into optimized compilation on first use
            // so tier changes cannot interrupt a landing. Warm their generic
            // math and delegate paths on this worker as well. These
            // use only private scratch state and an analytic ground plane.
            var guide=new Route{HeavyHead=true};
            var eased=new Route{HeavyHead=true};
            var cable=new Cable();
            var reel=new Hose();
            reel.Select(150);
            var x=System.Numerics.Vector3.UnitX;
            var up=System.Numerics.Vector3.UnitY;
            Route.Cast floor=static (a,b)=>b.Y>=-1 || a.Y<=b.Y?1:Math.Max(0,(-1-a.Y)/(b.Y-a.Y));
            for(int i=0;i<6;i++){
                var tip=x*(8+i*.02f);
                if(!guide.Solve(.6f*x,tip-.23f*x,tip,-up,default,.162f,150,1,
                    floor,p=>-up*9.81f,bow:-up,reel:reel,fall:1))continue;
                cable.Fit(guide,default,1f/60);
                cable.Step(1f/120);
                cable.DrawPath(guide,150,floor);
                eased.Ease(cable.Shape.Length>0?cable.Shape:guide,1f/60,150,floor,up);
                eased.RelaxDrop(floor,-x);
            }
        }catch(Exception e){Log("Optional physics warmup skipped: "+e.Message);}
    }

    public HosePlugin(PluginHost host)
    {
        if (typeof(ConnectorComponent).Assembly.GetName().Version != new Version(4,1,1,97))
        {
            Log("Requires retail 4.1.1.97");
            return;
        }
        try
        {
            hooks.Add(new Hook(typeof(ConveyorSystemComponent).GetMethod("RemoveConveyor",
                BindingFlags.NonPublic | BindingFlags.Instance)!, Remove));
            hooks.Add(new Hook(typeof(MechanicalBlockComponent).GetMethod("CanConnectTo")!, CanDock));
            hooks.Add(new Hook(typeof(UI3DSessionComponent).GetMethod("UpdateTransform")!, Render));
            hooks.Add(new Hook(typeof(UI3DSessionComponent).GetMethod("Destroy",
                BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance,Type.EmptyTypes)!, ReleaseReels));
            hooks.Add(new Hook(typeof(Scene).GetMethod("Tick", [typeof(bool)])!, Tick));
            hooks.Add(new Hook(typeof(InputContext).GetMethod("Dispatch",
                BindingFlags.NonPublic | BindingFlags.Instance)!, Dispatch));
            hooks.Add(new Hook(typeof(MechanicalBlockIndicatorComponent).GetMethod("CalculateState",BindingFlags.Instance|BindingFlags.NonPublic)!,LampState));
            InstallContent();
            InstallState();
            hooks.Add(new Hook(typeof(Keen.Game2.Client.GameSystems.Interaction.UseTerminalAction).GetMethod("InteractPrimaryStart")!, UseInsteadOfInventory));
            hooks.Add(new Hook(typeof(Keen.Game2.Client.GameSystems.Interaction.UseTerminalAction).GetMethod("OnHover")!, TrackHover));
            InstallControls();
            InstallBackpack();
            InstallPanel();
            InstallProgression();
            // The first drop otherwise compiles the solver on the simulation
            // thread. Prepare code only, without invoking game or physics APIs.
            _=System.Threading.Tasks.Task.Run(PreparePhysics);
            Log($"Ready. {config.Grab} to grab, attach or drop, {config.Backpack} for backpack, Ctrl+{config.Retract} to retract.");
        }
        catch (Exception error)
        {
            Log(error.ToString());
            Dispose();
        }
    }

    private static void Log(string text)
    {
        try { File.AppendAllText(Path.Combine(Environment.GetFolderPath(
            Environment.SpecialFolder.LocalApplicationData), "SentryHose.log"), $"{DateTime.Now:s} {text}\n"); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private void Say(string text)
    {
        message = text;
        expires = Environment.TickCount64 + 2700;
        Log(text);
    }

    private void Drop(string reason)
    {
        if (hose.Phase == HosePhase.Retracting) MotorSound(false);
        held = null;
        current.fallAfterRelease=false;
        resumeOnClient = false;
        resumeCarry = rewindAfterRelease = false;
        captureUse = carryingInput = false;
        visible = false;
        // Each side removes its link on its own simulation thread.
        hose.Release();
        Say(reason);
    }

    private void DetachEnd(string reason)
    {
        if(releasing || display==null)return;
        held=display.A;
        current.fallAfterRelease=true;
        resumeCarry=rewindAfterRelease=resumeOnClient=false;
        hose.Release();
        Say(reason);
    }
    private void ValidateLine()
    {
        if(releasing)return;
        if(held!=null && !held.Free){Drop("Hose reel removed or unavailable");return;}
        if(display is not {} link)return;
        if(!link.A.Usable)Drop("Hose reel removed");
        else if(!link.B.Usable || !link.Linked)DetachEnd("Receiver removed or unavailable");
        else if(!link.A.Powered || !link.ReceiverPowered)DetachEnd("Hose disconnected • no power");
    }

    private bool releasing => hose.Phase == HosePhase.Releasing;

    private void ReleaseSide(ref Bridge? bridge)
    {
        bridge?.Release();
        bridge = null;
        if (display != null || simulation != null) return;
        current.overstretched=0;current.nextProbe=0;current.obstructed=0;
        if(!rewindAfterRelease && !resumeCarry && !current.fallAfterRelease) current.route.Clear();
        hose.Reset();
        if(current.fallAfterRelease && held!=null){
            current.fallAfterRelease=false;
            hose.Grab();
            nozzle=nozzle.Roll(-current.appliedTurn) with {Origin=nozzle.Origin+nozzle.Up*.135};
            current.handSpin=default;current.handVelocity=nozzle.Up*.22;
            LeaveEnd();
        }
        else if (held != null && (resumeCarry || rewindAfterRelease))
        {
            hose.Grab();
            resumeOnClient = rewindAfterRelease;
        }
        resumeCarry = rewindAfterRelease = false;
    }

    private void Remove(Action<ConveyorSystemComponent, ConveyorComponent> original,
        ConveyorSystemComponent system, ConveyorComponent pipe)
    {
        lock (gate)
        {
            if (pipe.Entity.TryGet<ConnectorComponent>() is {} removed) { lengths.Remove(removed);manual.Remove(removed);status.Remove(removed);
                foreach(var k in terminalIds.Where(k=>k.Value==removed).Select(k=>k.Key).ToArray())terminalIds.Remove(k); }
            if (pipe.Entity.TryGet<ConnectorComponent>() != null || lines.Any(l=>l.Busy(pipe.Entity)))
            {
                dirty = true;
                cached.RemoveAll(p=>p.Socket.Entity==pipe.Entity);
                var focus=current;
                try
                {
                    foreach(var line in lines)
                    {
                        if (!line.Busy(pipe.Entity)) continue;
                        current=line;
                        if(line.deployed?.Entity==pipe.Entity) line.deployed=null;
                        if(display?.B.Entity==pipe.Entity || simulation?.B.Entity==pipe.Entity)
                            DetachEnd("Receiver removed");
                        else Drop("Hose reel removed");
                        if(display?.Contains(pipe.Entity)==true) ReleaseSide(ref display);
                        if(simulation?.Contains(pipe.Entity)==true) ReleaseSide(ref simulation);
                    }
                }
                finally {current=focus;}
            }
        }
        original(system, pipe);
    }

    private bool CanDock(Func<MechanicalBlockComponent, MechanicalBlockComponent, bool> original,
        MechanicalBlockComponent a, MechanicalBlockComponent b)
    {
        lock (gate)
        {
            if ((a is ConnectorComponent && Port.IsReel(a.Entity)) ||
                (b is ConnectorComponent && Port.IsReel(b.Entity)) || Busy(a.Entity) || Busy(b.Entity)) return false;
        }
        return original(a,b);
    }

    private bool Busy(Entity entity)
    {
        foreach(var line in lines) if(line.Busy(entity)) return true;
        return false;
    }

    private void Tick(Action<Scene,bool> original, Scene scene, bool sync)
    {
        try
        {
            if (Singleton<VRageCore>.Instance.Engine?.Scene?.UserObject is GameCoreScene core)
            {
                var local = core.GameClient?.TryGet<WorldSessionComponent>()?.OwnedSession;
                var host = core.GameServer?.TryGet<WorldSessionComponent>()?.OwnedSession;
                if (scene == local?.Scene || scene == host?.Scene)
                {
                    lock (gate)
                    {
                        if (client != local || server != host)
                        {
                            if(server!=host)StopSupply(null);
                            hostReplay=null;
                            supplyFailed=false;
                            foreach(var line in lines) line.reel.Forget();
                            nearbyFaces.Clear();nextFaceRefresh=0;
                            hover=null;
                            HidePrompt();
                            lines.Clear();
                            lines.Add(current=new());
                            highlight=null;selectedEnd=null;SyncGlow(null);
                            panelSocket=null;statusButton=null;lastStatus=null;
                            lengths.Clear();terminalIds.Clear();settings.Clear();manual.Clear();status.Clear();orders.Clear();
                            attempts=restoreDelay=0;restoreReady=null;cached.Clear();supplies.Clear();lit.Clear();poweredLamps.Clear();
                            dirty=true;
                            carryingInput=captureUse=false;
                            client=local;
                            server=host; contactWorld=null;
                        }
                        if(scene==host?.Scene)
                        {
                            UpdateSupply(host);
                            PrepareRestore(host);
#if HOSE_SMOKE
                            SpawnSmoke(host);
#endif
                            var focus=current;
                            try
                            {
                                foreach(var line in lines)
                                {
                                    current=line;
                                    ServerTick(host);
                                }
                            }
                            finally {current=focus;}
                        }
                        if(scene==local?.Scene) ClientTick(local);
                    }
                }
            }
        }
        catch (Exception error)
        {
            lock (gate)
            {
                if (!releasing)
                {
                    Log(error.ToString());
                    Drop("Hose error • see SentryHose.log");
                }
            }
        }
        original(scene, sync);
    }


    private static IEnumerable<Port> Ports(Session world)
    {
        foreach (var entity in world.GetEntitiesOfType<ConnectorComponent>())
            if (Port.From(entity) is {} port) yield return port;
    }

    private static Port? FindSurface(Session world,Vector3D point,string name)
    {
        Port? result=null;
        double best=.20;
        foreach(var entity in world.GetEntitiesOfType<ConveyorComponent>())
        {
            if((entity.Data.GetWorldTransform().Position-point).Length()>32)continue;
            foreach(var port in Port.Faces(entity))
            {
                if(port.Face?.Name!=name)continue;
                double d=(port.Position-point).Length();
                if(d<best){best=d;result=port;}
            }
        }
        return result;
    }

    // Passive conveyor blocks have no replicated electricity sink. Use
    // the local simulation's distributor, just as the authoritative link does.
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<ConveyorComponent,Port> supplies=new();
    private Bridge ClientBridge(Port a,Port b)
    {
        if(b.Face is not {} face || server==null || !b.Registered)return new Bridge(a,b);
        if(!supplies.TryGetValue(b.Conveyor,out var live) || live.Face?.Name!=face.Name || !live.Registered || (live.Position-b.Position).Length()>.25){
            supplies.Remove(b.Conveyor);
            live=FindSurface(server,b.Position,face.Name!);
            if(live!=null)supplies.Add(b.Conveyor,live);
        }
        return new Bridge(a,b,live);
    }

    private void ServerTick(Session world)
    {

        if (releasing) { if(simulation!=null) Publish(simulation.A,false); ReleaseSide(ref simulation); return; }
        if(visible && source!=null)Bump(world);
        if (display == null || !visible) return;
        if (simulation == null)
        {
            var ports = Ports(world).ToArray();
            Port? Match(Vector3D point, bool reel) => ports.Where(p =>
                p.Reel == reel && (p.Position - point).Length() < .25)
                .MinBy(p => (p.Position - point).Length());
            var a = Match(sourcePivot,true);
            var b = display.B.Face==null ? Match(targetPivot,false) :
                FindSurface(world,targetPivot,display.B.Face.Name!);
            if(a==null){Drop("Hose reel removed");return;}
            if(b==null){DetachEnd("Receiver removed");return;}
            var pair = new Bridge(a,b);
            if (!pair.Attach(hose.Length)) { DetachEnd(pair.Refusal(hose.Length)??"Conveyor link refused"); return; }
            simulation = pair;
            Publish(pair.A,true);
            hose.ConfirmLink();
#if HOSE_SMOKE
            try { TestCargo(world,pair); } catch(Exception e) { Log("Cargo test "+e); }
#endif
#if HOSE_SMOKE
            Log($"Inventory route A to B={pair.Reaches(pair.A,pair.B)}, B to A={pair.Reaches(pair.B,pair.A)}");
#endif
            Say($"Hose connected  •  {hose.Length} m");
        }
        if(!simulation.A.Usable)Drop("Hose reel removed");
        else if(!simulation.B.Usable || !simulation.Linked)DetachEnd("Receiver removed or unavailable");
        else if(!simulation.A.Powered || !simulation.B.Powered)DetachEnd("Hose disconnected • no power");
        else if (simulation.Span > hose.Length+1.5 && display != null)
        {
            if(!Auto(display.A)) {Drop("Hose released");return;}
            held = display.A;
            rewindAfterRelease = true;
            hose.Release();
        }
    }

    private void Dispatch(Action<InputContext,InputActionDefinition,InputControl,ControlActivation> original,
        InputContext context, InputActionDefinition action, InputControl control, ControlActivation activation)
    {
        if (activation is not (ControlActivation.End or ControlActivation.Cancel) &&
            control is DigitalControl key && ((captureUse && key.Input.Equals(useKey)) ||
            (captureBackpack && key.Input.Equals(backpackKey))))
        {
            if(activation==ControlActivation.Start && key.Input.Equals(useKey))Interlocked.Exchange(ref pendingUse,1);
            return;
        }
        original(context, action, control, activation);
    }

    private static bool Press(bool down, ref bool previous)
    {
        bool pressed = down && !previous;
        previous = down;
        return pressed;
    }

    private static readonly Action<MechanicalBlockIndicatorComponent> RefreshLamp=
        typeof(MechanicalBlockIndicatorComponent).GetMethod("UpdateState",BindingFlags.Instance|BindingFlags.NonPublic)!
            .CreateDelegate<Action<MechanicalBlockIndicatorComponent>>();
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<MechanicalBlockIndicatorComponent,object> lit=new();
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<MechanicalBlockIndicatorComponent,object> poweredLamps=new();
    private MechanicalBlockIndicatorState LampState(Func<MechanicalBlockIndicatorComponent,MechanicalBlockIndicatorState> original,MechanicalBlockIndicatorComponent lamp)
    {
        if(!Port.IsReel(lamp.Entity))return original(lamp);
        var block=lamp.Entity.Get<PowerableBlockComponent>();
        if(!block.Functional)return MechanicalBlockIndicatorState.NotFunctional;
        if(!block.Enabled || !block.Supplied || block.Grid is {GridIsTurnedOn:false})return MechanicalBlockIndicatorState.NotPowered;
        return lit.TryGetValue(lamp,out _) ? MechanicalBlockIndicatorState.Connected : MechanicalBlockIndicatorState.Idle;
    }
    private void Lamps()
    {
        foreach(var p in cached){
            if(!p.Registered || !p.Reel || p.Entity.TryGet<MechanicalBlockIndicatorComponent>() is not {} lamp)continue;
            bool connected=false;
            foreach(var l in lines)
                if(l.display?.A.Entity==p.Entity && l.Locked || l.held?.Entity==p.Entity && l.hose.Phase==HosePhase.Backpack){connected=true;break;}
            bool power=p.Powered;
            bool changed=poweredLamps.TryGetValue(lamp,out _)!=power;
            if(changed){
                if(power)poweredLamps.Add(lamp,this);else poweredLamps.Remove(lamp);
            }
            if(connected==lit.TryGetValue(lamp,out _)){
                if(changed)RefreshLamp(lamp);
                continue;
            }
            if(connected)lit.Add(lamp,this);else lit.Remove(lamp);
            RefreshLamp(lamp);
        }
    }
    private static readonly StringId[] StowedParts = new[] {
        "Spool_Chrome","Stowed_Rubber","Stowed_SentryFinish"
    }.Select(name => StringId.Get(name)).ToArray();

    // Release our independent model roots while the client render
    // contracts are still alive, even when quitting with hoses deployed.
    private void ReleaseReels(Action<UI3DSessionComponent> original,UI3DSessionComponent ui)
    {
        try {
            lock(gate){
                foreach(var line in lines)line.reel.Reset();
                activeHoses.Clear();
            }
        }finally{original(ui);}
    }

    private void SyncMesh(Session world)
    {
        var next = visible ? source?.Socket.Entity.TryGet<BlockRenderComponent>() : null;
        if (visible && ((start+end)*.5-renderCamera.Position).Length()<80+current.route.Length*.5 && source?.Socket.Entity.TryGet<BlockModelComponent>() is {} model)
        {
            var contracts=world.Get<RenderContracts>();
            reel.Rubber(contracts,model,Frame.Socket(source!),current.Routed,start,renderCamera.Position,
                nozzle.Up);
            reel.Move(contracts,nozzle,model,Frame.Socket(source!),current.Routed.Length);
        }
        else reel.Reset();
        // Keep the payout gauge lit until the render job has replaced the
        // housing material after the bayonet completes its turn.
        current.showPayout=visible && source is {Powered:true} &&
            (!current.Locked || Environment.TickCount64-transitionStart<Line.LockCompleteMs+35);
        if (next == deployed) return;
        var previous = deployed;
        deployed = next;
        previous?.SetMeshPartsVisibility(StowedParts,true);
        next?.SetMeshPartsVisibility(StowedParts,false);
    }

    private void ClientTick(Session world)
    {
        prompted=false;
        try { UpdateClient(world); }
        finally { if(!prompted)HidePrompt(); SyncMesh(world); SyncGlow(world); }
    }

    private void UpdateClient(Session world)
    {

        highlight=null;selectedEnd=null;
        captureBackpack=false;

        if (server == null) return;
        var engine = Singleton<VRageCore>.Instance.Engine;
        var devices = engine.TryGet<InputEngineComponent>()?.DeviceManager;
        var window = engine.Single<IPlatformWindows>().Window;
        var eye = world.GetEntitiesOfType<CameraSystemComponent>().FirstOrDefault()?
            .TryGet<CameraSystemComponent>()?.RenderCameraEntity;
#if HOSE_SMOKE
        if(++clientChecks%600==1)Log($"Client eye={eye!=null} mouse={devices?.Mouse!=null} keyboard={devices?.Keyboard!=null} camera={camera.Position}");
#endif
        if (eye == null)
        {
            carryingInput = captureUse = false;
            return;
        }
        renderCamera = camera = eye.Data.GetWorldTransform();
        view.Camera=eye.TryGet<CameraComponent>();
        var keys = devices?.Keyboard;
        var control = world.Get<ClientPlayersSessionComponent>()?.LocalPlayerController;
        var character = control?.ControlledEntities.FirstOrDefault(c=>c.Controllable?.Entity.TryGet<CharacterComponent>()!=null).Controllable?.Entity;
        localBody=character?.TryGet<CharacterComponent>();
        if(localBody!=null)TrackPlayer(character!.Data.GetWorldTransform().Position);
        var topEntity = control?.GetTopControllable()?.Entity;
        bool onFoot = localBody != null && topEntity != null &&
            (topEntity == character || topEntity == character?.TryGet<ToolsComponent>()?.CurrentTool);
        if(onFoot)camera=GripView(localBody!,renderCamera);
        bool active = onFoot && window.IsActive && !window.ShowCursor;
        bool ctrl = keys?.GetDigitalState(KeyboardInputs.Control)==true;
        bool pressed=Press(keys?.GetDigitalState(useKey)==true,ref useDown);
        bool queued=Interlocked.Exchange(ref pendingUse,0)!=0;
        bool use=active && (pressed || queued) && Environment.TickCount64-lastUse>120;
        if(use)lastUse=Environment.TickCount64;

        bool backpackPress=Press(keys?.GetDigitalState(backpackKey)==true,ref backpackDown) && !ctrl;
        bool cancel = Press(ctrl && keys!.GetDigitalState(retractKey),ref cancelDown) && active;
        RefreshFields(world);
        Refresh(world);
        Lamps();
        Restore(world);
#if HOSE_SMOKE
        if(step==96){VerifyClient(world);if(angleCode?.Contains("motion")==true){MotionReview(world);return;}if(!PreviewLink(world))return;}
        RampCheck();
        if(clientChecks%15==0 && rampFrame.Size>0 && File.Exists(Path.Combine(Root,"View"))){
            var parts=ReadTrial("View").Split(' ',StringSplitOptions.RemoveEmptyEntries);
            var cameraComponent=eye.Get<Keen.Game2.Client.GameSystems.CameraSystems.CameraComponent>();
            if(parts.Length==6){
                var pos=parts.Select(x=>double.Parse(x,System.Globalization.CultureInfo.InvariantCulture)).ToArray();
                var at=rampFrame.Point(pos[0],pos[1],pos[2]);
                var testAim=rampFrame.Point(pos[3],pos[4],pos[5])-at;
                cameraComponent.SetTransformOverride(new WorldTransform(at,Quaternion.CreateFromForwardUp((Vector3)(testAim/testAim.Length()),(Vector3)rampFrame.Up)));
            }else cameraComponent.SetTransformOverride(null);
        }
        VisualTrial();
        if(step==98 && clientChecks%300==0)Log($"QA control={control!=null} count={control?.ControllableCount} foot={onFoot} active={active} cached={cached.Count} top={control?.GetTopControllable()?.GetType().Name}");
        IntegrationUI(world,character);
#endif
        ApplySettings();
        if(window.ShowCursor)RefreshStatus();else panelSocket=null;
        Commands();
        var focus=current;
        foreach(var line in lines)
        {
            current=line;
            if(releasing) ReleaseSide(ref display);
            if(resumeOnClient) { resumeOnClient=false; StartRewind(unlock:true); }
            ValidateLine();
            if(hose.Phase==HosePhase.Backpack && (!onFoot || line.wearer!=localBody || held?.Powered!=true))
            {
                StartRewind();
                BackpackNotice("Backpack disconnected");
            }
            if(hose.Phase!=HosePhase.Backpack)line.wearer=null;
            if(!onFoot && hose.Phase==HosePhase.Carrying) StartRewind();
            line.touching=false;
            if(!releasing) UpdatePose();
        }
        Crossings();
        foreach(var line in lines){
            current=line;
            SyncMesh(world);
        }
        current=focus;
        if(hose.Phase!=HosePhase.Carrying && !resumeCarry)
        {
            var forward=WorldTransform.Transform(new Vector3D(0,0,-1),camera)-camera.Position;
            Line? idle=null, pick=null;
            double near=4.5;
            foreach(var line in lines)
            {
                if(line.hose.Phase==HosePhase.Stowed) {idle??=line; continue;}
                if(line.resumeCarry || line.hose.Phase==HosePhase.Carrying) {pick=line;break;}
                var port=line.held??line.display?.A;
                if(port==null) continue;
                void Check(Vector3D pos,double radius)
                {
                    var offset=pos-camera.Position;
                    double d=Vector3D.Dot(offset,forward);
                    if(d>0 && d<near && (offset-forward*d).Length()<radius){near=d;pick=line;}
                }
                var face=Frame.Socket(port);
                Check(face.Origin,face.Size*.57);
                if(line.display!=null || line.hose.Phase==HosePhase.Dropped)
                    Check(line.nozzle.Origin,face.Heavy?.66:Math.Max(.11,face.Size*.21));
            }
            if(pick==null && idle==null) lines.Add(idle=new());
            current=pick??idle!;
        }
        for(int i=lines.Count-1;i>=0;i--)
            if(lines[i]!=current && lines[i].hose.Phase==HosePhase.Stowed && lines[i].deployed==null) lines.RemoveAt(i);
        captureBackpack=active && !ctrl && !releasing &&
            (hose.Phase==HosePhase.Carrying || lines.Exists(l=>l.hose.Phase==HosePhase.Backpack));
        if(backpackPress && captureBackpack)
        {
            if(ToggleBackpack(world,localBody!))return;
        }
        if(releasing) {carryingInput=captureUse=false;return;}
#if !HOSE_SMOKE
        if(!active) {carryingInput=captureUse=false;return;}
#endif
        var aim = Scan();
        var sensed=Detected(character);
        if(hose.Phase!=HosePhase.Carrying && sensed is {Face:not null} hatch &&
            aim.Port?.Entity==hatch.Entity && !aim.Nozzle && !aim.Button)aim=default;
        if(hose.Phase==HosePhase.Carrying && sensed==null)
        {
            if(hover!=null)aim=default;
            else if(!aim.Button)sensed=AimedSurface(world);
        }
        if(sensed is {} detected && detected.Registered &&
            (detected.Position-camera.Position).Length()<4.5 && !aim.Nozzle && !aim.Button &&
            (detected.Reel || hose.Phase==HosePhase.Carrying || display?.B==detected))
            aim=(detected,false,display?.B==detected,true);
#if HOSE_SMOKE
        if (Exercise(world,out var testPoint,out var testAction))
        {
            aim=Scan(testPoint);
            active=true;
            use=testAction=="F";

            Log($"Test {testAction} grip={aim.Grip} button={aim.Button} nozzle={aim.Nozzle} target={aim.Port?.Reel}");
        }
#endif
#if HOSE_SMOKE
        if(step==97) Ux(world,character,ref aim,ref active,ref use);
#endif
        captureUse = false;
        carryingInput = false;
        if (!active) return;
        if (hose.Phase == HosePhase.Retracting)
        {

            return;
        }
        if (source == null && aim.Port?.Reel == true)
        {
            hose.Select(aim.Port.Capacity);
        }
        if(cancel)
        {
            if(source==null)
            {
                var nearest=lines.Where(l=>l.visible).MinBy(l=>(l.start-camera.Position).Length());
                if(nearest==null) return;
                current=nearest;
            }
            StartRewind();
            return;
        }
        if (aim.Button && source != null)
        {
            captureUse = true;
            var buttonFace=Frame.Socket(source);
            highlight=(source.Entity,"HoseRewind");
            ShowPrompt(source,buttonFace.Button,buttonFace.Size*.065,"Hose",$"Press {UseGlyph} to retract hose");
            if (use) { StartRewind(); return; }
        }
        if (hose.Phase == HosePhase.Carrying)
        {
            carryingInput = captureUse = true;
            var receiver=aim.Port;
            var reason=receiver==null ? null : ClientBridge(held!,receiver).Refusal(hose.Length);
            if(reason==null && receiver!=null && !CanSeat(held!,receiver))reason="Hose path blocked";
            bool fits=receiver!=null && reason==null;
            double used=Math.Max(current.Routed.Length,(end-start).Length());
            var remaining=$"{Math.Max(0,hose.Length-used):0.0} m left";
            string action=$"{UseGlyph} {(fits?"Attach":"Drop")} hose    ·    {remaining}";
            if(held?.Heavy!=true && !lines.Exists(l=>l.hose.Phase==HosePhase.Backpack))
                action+=$"\n{BackpackGlyph} Attach to backpack";
            if(!aim.Button && receiver!=null && receiver!=held!)
            {
                var face=Frame.Socket(receiver);
                // The receiver owns its existing conveyor highlight.
                string title=$"{(receiver.Face!=null?"Conveyor":receiver.Reel?"Reel":"Connector")} {face.Size:0.0} m";
                if(!UseNative(receiver.Entity,title,action,reason))
                    ShowPrompt(receiver,face.Origin,face.Size*.28,title,action,reason);
            }
            else if(!aim.Button && held!=null)
            {
                string title=$"Hose  ·  {hose.Length} m";
                if(hover==null || hover.Entity==held.Socket.Entity ||
                    !UseNative(hover.Entity,title,action,"No hose socket here"))
                    ShowPrompt(held,nozzle.Origin,nozzle.Size*.12,title,action);
            }
            if (!aim.Button && use)
            {
                if (fits) Connect(aim.Port!);
                else LeaveEnd();
            }
        }
        else if (aim.Nozzle && !aim.Button)
        {
            captureUse = true;
            selectedEnd=reel;
            ShowPrompt(display?.B??held!,nozzle.Origin,nozzle.Size*.12,"Hose",
                display==null ? $"Press {UseGlyph} to pick up hose" : $"Press {UseGlyph} to disconnect hose");
            if(use) EmptyHand(world,character);
            if (use && display != null)
            {
                held = display.A;
                resumeCarry = true;
                BeginPickup(nozzle);
                Sound(display.B,"Connector");
                hose.Release();
            }
            else if (use) { BeginPickup(nozzle); hose.Recover(); UpdatePose(); Sound(held,"Connector"); }
        }
        else if (source == null && aim.Port?.Reel == true && aim.Port.Free && !Busy(aim.Port.Socket.Entity))
        {
            captureUse = true;
            var grip=Frame.Socket(aim.Port);
            highlight=(aim.Port.Entity,"Stowed");
            ShowPrompt(aim.Port,grip.Cradle,.17,"Hose",$"Press {UseGlyph} to grab hose");
            if (use)
            {
                EmptyHand(world,character);
                held = aim.Port;
                Sound(held,"Connector");
                BeginPickup(Frame.Socket(held).Parked);
                hose.Grab();
                carryingInput = true;
                UpdatePose();
            }
        }
    }

    private long nextScanLog;
    private (Port? Port, bool Button, bool Nozzle, bool Grip) Scan(Vector3D? aimPoint=null)
    {

        var origin = camera.Position;
        var forward = WorldTransform.Transform(new Vector3D(0,0,-1), camera) - origin;
        if(aimPoint is {} point) forward=(point-origin)/(point-origin).Length();
        double best = 4;
        bool Hit(Vector3D point, double radius)
        {
            var offset = point-origin;
            double distance = Vector3D.Dot(offset,forward);
            return distance > 0 && distance < 4 && (offset-forward*distance).Length() <= radius;
        }
        Port? target = null;
        bool button = false, grip = false;
        var from=source;
        var receiving=display?.B;
        if(receiving?.Face!=null && Hit(receiving.Position,.18))
            return (receiving,false,true,true);
        for(int i=cached.Count-1;i>=0;i--)
        {
            var port=cached[i];
            try
            {
                if(!port.Registered || !client!.Entities.Contains(port.Socket.Entity))
                {
                    cached.RemoveAt(i);
                    continue;
                }
                if(from==null && !port.Reel) continue;
                var frame=Frame.Socket(port);
                var offset=frame.Origin-origin;
                if(Vector3D.Dot(offset,offset)>25 || Vector3D.Dot(offset,frame.Out)>=0)continue;
                bool isSource=from?.Socket==port.Socket;
                if(hose.Phase!=HosePhase.Carrying && !isSource && receiving!=port && (Busy(port.Socket.Entity) || !port.Free))continue;
                if(isSource && Hit(frame.Button,Math.Max(.037,frame.Size*.071)))button=true;
                double depth=Vector3D.Dot(offset,forward);
                if(depth<=0 || depth>=best || !Hit(frame.Origin,frame.Size*.47))continue;
                best=depth;
                target=port;
                grip=Hit(frame.Cradle,frame.Heavy?.66:Math.Max(.174,frame.Size*.22));
            }
            catch(Exception e) when(e is NullReferenceException or ObjectDisposedException or InvalidOperationException)
            {
                // A stale candidate must never release the currently held line.
                cached.RemoveAt(i);
                if(Environment.TickCount64>=nextScanLog)
                {
                    Log("Expired connector skipped during scan. "+e.Message);
                    nextScanLog=Environment.TickCount64+30000;
                }
            }
        }
        bool nozzleHit = (hose.Phase == HosePhase.Dropped || display != null) &&
            Hit(nozzle.Origin,current.face.Heavy?.66:Math.Max(.105,nozzle.Size*.2));
        return (target,button,nozzleHit,grip);
    }

    private void Connect(Port target)
    {
        var pair = ClientBridge(held!,target);
        if(current.route.Length>0 && pair.Refusal(hose.Length)==null && !CanSeat(held!,target,true)){
            Say("Hose path blocked");
            return;
        }
        if (!hose.CanAttach(pair.Span, pair.A.Fits(pair.B),
            pair.A.System != pair.B.System, pair.A.Free && pair.B.Free) || !pair.Attach(hose.Length))
        {
            Say(pair.Refusal(hose.Length)??"Connector unavailable");
            return;
        }
        sourcePivot = pair.A.Position;
        targetPivot = pair.B.Position;
        display = pair;
        var socket=Frame.Socket(target);
        // Select the nearest bayonet index on the accessible side. Keep it
        // fixed in socket space when the player walks around the coupling.
        var wrist=nozzle.Right+Frame.At(camera,1).Up*.45;
        var roll=Math.Atan2(Vector3D.Dot(wrist,socket.Up),Vector3D.Dot(wrist,socket.Right));
        current.indexAngle=Math.Round((roll-Hose.LockAngle/2)/(Math.PI/4))*(Math.PI/4);
        BeginPickup(nozzle);
        Sound(pair.B,"Connector");
        held = null;
        hose.RequestLink();
        UpdatePose();
    }

    private void BeginPickup(Frame from)
    {
        current.backpackTransition=false;
        current.handTime=0;
        current.handSpin=default;
        if(hose.Phase==HosePhase.Stowed){current.freeBow=default;current.route.Clear();current.cable.Reset();current.cableTime=0;}
        current.handVelocity=default;
        current.fromCradle=hose.Phase==HosePhase.Stowed;
        current.unseating=display!=null && hose.Phase is HosePhase.Connecting or HosePhase.Connected;
        transitionFrom = from;
        transitionStart = Environment.TickCount64;
    }

    private static void Sound(Port? port, string name)
    {
        if (port?.Entity.TryGet<SpatialAudioComponent>() is {} emitter)
            new AudioEvent("event:/SFX/Block/"+name,true).PlayOneShot(emitter);
    }

    private static readonly AudioEvent Motor = new("event:/SFX/Block/Piston/PistonSmallRetractingAction",true);
    private void MotorSound(bool run)
    {
        if (source?.Socket.Entity.TryGet<SpatialAudioComponent>() is not {} emitter) return;
        if (run) Motor.Play(emitter,1f,force:true);
        else emitter.Stop(Motor,fadeOut:true);
    }

    // TickCount64 advances in coarse steps on Windows. The rigid head
    // needs elapsed time at frame resolution, especially at the guide.
    private static long MotionClock()=>System.Diagnostics.Stopwatch.GetTimestamp();
    private double HeadStep()
    {
        long now=MotionClock();
        double dt=System.Diagnostics.Stopwatch.GetElapsedTime(current.lastStep,now).TotalSeconds;
        current.lastStep=now;
        return Math.Clamp(dt,0,.05);
    }

    private void LeaveEnd()
    {
        hose.Leave();
        motionTime = Environment.TickCount64;
        motionStart = nozzle.Origin;
        // Release preserves hand momentum. A stationary wrist imparts no
        // motion, even if the player is standing in a different gravity field.
        current.velocity=current.handVelocity.Length()<.002?default:current.handVelocity;
        current.quiet=0;current.separation=default;current.spin=current.handSpin;current.lastStep=MotionClock();
    }

    private double Sweep(IPhysics physics,Vector3D from,Vector3D travel,double radius)
    {
        double d=travel.Length();
        if(d<.00001) return 1;
        using var shape=physics.AllocateCollider(new Keen.VRage.Physics.Colliders.SphereColliderArgs((float)radius));
        var fraction=SweepSphere(physics,shape,from,travel);
        return fraction>=1?1:Math.Max(0,fraction-.002/d);
    }

    private void IntegrateDrop(Port port)
    {
        if(current.quiet>=12 && (GravityAt(MassCenter(nozzle))-current.restingGravity).Length()<.01){
            current.lastStep=MotionClock();
            return;
        }
        // Apply penetration correction only after saving the previous
        // seated pose. A grid can touch multiple flange samples per tick.
        nozzle=nozzle with {Origin=nozzle.Origin+current.separation};
        current.separation=default;
        double dt=HeadStep();
        int steps=Math.Max(1,(int)Math.Ceiling(dt*120));
        for(int i=0;i<steps;i++)DropStep(port,dt/steps);
    }

    private void DropStep(Port port,double dt)
    {
        var pos=nozzle.Origin;
        var g=GravityAt(MassCenter(nozzle));
        var motion=current.velocity*dt+g*(.5*dt*dt);
        current.velocity+=g*dt;
        // The hose ends at the ferrule. The Heavy flange can extend beyond
        // the payout limit. Leave 4 mm for float accumulation along the guide.
        var anchor=nozzle.Point(0,Frame.Tail,0);
        var offset=anchor+motion-start;
        // UpdatePose starts from the independent route. Account for the
        // previous crossing as well when the moving grid takes up slack.
        var route=current.contacts?.Shape is {Length:>0} bent?bent:current.Routed;
        float chord=route.Path.Count>1?route.Path[^1].Length():0;
        double reach=hose.DropReach(route.Length,chord);
        if(offset.Length()>reach)
        {
            var n=offset/offset.Length();
            current.velocity-=n*Math.Max(0,Vector3D.Dot(n,current.velocity));
            motion=start+n*reach-anchor;
        }
        AdvanceHead(port,motion,dt);
    }


    private Frame RollerPose(Frame face,double fold,Route? target=null)
    {
        target??=current.route;
        if(face.Heavy){
            float pull=(float)(.92*(1-fold));
            target.HeavyCradle(HoseView.Local(face.Out),HoseView.Local((face.Right-face.Up)/Math.Sqrt(2)),pull);
            return face.Parked with {Origin=face.Cradle+face.Out*pull};
        }
        var axis=World(target.Cradle(HoseView.Local(face.Out),HoseView.Local(face.Up),fold));
        return new Frame(start+World(target.Path[^1])-axis*(Frame.HoseSize*Frame.Tail),
            face.Right,axis,Vector3D.Cross(face.Right,axis),Frame.HoseSize);
    }

    private void StartRewind([System.Runtime.CompilerServices.CallerMemberName] string caller="",bool unlock=false)
    {
#if HOSE_SMOKE
        Log($"Rewind requested from {caller} phase={hose.Phase} start={start} end={end} path={current.route.Length}");
#endif
        if (display != null)
        {
            held = display.A;
            rewindAfterRelease = true;
            hose.Release();
            return;
        }
        if (held == null || hose.Phase is HosePhase.Stowed or HosePhase.Retracting) return;
        motionStart = nozzle.Origin;
        motionTime = Environment.TickCount64;
        double payout=Math.Max(current.Routed.Length,(motionStart-start).Length());
        motionDuration=Math.Clamp(640+payout*180,810,14000)+(Frame.Socket(held).Size>1?195:0);
        if(held.Heavy)motionDuration+=350;
        current.indexing=false;current.rewindElapsed=0;current.supportOffset=current.wallOffset=default;current.lastStep=MotionClock();
        current.returnPath.Clear();
        current.returnPath.AddRange(current.Routed.Path);
        current.returnLength=current.Routed.Length;current.cable.Reset();
        Sound(held,"Button");
        MotorSound(true);
        BeginPickup(nozzle);
        current.unseating=unlock || hose.Phase==HosePhase.Backpack && current.appliedTurn!=0;
        hose.Retract();
    }

    private void ReturnHeavy(Port port,Frame face,Frame released,double elapsed,double dt)
    {
        var (travel,align,fold)=Hose.HeavyReturn(elapsed,motionDuration);
        if(fold>0 || align>=1){
            nozzle=RollerPose(face,fold);
            return;
        }
        var previous=nozzle;
        var route=current.route;
        if(current.returnPath.Count<2){
            current.returnPath.Clear();
            current.returnPath.Add(default);
            current.returnPath.Add(HoseView.Local(released.Point(0,Frame.Tail,0)-start));
            current.returnLength=current.returnPath[^1].Length();
        }
        float remain=(float)(current.returnLength-Math.Max(0,current.returnLength-1.6)*travel);
        route.Prefix(current.returnPath,remain);
        var entry=RollerPose(face,0,current.roller);
        if(align>0){
            if(!current.indexing){
                current.indexFrom=previous;current.indexFace=face;current.indexing=true;
                current.supportOffset=current.wallOffset=default;
            }
            // Clear the front edge before descending from the housing.
            // Interpolate the actual supported head, not the buried guide.
            var from=current.indexFrom.Follow(current.indexFace,face);
            var delta=entry.Origin-from.Origin;
            var gravity=GravityAt(entry.Origin);
            var up=gravity.Length()>.001?-gravity/gravity.Length():face.Up;
            var vertical=up*Vector3D.Dot(delta,up);
            double forward=Vector3D.Dot(delta,face.Out);
            double advance=Hose.Rewind(align/.58);
            double descend=Hose.Rewind((align-.38)/.62);
            var center=from.Origin+delta*align;
            if(forward>0 && Math.Abs(Vector3D.Dot(up,face.Out))<.25){
                center+=face.Out*(forward*(advance-align)+Math.Min(.64,forward)*advance*(1-descend));
                if(Vector3D.Dot(delta,up)<0)center+=vertical*(descend-align);
            }
            nozzle=Frame.Blend(from,entry,align) with {Origin=center};
            route.Approach(current.roller,(float)align);
            route.LiftTail(HoseView.Local(nozzle.Point(0,Frame.Tail,0)-start)-route.Path[^1]);
        }else{
            nozzle=travel<=0?released:previous;
            var tangent=World(route.At(Math.Max(0,remain-.34f))-route.Path[^1]);
            if(tangent.Length()>.001 && travel>0){
                var follow=nozzle.Along(tangent,Vector3D.Cross(nozzle.Right,tangent));
                nozzle=Frame.Blend(nozzle,follow,1-Math.Exp(-dt*12));
            }
        }
        nozzle=nozzle with {Origin=start+World(route.Path[^1])-nozzle.Up*(Frame.HoseSize*Frame.Tail)};
        if(align==0 && elapsed>0){
            current.wallOffset=WallClearance(port,nozzle,dt);
            nozzle=nozzle with {Origin=nozzle.Origin+current.wallOffset};
        }
        // Release deck support progressively after crossing the edge.
        var residual=current.supportOffset;
        double length=residual.Length();
        if(length>0)residual*=Math.Clamp(1-dt*4/length,0,1);
        if(align==0 && elapsed>0){
            var ahead=LeadClearance(port,route,nozzle)*Hose.Rewind(elapsed/240);
            // A look-ahead sample can cross a lip in one tick. Rate-limit
            // this prediction only. Actual contact below still takes priority.
            double rise=ahead.Length();
            if(rise>residual.Length()){
                var up=ahead/rise;
                double available=dt*9-Vector3D.Dot(nozzle.Origin-previous.Origin,up);
                if(available>residual.Length())residual=up*Math.Min(rise,available);
            }
        }
        var lift=residual+RewindSupport(port,previous,nozzle with {Origin=nozzle.Origin+residual});
        current.supportOffset=lift;
        nozzle=nozzle with {Origin=nozzle.Origin+lift};
        route.LiftTail(HoseView.Local(lift+current.wallOffset));
    }

    private void UpdatePose()
    {
        visible = source != null;
        if (source is not {} port) return;
        var face = Frame.Socket(port);
        current.face=face;
        start = face.Outlet;
        bool following=false;
        var lastPose=nozzle with {Origin=nozzle.Origin+(start-current.lastOrigin)};
        bool free=hose.Phase is HosePhase.Dropped or HosePhase.Carrying;
        bool linking=hose.Phase is HosePhase.Backpack or HosePhase.Connecting or HosePhase.Connected;
        if(free || linking){
            current.lastClear.Clear();
            if(current.route.Length>0 &&
                (start+World(current.route.Path[^1])-lastPose.Point(0,Frame.Tail,0)).Length()<.01)
                current.lastClear.AddRange(current.route.Path);
        }
        double elapsed = Environment.TickCount64-motionTime;
        double? appliedTurn=null;
        switch (hose.Phase)
        {
            case HosePhase.Backpack:
                appliedTurn=Hose.LockRotation(Environment.TickCount64-transitionStart-ShoulderExtraMs);
                nozzle=BackpackMotion(BackpackPose(current.wearer!));
                break;
            case HosePhase.Carrying:
#if HOSE_SMOKE
                var gameCamera=camera;
                if(driveTime!=0)camera=RampCamera(port);
#endif
                var hand = Frame.At(camera,Frame.HoseSize);

                long now=Environment.TickCount64;
                double ms=now-transitionStart;
                var grip=WorldTransform.Transform(face.Heavy ? new Vector3D(.62,-.43,-1.52) : new Vector3D(.32,-.172,-1.04),camera);
                // Keep the socket end visible and bias the strain relief toward the feed.
                var feed=start-grip;
                var towards=feed/Math.Max(.001,feed.Length());
                double relief=face.Size>1?.44:.86;
                var tail=towards-hand.Out*(relief*Vector3D.Dot(towards,hand.Out)+.21)+hand.Right*.09-hand.Up*.21;
                // A reel behind the player feeds past the right arm. Point
                // the strain relief outboard so it cannot enter the chest.
                if(localBody!=null)
                {
                    var suit=Frame.At(localBody.Entity.Data.GetWorldTransform(),1);
                    double behind=Vector3D.Dot(suit.Origin-start,suit.Out);
                    double bias=Hose.Rewind(behind/.85);
                    tail=tail*(1-bias)+(-suit.Right*.48-suit.Out*.85-suit.Up*.15)*bias;
                }
                if(tail.Length()<.01)tail=hand.Right;
                var target=hand.Along(tail,Vector3D.Cross(hand.Up*.98-hand.Out*.48,tail)) with {Origin=grip};
                if(PhysicsField?.GetValue(port.Socket) is IPhysics obstacles)
                    target=GuardHand(obstacles,camera.Position,target);
#if HOSE_SMOKE
                camera=gameCamera;
                if(shot=="floatmove")target=target with {Origin=target.Origin+hand.Right*(.21*Math.Sin(now*.021))};
#endif
                var initial=transitionFrom;
                if(current.fromCradle && face.Heavy){
                    initial=RollerPose(face,1-Hose.Rewind(ms/180),current.roller);
                    if(ms<180){
                        nozzle=initial;
                        current.route.Prefix(current.roller.Path,float.MaxValue);
                        following=true;
                        break;
                    }
                    ms-=180;
                }else if(current.fromCradle){
                    var pull=face.Parked with {Origin=face.Cradle+face.Out*(face.Size<1?.54:.42)};
                    initial=Frame.Blend(face.Parked,pull,Hose.Rewind(ms/74));
                    ms-=60;
                }else if(current.unseating){
                    initial=initial.Roll(Hose.UnlockRotation(current.appliedTurn,ms));
                    initial=initial with {Origin=initial.Origin+initial.Up*(.125*Hose.Rewind((ms-86)/120))};
                    ms-=181;
                }
                nozzle=current.backpackTransition?BackpackMotion(target):
                    Frame.Blend(initial,target,Hose.Rewind(ms/(current.unseating?255:current.fromCradle?196:137)));
                TrackGrip(target,now);
                break;
            case HosePhase.Dropped:
                IntegrateDrop(port);
                break;
            case HosePhase.Retracting:
                var released=transitionFrom;
                if(current.unseating){
                    released=released.Roll(Hose.UnlockRotation(current.appliedTurn,elapsed));
                    elapsed-=100;
                }
                if(face.Heavy){
                    // A long rendering hitch must not skip the complete slide.
                    if(current.rewindElapsed>=motionDuration){Sound(held,"Connector");Drop("Hose retracted");return;}
                    double stepTime=HeadStep();
                    current.rewindElapsed+=stepTime*1000;
                    ReturnHeavy(port,face,released,current.rewindElapsed,stepTime);
                    following=true;
                    break;
                }
                double finish=motionDuration-(face.Size>1?195:0);
                if(face.Size>1 && elapsed>=finish-195){
                    if(elapsed>=motionDuration){Sound(held,"Connector");Drop("Hose retracted");return;}
                    double fold=Hose.Rewind((elapsed-finish+195)/390);
                    nozzle=RollerPose(face,fold);
                    following=true;
                    break;
                }
                double travel=Math.Clamp(elapsed/(finish-390),0,1);
                double progress=Hose.Rewind(travel);
                if(face.Size>1) progress+=.26*travel*(1-travel)*(1-travel);
                var entry=face.Parked;
                if(face.Size>1)entry=RollerPose(face,0,current.roller);
                nozzle = Frame.Blend(released,entry,Hose.Rewind(elapsed/(face.Size>1?finish-195:finish)));
                if(current.returnPath.Count>0 && current.returnPath[^1].LengthSquared()>.0001f)
                {
                    // Stage the ferrule outside the port before indexing the handle.
                    // Never pull past the guide and then jump back to meet it.
                    double stop=Math.Min(current.returnLength,face.Size<1?.32:.51);
                    float remain=(float)(stop+(current.returnLength-stop)*(1-progress));
                    current.route.Prefix(current.returnPath,remain);
                    var center=start+World(current.route.Path[^1]);
                    // The industrial take-up drum is perpendicular to the feed.
                    // Look beyond the wrist bend so the end does not pitch back
                    // toward the player as each individual rib passes the turn.
                    bool drum=face.Size>1;
                    float look=drum ? .105f : .075f;
                    var tangent=World(current.route.At(Math.Max(0,remain-look))-current.route.Path[^1]);
                    if(tangent.Length()>.0001){
                        var follow=nozzle.Along(tangent,Vector3D.Cross(nozzle.Right,tangent));
                        nozzle=Frame.Blend(nozzle,follow,Hose.Rewind(progress/(drum?.54:.25)));
                    }
                    double duration=drum ? Math.Min(finish-195,685) : 340;
                    double guide=Hose.Rewind((elapsed-finish+195+duration)/duration);
                    // Follow wrapped spans until the final approach is in reach.
                    if(drum)guide*=Hose.Rewind((1.85-remain)/.94);
                    double seatTravel=Hose.Rewind((elapsed-motionDuration+195)/195);
                    var approach=drum ? entry.Origin : face.Cradle+face.Out*(.54*(1-seatTravel));
                    var parked=entry;
                    nozzle=Frame.Blend(nozzle,parked,guide);
                    var ferrule=center+(approach+parked.Up*(Frame.HoseSize*Frame.Tail)-center)*guide;
                    nozzle=nozzle with {Origin=ferrule-nozzle.Up*(Frame.HoseSize*Frame.Tail)};
                    following=guide==0;
                    if(!following){
                        // Interpolate the already wrapped span to the compact
                        // guide as well. A fresh route can fail mid-index if
                        // the object that struck the coupling is still nearby.
                        if(!drum){
                            var targetTail=approach+parked.Up*(Frame.HoseSize*Frame.Tail)-start;
                            current.roller.Guide(HoseView.Local(face.Out),HoseView.Local(targetTail),HoseView.Local(parked.Up));
                        }
                        if(!drum && guide>=1 && Vector3D.Dot(ferrule-start,face.Out)<0){
                            current.route.Clear();
                            current.route.Add(default);
                            current.route.Add(HoseView.Local(ferrule-start));
                        }else current.route.Approach(current.roller,(float)guide);
                        following=true;
                    }
                }
                if (elapsed >= motionDuration) { Sound(held,"Connector"); Drop("Hose retracted"); return; }
                break;
            case HosePhase.Connecting:
            case HosePhase.Connected:
                var socket = Frame.Socket(display!.B);
                double clock=Environment.TickCount64-transitionStart;
                double seat=Hose.SeatProgress(clock);
                double lockAngle=Hose.LockRotation(clock);
                appliedTurn=lockAngle;
                var aligned=Seat(display.B,socket,seat);
                nozzle=Frame.Blend(transitionFrom,aligned.Roll(current.indexAngle),Hose.Rewind(clock/258)).Roll(lockAngle);
                sourcePivot = face.Origin;
                targetPivot = socket.Origin;
                break;
        }
        #if HOSE_SMOKE
        if(shot=="fold" && hose.Phase==HosePhase.Carrying && (nozzle.Origin-start).Length()>.01)
            nozzle=nozzle.Along(nozzle.Origin-start,face.Up);
#endif
        nozzle=nozzle with {Size=Frame.HoseSize};
        end = nozzle.Point(0,Frame.Tail,0);
        var requested=nozzle;
        long tick=Environment.TickCount64;
        bool lifting=hose.Phase==HosePhase.Carrying && !current.fromCradle &&
            tick-transitionStart<(current.unseating?460:175);
        // A previous contact is not proof of clearance. When either
        // socket moves, revalidate the wrapped span against the world
        // instead of dragging its old support points along with the grid.
        if(!following){
            RouteHose(port,face);
            if(lifting && current.lastClear.Count>1){
                nozzle=requested;end=nozzle.Point(0,Frame.Tail,0);
                current.obstructed=0;
                float dt=Math.Clamp((tick-current.cableTime)*.001f,.005f,.035f);
                if(current.route.Follow(current.lastClear,HoseView.Local(end-start),dt*4))
                    current.nextProbe=0;
            }
        }
        // A sweep may fail mid-pickup too. Keep the matching line and head
        // together in reel-relative space while a moving obstruction passes.
        if((free || linking) && (current.obstructed!=0 || current.route.Length==0) &&
            (current.lastClear.Count>1 || current.fromCradle && face.Size>1)){
            if(current.lastClear.Count>1){
                current.route.Prefix(current.lastClear,float.MaxValue);
                nozzle=lastPose;
            }else nozzle=RollerPose(face,1);
            end=nozzle.Point(0,Frame.Tail,0);
            if(hose.Phase==HosePhase.Dropped){
                // A taut or grounded tail is a pivot, not a weld. Let the
                // heavy end swing around it while the contact holds.
                var g=GravityAt(MassCenter(nozzle));
                current.velocity=default;
                if(g.Length()>.001 && current.quiet<12 && PhysicsField?.GetValue(port.Socket) is IPhysics floor){
                    var arm=MassCenter(nozzle)-end;
                    double dt=Math.Clamp((tick-current.cableTime)*.001,.002,.025);
                    var w=current.spin*.88+Vector3D.Cross(arm,g)*(dt/(arm.LengthSquared()+1.0/HeadTransverse));
                    w/=Math.Max(1,w.Length()/4);
                    var axis=nozzle.Up+Vector3D.Cross(w,nozzle.Up)*dt;
                    var trial=nozzle.Along(axis,nozzle.Out);
                    trial=trial with {Origin=end-trial.Up*(Frame.HoseSize*Frame.Tail)};
                    if(PivotClear(floor,nozzle,trial)){
                        nozzle=trial;current.spin=w;
                        current.velocity=Vector3D.Cross(w,MassCenter(nozzle)-end);
                    }else current.spin=default;
                }else current.spin=default;
            }
            if(free)current.obstructed=0;
            current.nextProbe=0;
        }
        else if(appliedTurn.HasValue)current.appliedTurn=appliedTurn.Value;
        UpdateCable();
        if (!hose.InReach(Math.Max(current.Routed.Length,(end-start).Length())) && hose.Phase != HosePhase.Retracting)
        {
            if(current.overstretched==0) {current.overstretched=Environment.TickCount64; Say("Hose taut | move closer");}
            if(Environment.TickCount64-current.overstretched>650 || (end-start).Length()>hose.Length+1.5)
            {
                if(Auto(port)) StartRewind(); else Drop("Hose released");
            }
        }
        else current.overstretched=0;
    }

    private void Render(Action<UI3DSessionComponent> original, UI3DSessionComponent ui)
    {
        original(ui);
        try
        {
            lock (gate)
            {


                foreach(var line in lines)
                {
                    if(!line.visible || ((line.start+line.end)*.5-renderCamera.Position).Length()>75+line.Routed.Length*.5) continue;

                    if(line.showPayout && (line.start-camera.Position).Length()<27)
                        line.reel.Panel(ui,line.face,false,Math.Clamp(1-(double)line.Routed.Length/line.hose.Length,0,1));
                    view.Draw(ui,line.start,BackpackRenderRoute(line),line.nozzle.Size,line.reel.DetailBegin,line.reel.DetailEnd,line.face.Heavy);
                }

            }
        }
        catch (Exception ex) { if (!renderError) Log(ex.ToString()); renderError = true; }
    }

    private bool renderError;
    public void Dispose()
    {
        highlight=null;selectedEnd=null;SyncGlow(null);
        HidePrompt();
        lock(gate)
        {
            if(suitSinks.Count>0)StopSupply(server);
        }
        foreach (var hook in hooks.AsEnumerable().Reverse()) hook.Dispose();
        hooks.Clear();
    }
}











