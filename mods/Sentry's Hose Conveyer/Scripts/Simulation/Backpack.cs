using System.Reflection;
using Keen.Game2.Client.GameSystems.Interaction;
using Keen.Game2.Client.WorldObjects.Shared;
using Keen.Game2.Client.WorldObjects.Character;
using Keen.VRage.Core.Model;
using Keen.VRage.Library.Utils;
using Selection=Keen.Game2.Client.WorldObjects.Shared.PlayerKeybindsInputHandlerDefinition;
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

namespace SentryHose;

public sealed partial class HoseSystem
{
    private static WorldTransform GripView(CharacterComponent body,WorldTransform view)
    {
        var transform=body.Entity.Data.GetWorldTransform();
        var frame=Frame.At(transform,1);
        var eye=frame.Origin+frame.Up*body.EyeHeight;
        if((view.Position-eye).Length() < 0.35)return view;
        var pitch=body.Entity.Data.TryGet<LookOffsetData>(out var look)?look.PitchOffset:0;
        var forward=frame.Out*Math.Cos(pitch)+frame.Up*Math.Sin(pitch);
        var up=frame.Up*Math.Cos(pitch)-frame.Out*Math.Sin(pitch);
        return new(eye,Quaternion.CreateFromForwardUp((Vector3)forward,(Vector3)up));
    }

    private static Frame BackpackPose(CharacterComponent body)
    {
        var transform=body.Entity.Data.GetWorldTransform();
        var frame=Frame.At(transform,Frame.HoseSize);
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
        if((tip-path.Path[^1]).LengthSquared() > 0.36f)return line.reel.Surface;
        backpackDraw.Clear();
        if(!backpackDraw.Follow(path.Path,tip,0))return line.reel.Surface;
        var contracts=Graphics(client);
        var model=RenderContracts.Block(port.Entity)!;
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
}
