using Keen.VRage.Core;
using Keen.VRage.Library.Utils;
using Keen.Game2.Simulation.WorldObjects.CubeGrids.ResourceDistribution.Resources;
using Keen.VRage.Core.Model;
using Keen.VRage.Core.Game.Data;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks.MechanicalBlocks;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks.ResourceDistribution.Conveyors;
using Keen.Game2.Simulation.WorldObjects.CubeGrids.ResourceDistribution.Conveyors;
using Keen.VRage.DCS.Components;
using Keen.VRage.Library.Mathematics;

namespace SentryHose;

internal sealed record Port(ConveyorComponent Conveyor,ModelDummy? Face=null)
{
    private static readonly Guid Compact = new("3e9a2add-3ee2-5ea5-9408-873638683fea");
    private static readonly Guid Industrial = new("0545efc7-5425-57d1-8ddd-ab2d9bcabb86");
    private static readonly Guid HeavyId = new("fd45fa8e-625b-55eb-a9e7-0d803b027a2e");
    static Guid BlockId(Entity entity)=>entity.TryGet<CubeBlockComponent>() is {} block?
        (Guid)typeof(CubeBlockDefinition).GetProperty("Guid")!.GetValue(block.Definition)!:Guid.Empty;
    internal static IEnumerable<ModelDummy> Dummies(ConveyorComponent pipe){
        var model=typeof(ConveyorComponent).GetField("Model")!.GetValue(pipe);
        if(model==null)return Array.Empty<ModelDummy>();
        var def=model.GetType().GetField("Definition")!.GetValue(model)!;
        return (IEnumerable<ModelDummy>)def.GetType().GetProperty("Dummies")!.GetValue(def)!;
    }
    internal bool Heavy => Face==null && BlockId(Entity)==HeavyId;
    internal bool Fits(Port target) => !target.Reel && (Heavy ? target.Face==null && !target.Small : target.Small);
    internal static bool IsReel(Entity entity) =>
        BlockId(entity) is Guid id && (id == Compact || id == Industrial || id == HeavyId);
    internal Entity Entity=>Conveyor.Entity;
    // Only the primary, circular face is a mechanical connector.
    internal ConnectorComponent Socket=>Entity.Get<ConnectorComponent>();
    internal bool Registered => Entity is {CompositionData:not null} entity &&
        entity.TryGet<ConveyorComponent>()==Conveyor && Conveyor.Block is {IsDestroyed:false,Grid:not null} &&
        Conveyor.IsRegistered && Conveyor.ConveyorSystem!=null &&
        (Face!=null || entity.TryGet<ConnectorComponent>()!=null);
    internal bool Reel => Face==null && IsReel(Entity);
    internal int Capacity=>Frame.Socket(this).Size<1?25:150;
    internal bool Small=>!Reel && Frame.Socket(this).Size==.5;
    internal Vector3D Position => Frame.Socket(this).Origin;
    internal ConveyorSystemComponent System => Conveyor.ConveyorSystem;

    internal static Port? From(Entity entity)
    {
        if(entity.TryGet<ConnectorComponent>()==null || entity.TryGet<MechanicalConveyorComponent>() is not {} pipe)return null;
        var port=new Port(pipe.Conveyor);
        return port.Registered ? port : null;
    }

    internal static Port? Surface(Entity entity,ModelDummy dummy)
    {
        if(entity.TryGet<ConveyorComponent>() is not {IsRegistered:true} conveyor)return null;
        var cfg=conveyor.ConveyorSystem.Configuration;
        if(!cfg.PipeableDummies.Contains(dummy.Type) && !cfg.InteractableDummies.Contains(dummy.Type))return null;
        if(entity.TryGet<ConnectorComponent>()!=null && dummy.Name?.Contains("Front",StringComparison.OrdinalIgnoreCase)==true)return From(entity);
        return new Port(conveyor,dummy);
    }
    internal static IEnumerable<Port> Faces(Entity entity)
    {
        if(entity.TryGet<ConveyorComponent>() is not {IsRegistered:true} c)yield break;
        foreach(var dummy in Dummies(c))
            if(Surface(entity,dummy) is {Face:not null} port)yield return port;
    }
    internal int Node
    {
        get
        {
            if(Face==null)
                return System.ConveyorGraph.TryGetNodeIndex(Conveyor.DEntity,Entity.Get<MechanicalConveyorComponent>().Definition.SubgraphNodeId,out var n)?n:-1;
            if(!Conveyor.IsConveyorLine)
                return ConveyorElementTranslator.TryGetSubgraphNodeIdFromDummy(Face,Entity,out var sub) &&
                    System.ConveyorGraph.TryGetNodeIndex(Conveyor.DEntity,sub,out var index)?index:-1;
            // A straight or elbow has no graph node of its own. Trace its other
            // opening to the first live node on that line.
            foreach(var exit in Dummies(Conveyor))
            {
                if(exit.Name==Face.Name || !System.Configuration.PipeableDummies.Contains(exit.Type))continue;
                var t=Conveyor.Data.Get<RelativeTransform>()*exit.Transform.Transform;
                if(ConveyorElementTranslator.GetConveyorPath(Entity,Conveyor.Block.Grid,t.Position,t.Orientation.GetForward(),exit.Scale,
                    out _,out var edge,out var support,out var other,out var enabled) && enabled &&
                    (support==null || !support.Value.IsValid || other.Get<ConveyorComponent>().IsSupportingFractureAlive(support.Value)) &&
                    System.ConveyorGraph.TryGetNodeIndex(other.DEntity,ConveyorElementTranslator.GetSubgraphNodeIdFromOutsideEdgeId(other,edge),out var node))return node;
            }
            return -1;
        }
    }
    internal bool Usable => Registered && Conveyor.Block.BuildProgress>=Conveyor.Block.Definition.MinFunctionalBuildProgress &&
        (Face==null ? Socket.HasAllPivotFractures() : Face.SupportingFracture is not {} f || !f.IsValid || Conveyor.IsSupportingFractureAlive(f));

    private static readonly StringId Electricity=StringId.Get("ResourceElectricity");
    internal bool Powered
    {
        get
        {
            if(!Usable)return false;
            var grid=Conveyor.Block.Grid;
            if(!grid.GridIsTurnedOn)return false;
            if(Entity.TryGet<PowerableBlockComponent>() is {} block)
            {
                if(!block.Enabled || !block.Supplied || !block.Functional)return false;
                if(block.Definition.ConsumedResource.HasValue)return true;
            }
            // Passive hatches have no independent power sink.
            return Keen.Game2.Simulation.GameFeatureConfig.InfiniteResources ||
                grid.Entity.TryGet<ResourceDistributorComponent>()?.TryGetResourceStats(Electricity) is {} stats &&
                stats.AvailableResources>0;
        }
    }

    internal bool Free => Usable && (Face!=null || (!Socket.IsConnected && Socket.ConnectedEntity==null)) &&
        Node is int node && node>=0 && System.ConveyorGraph.TryGetLinkedConveyorSystem(node)==null;
}

// Each simulation owns its own graph. Resolve indices again after topology changes.
internal sealed record Bridge(Port A, Port B, Port? Supply=null)
{
    private Keen.VRage.DCS.Accessors.DEntity nodeOwner;
    private int linkedNode=-1;
    internal bool Contains(Entity entity) => A.Entity==entity || B.Entity==entity || !nodeOwner.IsEmpty && nodeOwner==entity.DEntity && B.Registered && entity.TryGet<ConveyorComponent>()?.ConveyorSystem==B.System;
    internal bool ReceiverPowered => (Supply??B).Powered;
    internal double Span => (A.Position - B.Position).Length();

    internal string? Refusal(int limit)
    {
        if(!A.Reel || B.Reel)return A.Heavy ? "Use a large docking connector" : "Use a 0.5 m port";
        if(A.System==B.System || A.Entity.Get<CubeBlockComponent>().Grid==B.Entity.Get<CubeBlockComponent>().Grid)
            return "Use a different grid";
        if(!A.Fits(B))return A.Heavy ? "Use a large docking connector" : "Use a 0.5 m port";
        if(!A.Usable || !B.Usable)return "Damaged or incomplete";
        if(!A.Powered)return "Power the hose reel";
        if(!ReceiverPowered)return "Power the receiver";
        if(B.Node<0)return "No conveyor network";
        if(!A.Free || !B.Free)return "Port already in use";
        if(Span>limit)return $"Out of reach by {Span-limit:0.0} m";
        return null;
    }

    internal bool Attach(int limit)
    {
        if(Refusal(limit)!=null)return false;
        int node=B.Node;
        if(!ConveyorSystemComponent.TryLinkConveyors(A.System,A.Node,B.System,node))return false;
        linkedNode=node;
        nodeOwner=B.System.ConveyorGraph.GetNode(node).Owner;
        return true;
    }

    internal bool Reaches(Port from,Port to)
    {
        if (!Linked) return false;
        foreach (var inventory in ConveyorSystemComponent.IterateReachableInventories(from.Node,from.System,null))
            if (to.System.IsInventoryRegistered(inventory)) return true;
        return false;
    }

    internal bool Linked => A.Registered && B.Registered && A.System!=B.System && PointsTo(A, B) && PointsTo(B, A);

    private static bool PointsTo(Port from, Port to)
    {
        if (from.Node < 0 || to.Node < 0) return false;
        var graph = from.System.ConveyorGraph;
        var decoration = graph.GetNode(from.Node).LinkDecoration;
        if (!decoration.HasValue) return false;
        var link = graph.GetLink(decoration.Value);
        return link.OtherSystem == to.System && link.OtherNodeId == to.Node;
    }

    internal void Release()
    {
        // The middle of a conveyor line may have been removed. The graph
        // link is still owned by the original node even if it is no longer reachable.
        if(linkedNode<0 || !A.Registered || !B.Registered || A.Node<0)return;
        var graph=A.System.ConveyorGraph;
        if(graph.GetNode(A.Node).LinkDecoration is not {} id)return;
        var link=graph.GetLink(id);
        if(link.OtherSystem==B.System && link.OtherNodeId==linkedNode)
            ConveyorSystemComponent.TryUnlinkConveyors(A.System,A.Node,B.System,linkedNode);
        linkedNode=-1;
    }
}
