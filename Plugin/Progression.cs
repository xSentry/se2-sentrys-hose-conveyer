using System.Reflection;
using Keen.VRage.DCS.ObjectBuilders;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.Game2.Simulation.GameSystems.Progression;
using Keen.Game2.Simulation.StreamedUI.Categories;
using Keen.VRage.DCS.Definitions;
using MonoMod.RuntimeDetour;

namespace SentryHose;

public sealed partial class HosePlugin
{
    // Server compositions from the two reel prefabs and their stock receivers.
    private static readonly Dictionary<Guid,Guid> receivers=new()
    {
        [new("d8c7676e-1e5a-5457-9135-e96b9e37e6d0")]=new("cfa99ff7-fd8d-4599-8acd-7f9fff4825d8"),
        [new("54489300-85b8-56ad-9c78-8e142133ce8d")]=new("86c1fa1c-e6a0-44d8-bbdc-f5604202151c")
    };
    private readonly Dictionary<Guid,EntityCompositeDefinition> reelDefinitions=[];
    // The reel uses the connector's footprint, fracture collider and conveyor dummies.
    // Keep its structural contact patches independent of the decorative hatch recess.
    private readonly Dictionary<Guid,CubeBlockDefinition> mountSources=[];
    private static readonly MethodInfo setMounts=typeof(CubeBlockDefinition).GetMethod("SetMountPoints",BindingFlags.NonPublic|BindingFlags.Instance)!;
    private void MatchMounts()
    {
        foreach(var (id,reel) in reelDefinitions)
        {
            if(!mountSources.TryGetValue(receivers[id],out var stock))continue;
            var target=reel.TryGetDefinition<CubeBlockComponent,CubeBlockDefinition>()!;
#if HOSE_SMOKE
            Log($"Mount {id} stock={stock.MountPointsGroupsPerDirection.Count()} reel={target.MountPointsGroupsPerDirection.Count()}");
#endif
            if(stock.MountPointsGroupsPerDirection.Count()>0)
                setMounts.Invoke(target,[stock.MountPointsGroupsPerDirection]);
        }
    }
    private void InstallProgression()
    {
        hooks.Add(new Hook(typeof(BlockKindDefinitionPostProcessor).GetMethod("PostProcess",[typeof(BlockKindDefinition)])!,CollectReels));
        hooks.Add(new Hook(typeof(ProgressionInitialUnlockPostProcessor).GetMethod("GetInitialBlocks",BindingFlags.Instance|BindingFlags.NonPublic)!,InitialReels));
    }
    private void CollectReels(Action<BlockKindDefinitionPostProcessor,BlockKindDefinition> original,
        BlockKindDefinitionPostProcessor processor,BlockKindDefinition kind)
    {
        original(processor,kind);
        foreach(var block in kind.Blocks)
            if(receivers.ContainsKey(block.Guid))reelDefinitions[block.Guid]=block;
            else if(receivers.ContainsValue(block.Guid))mountSources[block.Guid]=block.TryGetDefinition<CubeBlockComponent,CubeBlockDefinition>()!;
        if(kind.Blocks.Any(b=>receivers.ContainsValue(b.Guid)||receivers.ContainsKey(b.Guid)))MatchMounts();
#if HOSE_SMOKE
        Inspect(kind);
#endif
    }
    private HashSet<EntityCompositeDefinition> InitialReels(
        Func<ProgressionInitialUnlockPostProcessor,ProgressionInitialUnlockConfiguration,HashSet<EntityCompositeDefinition>> original,
        ProgressionInitialUnlockPostProcessor processor,ProgressionInitialUnlockConfiguration config)
    {
        var unlocked=original(processor,config);
        foreach(var (id,reel) in reelDefinitions)
            if(unlocked.Any(b=>b.Guid==receivers[id]))unlocked.Add(reel);
        MatchMounts();
        mountSources.Clear();
        reelDefinitions.Clear();
        return unlocked;
    }
}
