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
using MonoMod.RuntimeDetour;

namespace SentryHose;

public sealed partial class HosePlugin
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
    private IDisposable TrackHover(Func<UseTerminalAction,IDisposable> original,UseTerminalAction action)
    {
        var result=original(action);
        hover=action;
        return result;
    }
    private void RestoreInventory()
    {
        if(borrowed==null)return;
        borrowed.Title=originalTitle!;
        borrowed.Text=originalText!;
        borrowed.Subtext=originalSubtext;
        borrowed=null;
    }
    private bool UseNative(Entity entity,string title,string text,string? warning=null)
    {
        if(hover?.Entity!=entity || terminalHint?.GetValue(hover) is not InteractionHintScreenViewModel native)return false;
        if(native!=borrowed)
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
        if(prompt==null || prompt.IsSuppressed)
        {
            HidePrompt();
            promptLease=entity.GetSession<InGameUI>().CreateInteractionHint(text,out prompt);
        }
        anchor.Transform.Transform=new RelativeTransform((Vector3)WorldTransform.TransformInv(point,entity.Data.GetWorldTransform()));
        anchor.Scale=Vector3.One*(float)(radius*2);
        prompt.SetTarget(entity,anchor,Vector3.Zero);
        prompt.Title=warning??title;
        prompt.Text=text;
        prompt.Subtext=warning==null?null:title;
        prompted=true;
        useTarget=entity;
    }
    private void UseInsteadOfInventory(Action<UseTerminalAction> original,UseTerminalAction action)
    {
        if(captureUse && (action.Entity==useTarget || carryingInput) && config.Grab=="F")
        {
            Interlocked.Exchange(ref pendingUse,1);
            return;
        }
        original(action);
    }
    private void EmptyHand(Session world,Entity? character)
    {
        var tools=character?.TryGet<ToolsComponent>();
        var bar=world.Get<PlayerToolbarStateSessionComponent>();
        int page=bar.Selection.ToolbarIndexIndex;
        if(page>=0 && page<bar.Tiles.Count)
        {
            var slots=bar.Tiles[page];
            for(int i=0;i<slots.Count;i++)
                if(slots[i] is DeselectTile)
                {
                    bar.Selection=new ToolbarSelection(page,i);
                    return;
                }
        }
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
            if(Math.Abs(Vector3D.Dot(local,frame.Right))>.224 || Math.Abs(Vector3D.Dot(local,frame.Up))>.224)continue;
            result=p;
            best=distance;
        }
        if(result!=null && held!=null && PhysicsField?.GetValue(held.Socket) is Keen.VRage.Physics.IPhysics physics &&
            Sweep(physics,camera.Position,ray*best,.009)*best<best-.085)return null;
        return result;
    }

    private Port? Detected(Entity? character)
    {
        if(hover!=null && terminalHint?.GetValue(hover)==null)hover=null;
        if(hover!=null)return Port.Surface(hover.Entity,hover.ModelDummy)??Port.From(hover.Entity);
        if(character?.TryGet<InteractorEntityComponent>() is {} interactor &&
            useAction?.GetValue(interactor) is UseAction action)
            return Port.Surface(action.Entity,action.ModelDummy)??Port.From(action.Entity);
        return null;
    }
}
