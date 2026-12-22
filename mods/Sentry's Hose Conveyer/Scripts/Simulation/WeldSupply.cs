using System.Reflection;
using Keen.Game2.Simulation.WorldObjects.Characters;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks.Production.ItemConverters;
using Keen.Game2.Simulation.WorldObjects.CubeGrids.ResourceDistribution.Conveyors;
using Keen.Game2.Simulation.WorldObjects.Items;
using Keen.Game2.Simulation.WorldObjects.Tools;
using Keen.VRage.DCS.Components;
using Keen.VRage.Library.Mathematics;

namespace SentryHose;

public sealed partial class HoseSystem
{
    private WeldSupply? welding;
    private bool weldFailed;

    private void StopWelding()
    {
        var old=welding;
        welding=null;
        old?.Detach();
    }

    private void UpdateWelding(Entity wearer,Port port)
    {
        if(weldFailed)return;
        try
        {
            var tool=wearer.TryGet<ToolsComponent>()?.CurrentTool?.TryGet<IntegrityToolComponent>();
            if(welding?.Tool!=tool)StopWelding();
            if(tool==null || tool.Definition.IntegrityChange<=0)return;
            welding??=new WeldSupply(tool,config.PreferRaw);
            welding.Flush(port);
        }
        catch(Exception ex)
        {
            weldFailed=true;
            Log("Hose welding unavailable: "+ex);
            StopWelding();
        }
    }

    // The handheld welder asks its converter only after it has checked the
    // target, game rules, prepaid items and backpack. Copy the shortage here.
    // Inventory and queue writes belong on the host after simulation.
    private sealed class WeldSupply : IBackpackItemConverter
    {
        const BindingFlags Private=BindingFlags.Instance|BindingFlags.NonPublic;
        static readonly FieldInfo Converter=typeof(IntegrityToolComponent).GetField("_itemConverter",Private)!;
        internal readonly IntegrityToolComponent Tool;
        readonly IBackpackItemConverter original;
        readonly BackpackItemConverterDefinition? recipes;
        readonly InventoryComponent pack;
        readonly bool preferRaw;
        readonly Dictionary<ItemDefinition,FixedPoint> missing=[];
        readonly HashSet<InventoryComponent> sources=[];
        readonly List<ItemConverterComponent> machines=[];
        ItemDefinition? next, fallback;
        int cooldown;

        internal WeldSupply(IntegrityToolComponent tool,bool preferRaw)
        {
            Tool=tool;
            this.preferRaw=preferRaw;
            original=(IBackpackItemConverter)Converter.GetValue(tool)!;
            if(original==null)throw new InvalidOperationException("No backpack converter");
            if(original is BackpackItemConverterComponent native)
                recipes=(BackpackItemConverterDefinition?)typeof(BackpackItemConverterComponent)
                    .GetField("_definition",Private)?.GetValue(native);
            pack=(InventoryComponent)typeof(IntegrityToolComponent).GetProperty("Inventory",Private)!.GetValue(tool)!;
            Converter.SetValue(tool,this);
        }

        internal void Detach()
        {
            if(Converter.GetValue(Tool)==this)Converter.SetValue(Tool,original);
        }

        public bool IsCrafting=>original.IsCrafting;
        public Keen.VRage.Library.Threading.Task<bool> CraftRecipe(ItemRecipeDefinition recipe)=>original.CraftRecipe(recipe);
        public void StopItemConversion()=>original.StopItemConversion();

        public ItemRecipeDefinition? TryGetRecipe(ReadOnlySpan<ItemAmount> now,ReadOnlySpan<ItemAmount> all,bool outOfOrder)
        {
            if(now.IsEmpty)return original.TryGetRecipe(now,all,outOfOrder);
            var item=now[0].Item;
            // Don't wait on a grid job when the suit can already craft this.
            if(item==fallback || (recipes?.TryFindRecipeForItem(item) is {} local && HasInputs(local)))
            {
                var recipe=original.TryGetRecipe(now,all,false);
                if(recipe!=null)
                {
                    fallback=null;
                    cooldown=0;
                    return recipe;
                }
            }
            if(cooldown==0)
            {
                next??=item;
                foreach(var need in all)
                    if(need.Amount>0 && (!missing.TryGetValue(need.Item,out var n) || need.Amount>n))
                        missing[need.Item]=need.Amount;
                if(!missing.ContainsKey(item))missing[item]=now[0].Amount;
            }
            return null;
        }

        bool HasInputs(ItemRecipeDefinition recipe)
        {
            foreach(var input in recipe.Inputs)
                if(pack.CountItem(input.Item)<input.Amount)return false;
            return true;
        }

        internal void Flush(Port port)
        {
            if(cooldown>0)cooldown--;
            if(next==null)return;
            fallback=null;
            bool delivered=false;
            foreach(var (item,amount) in missing)
            {
                bool immediate=item==next;
                var stock=Scan(port,item);
                if(immediate && stock>0)
                {
                    delivered=Pull(item,FixedPoint.Min(amount,8))>0;
                    if(!delivered)fallback=item;
                }
                var deficit=amount-stock;
                if(deficit<=0)continue;
                var raw=recipes?.TryFindRecipeForItem(item);
                if(raw==null || !preferRaw)
                {
                    if(Produce(item,deficit))continue;
                }
                if(!immediate || stock>0)continue;
                if(raw==null || SupplyRaw(port,raw))fallback=item;
            }
            next=null;
            missing.Clear();
            cooldown=delivered?0:12;
        }

        // Bring in just one craft. The original converter still verifies and
        // consumes the ingredients and applies its normal crafting time.
        bool SupplyRaw(Port port,ItemRecipeDefinition raw)
        {
            bool waiting=false;
            foreach(var input in raw.Inputs)
            {
                var wanted=input.Amount-pack.CountItem(input.Item);
                if(wanted<=0)continue;
                var available=Scan(port,input.Item);
                if(available>0)Pull(input.Item,wanted);
                if(available<wanted && Produce(input.Item,wanted-available))waiting=true;
            }
            return !waiting;
        }

        FixedPoint Scan(Port port,ItemDefinition item)
        {
            sources.Clear();
            machines.Clear();
            FixedPoint stock=0;
            foreach(var inv in ConveyorSystemComponent.IterateReachableInventories(
                port.Node,port.System,item,followEdgeDirection:false,mustContainTheItem:false))
            {
                if(inv==pack || !inv.CanPullFrom(inv,item) || sources.Contains(inv))continue;
                var machine=inv.Entity.TryGet<ItemConverterComponent>();
                if(machine!=null)
                {
                    if(!machine.CanPullFrom(inv,item))continue;
                    if(machine.OutputInventory==inv && !machine.Data.Has<DisabledTag>())machines.Add(machine);
                }
                sources.Add(inv);
                stock+=inv.CountItem(item);
            }
            return stock;
        }

        FixedPoint Pull(ItemDefinition item,FixedPoint wanted)
        {
            FixedPoint moved=0;
            foreach(var source in sources)
            {
                var available=source.CountItem(item);
                if(available<=0)continue;
                moved+=source.TransferByDef(pack,item,null,FixedPoint.Min(available,wanted-moved),true);
                if(moved>=wanted)break;
            }
            return moved;
        }

        static FixedPoint Yield(ItemRecipeDefinition recipe,ItemDefinition item,FixedPoint efficiency)
        {
            FixedPoint result=0;
            foreach(var output in recipe.Outputs)
                if(output.Item==item)result+=output.Amount*efficiency;
            return result;
        }

        bool Produce(ItemDefinition item,FixedPoint deficit)
        {
            // Child orders belong to other machines. Only unreserved runs
            // can cover this order. SE2 generates its own child requests for
            // the ingredients of queued recipes, including smelting.
            foreach(var machine in machines)
            {
                var data=machine.Data;
                var efficiency=machine.Definition.EfficiencyMultiplier;
                if(data.TryGet<ItemConverterComponent.ConversionQueueItem>(out var active))Count(active);
                var queue=data.Get<ItemConverterComponent.ConversionQueueData>().ConversionQueue;
                for(int i=0;i<queue.Count && deficit>0;i++)Count(queue[i]);
                if(deficit<=0)return true;

                void Count(ItemConverterComponent.ConversionQueueItem job)
                {
                    if(!job.Requester.HasValue && job.Recipe.Value is {} recipe)
                        deficit-=Yield(recipe,item,efficiency)*job.Times;
                }
            }
            foreach(var machine in machines)
                foreach(var category in machine.Definition.RecipeDefinitions.Values)
                    foreach(var group in category)
                        foreach(var recipe in group.Recipes)
                        {
                            var yield=Yield(recipe,item,machine.Definition.EfficiencyMultiplier);
                            if(yield<=0)continue;
                            int runs=(int)FixedPoint.Ceiling(deficit/yield);
                            if(runs*yield<deficit)runs++;
                            if(!machine.TryEnqueueRecipe(recipe,runs))continue;
                            Log($"Hose welding queued {runs} runs for {item.DisplayName} on {machine.Entity.DebugName}");
                            return true;
                        }
            return false;
        }
    }
}
