using Keen.VRage.Core.Game.Components;
using Keen.VRage.Core.Game.Systems;
using Keen.VRage.Core.Systems;
using Keen.VRage.Library.Reflection.DependencyInjections;
using Keen.VRage.Library.Definitions;
using Keen.VRage.Library.Utils;
using Keen.Game2.Simulation.GameSystems;
using System.Reflection;
using Keen.VRage.DCS.ObjectBuilders;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.Game2.Simulation.GameSystems.Progression;
using Keen.Game2.Simulation.StreamedUI.Categories;
using Keen.VRage.DCS.Definitions;

namespace SentryHose;

public sealed partial class HoseSystem
{
    // Server compositions from the reel prefabs and their stock receivers.
    private static readonly Dictionary<Guid,Guid> receivers=new()
    {
        [new("d8c7676e-1e5a-5457-9135-e96b9e37e6d0")]=new("cfa99ff7-fd8d-4599-8acd-7f9fff4825d8"),
        [new("4949178b-7ff4-5259-9124-919766de76b8")]=new("86c1fa1c-e6a0-44d8-bbdc-f5604202151c"),
        [new("54489300-85b8-56ad-9c78-8e142133ce8d")]=new("86c1fa1c-e6a0-44d8-bbdc-f5604202151c")
    };

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Session,object> configured=new();
    [OnAfterSimulation]
    static void Configure(EntityNameSessionComponent names){
        var host=names.Entity.GetSession();
        if(configured.TryGetValue(host,out _))return;
        lock(Active.gate){
            configured.Add(host,new object());
            RegisterText();
            try{
                var manager=Singleton<DefinitionManager>.Instance;
                var initial=host.Get<ProgressionInitialUnlockPostProcessor>();
                var reader=initial.AllBlocks;
                var unlocked=(HashSet<EntityCompositeDefinition>)reader.GetType().GetField("_hashset",PrivateInstance)!.GetValue(reader)!;
                var set=typeof(CubeBlockDefinition).GetMethod("SetMountPoints",PrivateInstance)!;
                int count=0;
                foreach(var entry in receivers){
                    if(!manager.TryGetDefinition(entry.Key,out EntityCompositeDefinition reel) ||
                       !manager.TryGetDefinition(entry.Value,out EntityCompositeDefinition stock))continue;
                    if(unlocked.Contains(stock))unlocked.Add(reel);
                    var block=reel.Definitions.OfType<CubeBlockDefinition>().Single();
                    var body=stock.Definitions.OfType<CubeBlockDefinition>().Single();
                    if(body.MountPointsGroupsPerDirection.Any())set.Invoke(block,new object[]{body.MountPointsGroupsPerDirection});
                    count++;
                }
                Log($"Configured {count} reel definitions");
            }catch(Exception e){Log("Reel definitions unavailable "+e);}
        }
    }
}
