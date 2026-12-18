using Keen.Game2.Client.UI.Shared.UGC.Mods;
using Keen.VRage.Core.Project;
using Keen.VRage.Core.Services;
using Keen.VRage.Core.Services.Data;
using Keen.VRage.Core.Worlds;
using MonoMod.RuntimeDetour;
using Keen.VRage.Library.Definitions;
using ModTask = Keen.VRage.Library.Threading.Task<Keen.Game2.Client.UI.Shared.UGC.Mods.ContainerModManager>;
using ProjectTask = Keen.VRage.Library.Threading.Task<Keen.VRage.Core.Project.VRageProject>;

namespace SentryHose;

// Supply the SDK project through the same per-world mod list as local SDK playtests.
// Existing saves remain unchanged until the player explicitly enables it.
public sealed partial class HosePlugin
{
    private static readonly Guid ProjectId = new("dbf60043-847a-4cc7-98e9-672d4acf389b");
    private static readonly string Root = Path.Combine(Path.GetDirectoryName(typeof(HosePlugin).Assembly.Location)!, "Mods");
    private void InstallContent()
    {
        if (!File.Exists(Path.Combine(Root,"Sentry Hose","Content","definitionsets.vrb")))
            throw new FileNotFoundException("Missing Sentry Hose content at "+Root);
        hooks.Add(new Hook(typeof(DefinitionManagerDefinitionSerializationContext).GetMethod("TryLocateDefinition")!, ResolveToolbar));
        hooks.Add(new Hook(typeof(LocalProjectLocator).GetMethod("LoadProjectAsync")!, Locate));
        hooks.Add(new Hook(typeof(ContainerModManager).GetMethod("CreateFromModListAsync")!, Catalog));
        Log("Installed local catalog at "+Root);
    }

    // A placed Heavy shortcut from 0.5.25 serializes the former group id.
    // Resolve only that id to the combined group when reading the save.
    private static readonly Guid LegacyHeavyGroup=new("fd88450b-54b6-5a42-a2c3-599651b5c9f3");
    private static readonly Guid HoseGroup=new("e8f288d4-a676-5701-b5ab-967fda47318f");
    private delegate bool Lookup(DefinitionManagerDefinitionSerializationContext context,Guid id,Type type,out Definition result);
    private static bool ResolveToolbar(Lookup original,DefinitionManagerDefinitionSerializationContext context,
        Guid id,Type type,out Definition result)
        =>original(context,id==LegacyHeavyGroup?HoseGroup:id,type,out result);

    private static ProjectTask Locate(Func<LocalProjectLocator,VRageProjectID,CancellationToken,ProjectTask> original,
        LocalProjectLocator locator, VRageProjectID id, CancellationToken token)
    {
        if (id.Guid == ProjectId)
        {
            RegisterText();
            locator.AddSearchPath(Root);
            Log("Resolving Sentry Hose SDK project");
        }
        return original(locator,id,token);
    }

    private static async ModTask Catalog(Func<IUGCArbiterService,ModList?,object,ModTask> original,
        IUGCArbiterService service, ModList? mods, object lifetime)
    {
        await Keen.VRage.Library.Threading.Task.SetLifetime(lifetime);
        var menu = await original(service,mods,lifetime);
        if (!menu.ActiveMods.Concat(menu.InactiveMods).Any(m => m.Data.ProjectID.Guid == ProjectId))
        {
            var id = new UGCItemId(ProjectId,GameServiceNames.ServiceLocal);
            menu.InactiveMods.Add(new ModViewModel(new ModViewModel.CtorArgs
            {
                Mod = new ModMetadata { Id = id, ProjectID = new VRageProjectID { Guid = ProjectId, ServiceId = "" } },
                Description = new UGCBaseMetadata { Id = id, Title = "Sentry Hose", Visiblity = UGCVisiblity.Private, Tags = [] },
                ArbiterService = service
            }));
        }
        return menu;
    }
}

