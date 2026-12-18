using System.Reflection;
using Keen.Game2.Client.GameSystems.Interaction;
using Keen.Game2.Client.WorldObjects.Shared;
using Keen.Game2.Client.WorldObjects.Character;
using Keen.VRage.Core.Model;
using Keen.VRage.Library.Utils;
using Selection=Keen.Game2.Client.WorldObjects.Shared.PlayerKeybindsInputHandlerDefinition;
using Keen.VRage.Animation.Client.Animator;
using Keen.VRage.Library.Extensions;
using Keen.VRage.Library.Mathematics;
using Keen.Game2.Simulation.WorldObjects.Movement;
using Keen.Game2.Client.UI.HUD.Notification;
using Keen.VRage.Library.Localization;
using Keen.VRage.Core.Game.Components;
using System.Runtime.CompilerServices;
using Keen.Game2.Client.UI.InGame;
using Keen.Game2.Client.UI.TerminalScreen;
using Keen.Game2.Simulation.StreamedUI.Terminal;
using Keen.Game2.Simulation.StreamedUI.Terminal.Inventories;
using Keen.Game2.Simulation.WorldObjects.Characters;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks.ResourceDistribution.Conveyors;
using Keen.VRage.Core;
using Keen.VRage.Core.Game.Data;
using Keen.VRage.Core.Game.Systems;
using Keen.VRage.DCS.Components;
using MonoMod.RuntimeDetour;

namespace SentryHose;

public sealed partial class HosePlugin
{
    private static WorldTransform GripView(CharacterComponent body,WorldTransform view)
    {
        var transform=body.Entity.Data.GetWorldTransform();
        var frame=Frame.At(transform,1);
        var eye=frame.Origin+frame.Up*body.EyeHeight;
        if((view.Position-eye).Length()<.35)return view;
        var pitch=body.Entity.Data.TryGet<LookOffsetData>(out var look)?look.PitchOffset:0;
        var forward=frame.Out*Math.Cos(pitch)+frame.Up*Math.Sin(pitch);
        var up=frame.Up*Math.Cos(pitch)-frame.Out*Math.Sin(pitch);
        return new(eye,Quaternion.CreateFromForwardUp((Vector3)forward,(Vector3)up));
    }

    private static Frame BackpackPose(CharacterComponent body)
    {
        var transform=body.Entity.Data.GetWorldTransform();
        var frame=Frame.At(transform,Frame.HoseSize);
        var (_,anim)=body.Entity.GetClosestParentOrSelfWith<IRiggedAnimator>();
        if(anim?.Skeleton.TryGetBone("BackPack_M") is {} root &&
           anim.Skeleton.TryGetBone("BackPackEnd_M") is {} end)
        {
            var pose=anim.GetPose();
            var origin=pose.GetAbsolute(root.Index).Translation;
            var axis=pose.GetAbsolute(end.Index).Translation-origin;
            if(axis.LengthSquared()>.01f)
            {
                var socket=WorldTransform.Transform((Vector3D)origin,transform);
                var rear=WorldTransform.Transform((Vector3D)(origin+axis),transform)-socket;
                rear/=rear.Length();
                return frame.Along(rear,-frame.Up) with {Origin=socket+rear*(.305+Frame.HoseSize*.119)};
            }
        }
        return new(frame.Origin+frame.Up*(body.EyeHeight-.42)-frame.Out*(.47+Frame.HoseSize*.119),
            -frame.Right,-frame.Out,-frame.Up,Frame.HoseSize);
    }

    // Sweep around the right shoulder in both directions. Follow translation
    // during the handoff so moving players don't leave the fitting behind.
    private const int ShoulderExtraMs=152;
    private const int BackpackDuration=ShoulderExtraMs+Hose.LockCompleteMs;
    private void BeginBackpackMotion(CharacterComponent body)
    {
        if(current.backpackTransition)
        {
            // A second press reverses the unfinished motion at its current pose.
            var now=Environment.TickCount64;
            transitionStart=now-(BackpackDuration-Math.Clamp(now-transitionStart,0,BackpackDuration));
            return;
        }
        BeginPickup(nozzle);
        current.backpackTransition=true;
        current.transitionBody=body.Entity.Data.GetWorldTransform().Position;
    }

    private Frame BackpackMotion(Frame target)
    {
        if(!current.backpackTransition || localBody==null)return target;
        var body=Frame.At(localBody.Entity.Data.GetWorldTransform(),1);
        // Allow extra travel around the shoulder, then use the connector's
        // axial seat and twist. Run the same stages backwards to unlock.
        double elapsed=Environment.TickCount64-transitionStart;
        if(elapsed>=BackpackDuration){current.backpackTransition=false;return target;}
        bool attaching=hose.Phase==HosePhase.Backpack;
        double clock=(attaching?elapsed:BackpackDuration-elapsed)-ShoulderExtraMs;
        double t=Hose.Rewind((clock+ShoulderExtraMs)/(258+ShoulderExtraMs));
        var pack=attaching?target:BackpackPose(localBody);
        var socket=BackpackSeat(pack,clock);
        if(!attaching)transitionFrom=target with {Origin=target.Origin-(body.Origin-current.transitionBody)};
        var hand=attaching?transitionFrom with {Origin=transitionFrom.Origin+(body.Origin-current.transitionBody)}:target;
        var pose=Frame.Blend(hand,socket,t);
        double arc=4*t*(1-t);
        return pose with {Origin=pose.Origin+(-body.Right*.56+body.Up*.18)*arc};
    }

    private static Frame BackpackSeat(Frame pack,double clock) =>
        pack.Roll(Hose.LockRotation(clock)-Hose.LockAngle) with {
            Origin=pack.Origin+pack.Up*(.125*(1-Hose.SeatProgress(clock)))
        };

    // Simulation runs before character movement. Sample the finished pose
    // again for submission, keeping the collision route untouched.
    private readonly Route backpackDraw=new();
    private Route BackpackRenderRoute(Line line)
    {
        var path=line.Routed;
        if(line.hose.Phase!=HosePhase.Backpack ||
           line.wearer==null || line.wearer!=localBody || line.obstructed!=0 ||
           line.held is not {} port || path.Path.Count<2 || client==null)return line.reel.Surface;
        var clock=Environment.TickCount64-line.transitionStart-ShoulderExtraMs;
        if(line.backpackTransition && clock<258)return line.reel.Surface;
        var pose=BackpackSeat(BackpackPose(line.wearer),clock);
        var tip=HoseView.Local(pose.Point(0,Frame.Tail,0)-line.start);
        if((tip-path.Path[^1]).LengthSquared()>.36f)return line.reel.Surface;
        backpackDraw.Clear();
        if(!backpackDraw.Follow(path.Path,tip,0))return line.reel.Surface;
        var contracts=client.Get<Keen.VRage.Render.Contracts.RenderContracts>();
        var model=port.Entity.Get<Keen.Game2.Simulation.WorldObjects.CubeBlocks.Models.BlockModelComponent>();
        line.reel.Rubber(contracts,model,line.face,backpackDraw,line.start,renderCamera.Position,pose.Up);
        line.reel.Move(contracts,pose,model,line.face,backpackDraw.Length);
        return line.reel.Surface;
    }

    private void BackpackNotice(string text)
    {
        Say(text);
        try
        {
            localBody?.Entity.GetSession<InGameUI>().ShowNotification(HudNotification.CreateTextNotification(
                default,LocKey.FromString(text),NotificationPriority.Normal,NotificationType.Info));
        }
        catch(Exception error){Log("Backpack notification unavailable: "+error.Message);}
    }

    private bool ToggleBackpack(Session world,CharacterComponent body)
    {
        var worn=lines.Find(l=>l.hose.Phase==HosePhase.Backpack);
        if(hose.Phase==HosePhase.Carrying && held is {} reelPort)
        {
            if(reelPort.Heavy){BackpackNotice(HeavyBackpackNotice);return true;}
            if(worn!=null){BackpackNotice("Backpack already connected");return true;}
            if(!reelPort.Powered){BackpackNotice("Power the hose reel");return true;}
            var target=BackpackPose(body);
            var clear=CanRouteTo(reelPort,target,true,backpack:true);
            if(!hose.Wear(preview.route.Length,reelPort.Powered,clear,reelPort.Heavy))
            {
                BackpackNotice("Backpack out of reach or hose path blocked");
                return true;
            }
            BeginBackpackMotion(body);
            current.wearer=body;
            current.shoulder=default;
            current.eased.Clear();
            current.nextProbe=0;
            carryingInput=captureUse=false;
            UpdatePose();
            Sound(held,"Connector");
            if(hose.Phase==HosePhase.Backpack)BackpackNotice($"Backpack connected | {config.Backpack} to unclip");
            return true;
        }
        if(worn==null || lines.Exists(l=>l.resumeCarry))return false;
        current=worn;
        EmptyHand(world,body.Entity);
        BeginBackpackMotion(body);
        hose.Unclip();
        current.wearer=null;
        Sound(held,"Connector");
        BackpackNotice("Hose in hand");
        return true;
    }

    // Only the two inventory panes use the reel. Other terminal tabs, nearby
    // block interactions and the game's own transfer checks remain unchanged.
    private readonly ConditionalWeakTable<TerminalInventoryInteraction,Line> backpackViews=new();
    private void InstallBackpack()
    {
        hooks.Add(new Hook(typeof(TerminalControllerSessionComponent).GetMethod("ToggleTerminal")!,ToggleInventory));
        hooks.Add(new Hook(typeof(TerminalInventoryInteraction).GetConstructors().Single(),OpenBackpack));
        hooks.Add(new Hook(typeof(TerminalScreenViewModel).GetMethod("Update",BindingFlags.NonPublic|BindingFlags.Instance)!,CheckBackpack));
    }

    private Line? BackpackLink(Entity? player) =>
        localBody?.Entity is {} character && player==character
            ? lines.Find(l=>l.hose.Phase==HosePhase.Backpack && l.wearer==localBody && l.held is {Powered:true,Free:true})
            : null;

    private delegate Keen.VRage.Library.Threading.Task<IObservableDisposable?> ToggleScreen(TerminalControllerSessionComponent self,
        Selection.IScreenSelection? screen,Entity target,Entity? interactor,ModelDummy? dummy);

    private Keen.VRage.Library.Threading.Task<IObservableDisposable?> ToggleInventory(ToggleScreen original,TerminalControllerSessionComponent self,
        Selection.IScreenSelection? screen,Entity target,Entity? interactor,ModelDummy? dummy)
    {
        // Redirect before the native toggle tests the selected tab, so pressing
        // inventory again closes it. Keep the character as the terminal target.
        if(target==interactor && screen is Selection.CharacterScreenSelection {Panel:CharacterScreenMode.Character})
        {
            lock(gate)
                if(BackpackLink(target)!=null)
                    screen=new Selection.GridScreenSelection {Panel=GridScreenMode.Inventory};
        }
        return original(self,screen,target,interactor,dummy);
    }

    private delegate void CreateInventory(TerminalInventoryInteraction self,InGameUI ui,ITerminalInventory system,
        Entity? player,Entity? root,InteractionInfo info,object lifetime);
    private void OpenBackpack(CreateInventory original,TerminalInventoryInteraction self,InGameUI ui,
        ITerminalInventory system,Entity? player,Entity? root,InteractionInfo info,object lifetime)
    {
        lock(gate)
        {
            if(player is {} character && root==character && BackpackLink(character) is {held:{} port} line)
            {
                root=port.Conveyor.Block.Grid.Entity;
                info=new InteractionInfo {
                    InteractorEntity=character, InteractedEntity=port.Entity,
                    ConveyorSubgraphId=port.Entity.Get<MechanicalConveyorComponent>().Definition.SubgraphNodeId
                };
                backpackViews.Add(self,line);
            }
        }
        original(self,ui,system,player,root,info,lifetime);
    }

    private void CheckBackpack(Action<TerminalScreenViewModel> original,TerminalScreenViewModel screen)
    {
        if(backpackViews.TryGetValue(screen.InventoryInteraction,out var line))
        {
            bool valid;
            lock(gate)valid=lines.Contains(line) && line.hose.Phase==HosePhase.Backpack &&
                line.wearer==localBody && line.held?.Entity==screen.InventoryInteraction.InteractionInfo.InteractedEntity.Value;
            if(!valid){screen.Close();return;}
        }
        original(screen);
    }
}
