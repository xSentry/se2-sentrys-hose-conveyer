using System.Runtime.CompilerServices;
using Keen.Game2.Simulation.GameSystems.Saves;
using Keen.VRage.Library.Definitions;
using Keen.VRage.Library.Localization;
using Keen.VRage.Library.Utils;

namespace SentryHose;
public sealed partial class HoseSystem
{
    // SE2 sends the world notification before the first simulation tick.
    // Without scripts the readable key from HoseHud.partialdef stays in place.
    [ModuleInitializer]
    internal static void RestoreWorldNotifications()
    {
        try
        {
            var saves = Singleton<DefinitionManager>.Instance.GetConfiguration<SavesConfiguration>();
            var warning = LocKey.FromString("Sentry's Hose Conveyer needs -loadScripts. Add it in Steam Launch Options and restart, or remove the mod.");
            Restore(nameof(SavesConfiguration.LoadingCompletedMessage), "SavesLoadingCompleted");
            Restore(nameof(SavesConfiguration.ReloadingCompletedMessage), "SavesReloadingCompleted");

            void Restore(string name, string vanillaKey)
            {
                var property = typeof(SavesConfiguration).GetProperty(name);
                if (property?.GetValue(saves) is LocKey key && key == warning)
                {
                    property.SetValue(saves, LocKey.FromString(vanillaKey));
                    if (property.GetValue(saves) is LocKey restored && restored == LocKey.FromString(vanillaKey))
                        Log("Restored " + name);
                }
            }
        }
        catch (System.Exception error)
        {
            Log("Could not restore world notifications: " + error);
        }
    }
}
