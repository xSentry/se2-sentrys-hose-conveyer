using Keen.Game2.Client.GameSystems.Interaction;
using Keen.Game2.Simulation.GameSystems.Toolbars;
using Keen.Game2.Client.UI.InGame;
using Keen.Game2.Client.UI.HUD.Interaction;
using Keen.Game2.Client.UI.HUD.Toolbar.ToolbarState;
using Keen.Game2.Simulation.WorldObjects.Characters;
using Keen.VRage.Core;
using Keen.VRage.Core.Game.Components;
using Keen.VRage.Core.Game.Data;
using Keen.VRage.Core.Game.Systems;
using Keen.VRage.Core.Model;
using Keen.VRage.DCS.Components;
using Keen.VRage.Library.Reflection.DependencyInjections;
using Keen.VRage.Library.Mathematics;
using System.Reflection;

namespace SentryHose;

public sealed partial class HoseSystem
{
    private IDisposable? promptLease;
    private InteractionHintScreenViewModel? prompt;
    private readonly ModelDummy anchor=new();
    private Entity? useTarget;
    private bool prompted;
    private int pendingUse;
    private static readonly FieldInfo? useAction=typeof(InteractorEntityComponent).GetField("_useAction",BindingFlags.Instance|BindingFlags.NonPublic);

    private static readonly FieldInfo? terminalHint=typeof(UseTerminalAction).GetField("_hint",BindingFlags.Instance|BindingFlags.NonPublic);
    private UseTerminalAction? hover;
    private InteractionHintScreenViewModel? borrowed;
    private string? originalTitle,originalText,originalSubtext;
    private void RestoreInventory()
    {
        if(borrowed is null)return;
        borrowed.Title=originalTitle!;
        borrowed.Text=originalText!;
        borrowed.Subtext=originalSubtext;
        borrowed=null;
    }
    private bool UseNative(Entity entity,string title,string text,string? warning=null)
    {
        if(hover?.Entity!=entity || terminalHint?.GetValue(hover) is not InteractionHintScreenViewModel native)return false;
        if(!ReferenceEquals(native,borrowed))
        {
            HidePrompt();
            borrowed=native;
            originalTitle=native.Title;
            originalText=native.Text;
            originalSubtext=native.Subtext;
        }
        native.Title=warning??title;
        native.Text=text;
        native.Subtext=warning==null?null:title;
        prompted=true;
        useTarget=entity;
        return true;
    }
    private void HidePrompt()
    {
        RestoreInventory();
        promptLease?.Dispose();
        promptLease=null;
        prompt=null;
        useTarget=null;
    }
    private void ShowPrompt(Port port,Vector3D point,double radius,string title,string text,string? warning=null)
    {
        var entity=port.Entity;
        RestoreInventory();
        if(prompt is null || prompt.IsSuppressed)
        {
            HidePrompt();
            promptLease=entity.GetSession<InGameUI>().CreateInteractionHint(text,out prompt);
        }
        anchor.Transform.Transform=new RelativeTransform((Vector3)WorldTransform.TransformInv(point,entity.Data.GetWorldTransform()));
        anchor.Scale=Vector3.One*(float)(radius*2);
        typeof(InteractionHintScreenViewModel).GetMethod("SetTarget")!.Invoke(prompt,new object[]{entity,anchor,Vector3.Zero});
        prompt.Title=warning??title;
        prompt.Text=text;
        prompt.Subtext=warning==null?null:title;
        prompted=true;
        useTarget=entity;
    }
    private void EmptyHand(Session world,Entity? character)
    {
        var tools=character?.TryGet<ToolsComponent>();
        var bar=world.Get<PlayerToolbarStateSessionComponent>();

        bar.DeactivateSelection();
        if(tools?.CurrentTool!=null) _=tools.RequestDequipTool();
    }
    private readonly List<Port> nearbyFaces=[];
    private long nextFaceRefresh;
    private Port? AimedSurface(Session world)
    {
        if(held?.Heavy==true)return null;
        if(Environment.TickCount64>=nextFaceRefresh)
        {
            nextFaceRefresh=Environment.TickCount64+350;
            nearbyFaces.Clear();
            foreach(var e in world.GetEntitiesOfType<Keen.Game2.Simulation.WorldObjects.CubeBlocks.ResourceDistribution.Conveyors.ConveyorComponent>())
                if((e.Data.GetWorldTransform().Position-camera.Position).Length()<16)
                    nearbyFaces.AddRange(Port.Faces(e));
        }
        var ray=Frame.At(camera,1).Out;
        double best=4;
        Port? result=null;
        foreach(var p in nearbyFaces)
        {
            if(!p.Registered || !world.Entities.Contains(p.Entity) || !p.Small)continue;
            var frame=Frame.Socket(p);
            double cosine=Vector3D.Dot(frame.Out,ray);
            if(cosine>-.12)continue;
            var offset=frame.Origin-camera.Position;
            double distance=Vector3D.Dot(offset,frame.Out)/cosine;
            if(distance<=0 || distance>=best)continue;
            var local=offset-ray*distance;
            if(Math.Abs(Vector3D.Dot(local,frame.Right)) > 0.224 || Math.Abs(Vector3D.Dot(local,frame.Up)) > 0.224)continue;
            result=p;
            best=distance;
        }
        if(result!=null && held!=null && PhysicsField?.GetValue(held.Socket) is Keen.VRage.Physics.IPhysics physics &&
            Sweep(physics,camera.Position,ray*best,.009)*best<best-.085)return null;
        return result;
    }

    private Port? Detected(Entity? character)
    {
        hover=character?.TryGet<InteractorEntityComponent>() is {} c?useAction?.GetValue(c) as UseTerminalAction:null;
        if(hover!=null)
        {
            // Existing saves keep the original block name. Shorten only its stock
            // inventory hint, leaving player-assigned names and save data alone.
            var port=Port.Surface(hover.Entity,hover.ModelDummy)??Port.From(hover.Entity);
            if(port is {Heavy:true} && terminalHint?.GetValue(hover) is InteractionHintScreenViewModel hint &&
                hint.Title is "Heavy Hose Connector 1.5\u00a0m" or "Heavy Hose Connector 1.5 m")
                hint.Title="Heavy Hose Reel 1.5\u00a0m";
            return port;
        }
        if(character?.TryGet<InteractorEntityComponent>() is {} interactor &&
            useAction?.GetValue(interactor) is UseAction action)
            return Port.Surface(action.Entity,action.ModelDummy)??Port.From(action.Entity);
        return null;
    }
}
