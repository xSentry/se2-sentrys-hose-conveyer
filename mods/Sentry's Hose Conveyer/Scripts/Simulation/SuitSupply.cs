using System.Reflection;
using Keen.Game2.Simulation.WorldObjects.Characters;
using Keen.Game2.Simulation.WorldObjects.Characters.Stats;
using Keen.Game2.Simulation.WorldObjects.CubeGrids.ResourceDistribution.Resources;
using Keen.Game2.Simulation.WorldObjects.Shared;
using Keen.VRage.Core.Game.Systems;
using Keen.VRage.DCS.Accessors;
using Keen.VRage.DCS.Components;
using Keen.VRage.Library.Mathematics;
using Keen.VRage.Multiplayer.Replications.FailureStrategies;
using Keen.VRage.Multiplayer.Replications.InProcess;

namespace SentryHose;

public sealed partial class HoseSystem
{
    // One wearable hose per local player. Keep our consumers separate from
    // the seat's own sinks so sitting down can never steal or duplicate them.
    private sealed record SuitSink(CharacterChargeStatFromSeatResourceDefinition Definition, DEntityContext Node);
    private readonly List<SuitSink> suitSinks=[];
    private Entity? supplyReel, supplyWearer;
    private ReplayContext? hostReplay;
    private bool supplyFailed;
    private static readonly FieldInfo ChargeDefinition=typeof(CharacterChargeStatFromSeatResourceComponent)
        .GetField("_definition",BindingFlags.NonPublic|BindingFlags.Instance)!;

    private void StopSupply(Session? world)
    {
        StopWelding();
        weldFailed=false;
        if(world!=null)
            foreach(var sink in suitSinks)
                if(world.Scene.IsEntityAlive(sink.Node.Entity))
                    world.MarkEntityForClose(sink.Node.Entity);
        suitSinks.Clear();
        supplyReel=supplyWearer=null;
    }

    private Entity? ServerCopy(Session world,Entity clientEntity)
    {
        // Use the host's replication map. Nearby characters and adjacent
        // reels can occupy nearly identical positions on moving grids.
        if(hostReplay==null)
            foreach(var component in world.SessionComponents.Components)
                if(component.GetType().GetProperty("ReplayContext")?.GetValue(component) is ReplayContext replay)
                {
                    hostReplay=replay;
                    break;
                }
        bool skip=false;
        return hostReplay?.TranslateObject(clientEntity,ReplicationFailureStrategy.NullOnAnyFail,ref skip) as Entity;
    }

    private static FixedPoint SupplyRate(FixedPoint maximum,float missing) =>
        missing<=0 ? FixedPoint.Zero : FixedPoint.Min(maximum,ResourceUnit.FrameValueToFlowValue((FixedPoint)missing));

    private static float SupplyAmount(FixedPoint delivered) =>
        delivered>0 ? (float)ResourceUnit.FlowValueToFrameValue(delivered) : 0f;

    private void UpdateSupply(Session world)
    {
        var line=lines.Find(l=>l.hose.Phase==HosePhase.Backpack);
        if(line==null || line.wearer==null || line.held==null || line.wearer!=localBody ||
           line.backpackTransition || line.obstructed!=0 || line.overstretched!=0)
        {
            StopSupply(world);
            supplyFailed=false;
            return;
        }
        if(supplyFailed)return;
        try
        {
            var wearer=ServerCopy(world,line.wearer.Entity);
            var reel=ServerCopy(world,line.held.Entity);
            if(wearer!=supplyWearer || reel!=supplyReel)StopSupply(world);
            if(wearer==null || reel==null || !world.IsEntityInScene(wearer) || !world.IsEntityInScene(reel) ||
               wearer.TryGet<CharacterLifeComponent>()?.IsAlive!=true ||
               wearer.TryGet<SeatableComponent>()?.CurrentSeat!=null ||
               wearer.TryGet<StatCollectionComponent>() is not {} stats ||
               Port.From(reel) is not {Reel:true,Powered:true,Free:true} port)
            {
                StopSupply(world);
                return;
            }

            UpdateWelding(wearer,port);

            // Same definitions, adaptive flow, priority and 60 Hz units as
            // CharacterChargeStatFromSeatResourceComponent. Pay only for
            // missing capacity and apply only the previous tick's actual flow.
            if(supplyWearer==null)
            {
                supplyWearer=wearer;
                supplyReel=reel;
                foreach(var component in wearer.Components)
                {
                    if(component is not CharacterChargeStatFromSeatResourceComponent)continue;
                    var def=(CharacterChargeStatFromSeatResourceDefinition)ChargeDefinition.GetValue(component)!;
                    var node=ResourceNode.CreateConsumer(def.ConsumedResourceType.Name,Rate(def),
                        def.ConsumptionPriority.Priority,ResourceFlowType.Adaptive).AttachTo(reel);
                    suitSinks.Add(new(def,node));
                }
                if(suitSinks.Count==0)throw new InvalidOperationException("No seat charging definitions on wearer");
                Log($"Backpack supply connected with {suitSinks.Count} native resources");
                return;
            }
            foreach(var (def,node) in suitSinks)
            {
                if(!world.Scene.IsEntityAlive(node.Entity)){StopSupply(world);return;}
                if(node.TryGet<ResourceFlow>(out var flow) && flow.CurrentFlow>0)
                    stats.TryUpdateValue(def.ChargingStat,SupplyAmount(flow.CurrentFlow));
                var rate=Rate(def);
                var consumer=node.Get<ResourceNode>();
                if(consumer.MaxResourcesIn!=rate)
                {
                    consumer.MaxResourcesIn=rate;
                    node.Set(consumer);
                }
            }
            FixedPoint Rate(CharacterChargeStatFromSeatResourceDefinition def) =>
                SupplyRate(def.MaxChargingRate,stats.GetStat(def.ChargingStat).MissingAmount);
        }
        catch(Exception error)
        {
            supplyFailed=true;
            Log("Backpack supply stopped: "+error);
            StopSupply(world);
        }
    }
}
