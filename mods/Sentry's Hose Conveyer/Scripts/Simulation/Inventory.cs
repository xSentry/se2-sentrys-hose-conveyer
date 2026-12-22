using System.Reflection;
using Keen.Game2.Client.GameSystems.Interaction;
using Keen.Game2.Client.UI.TerminalScreen;
using Keen.Game2.Client.UI.TerminalScreen.Inventory;
using Keen.VRage.Library.Reflection.DependencyInjections;
using Keen.VRage.Core.Game.Components;
using Keen.Game2.Simulation.StreamedUI.Terminal.Inventories;
using Keen.Game2.Simulation.WorldObjects.CubeGrids;
using Keen.VRage.Core.Game.Systems;
using Keen.VRage.DCS.Components;
using Keen.VRage.Library.Collections;

namespace SentryHose;

public sealed partial class HoseSystem
{
    // A conveyor link alone does not add a ship to the inventory screen.
    // Extend only live inventory lists. Never join control or physics groups.
    private static readonly FieldInfo? inventoryRoots = typeof(StreamedInventorySessionComponent).GetField("_rootAttachments", PrivateInstance);
    private static readonly FieldInfo? inventoryGrids = typeof(StreamedInventorySessionComponent).GetField("_grids", PrivateInstance);
    private static readonly FieldInfo? openTerminal = typeof(TerminalControllerSessionComponent).GetField("_openVM", PrivateInstance);
    private readonly Dictionary<InventoryListModelStreamed,HashSet<Entity>> extraRoots = new(ReferenceEqualityComparer.Instance);
    private GridInventoryViewModel? selectedInventory;
    private static readonly MethodInfo? selectGrid = typeof(InventoryListViewModel).GetMethod("SelectFilters");
    private bool inventoryError;

    private void UpdateInventoryLists(Session host)
    {
        if (inventoryError || (extraRoots.Count == 0 && !lines.Exists(l => l.simulation != null))) return;
        try
        {
            var service = host.SessionComponents.Get<StreamedInventorySessionComponent>();
            if (inventoryRoots?.GetValue(service) is not HashSetDictionary<InventoryListModelStreamed,Entity> lists ||
                inventoryGrids?.GetValue(service) is not {} grids)
                throw new MissingFieldException("Inventory grid controller");
            if (lists.KeyCount == 0)
            {
                extraRoots.Clear();
                return;
            }
            if (extraRoots.Count > 0)
                foreach (var closed in extraRoots.Keys.Where(k => !lists.TryGet(k,out _)).ToArray())
                    extraRoots.Remove(closed);
            foreach (var model in lists.Keys.ToArray())
            {
                if (!lists.TryGet(model, out var attached) || !attached.Any(e => e.TryGet<CubeGridComponent>() != null)) continue;
                var main = service.GetMainEntity(model).TryGet<CubeGridComponent>();
                if (main == null) continue;
                var native = main.GetAllGridsInShip().ToHashSet();
                native.Add(main.Entity);
                var remote = new HashSet<Entity>();
                foreach (var line in lines)
                {
                    if (line.simulation is not { Linked:true } bridge) continue;
                    var a = bridge.A.System.Entity;
                    var b = bridge.B.System.Entity;
                    if (native.Contains(a) && !native.Contains(b)) remote.Add(b);
                    if (native.Contains(b) && !native.Contains(a)) remote.Add(a);
                }
                if (!extraRoots.TryGetValue(model, out var owned))
                {
                    if (remote.Count == 0) continue;
                    extraRoots[model] = owned = new();
                }
                // Attach() collects the receiving ship's mechanical subgrids too.
                // Keep those roots until the last route to that ship disappears.
                foreach (var grid in remote.ToArray())
                    remote.UnionWith(grid.Get<CubeGridComponent>().GetAllGridsInShip());
                remote.ExceptWith(native);
                // A second hose to the same grid must not duplicate rows or callbacks.
                foreach (var grid in owned.ToArray())
                {
                    if (remote.Contains(grid) && attached.Contains(grid)) continue;
                    if (!native.Contains(grid) && attached.Contains(grid))
                        grids.GetType().GetMethod("TryDetach")!.Invoke(grids, new object?[]{grid,model,null,false});
                    owned.Remove(grid);
                }
                foreach (var grid in remote)
                {
                    if (attached.Contains(grid)) continue;
                    var before = attached.ToHashSet();
                    service.Attach(grid, model);
                    foreach (var added in attached)
                        if (!before.Contains(added)) owned.Add(added);
                }
                if (owned.Count == 0) extraRoots.Remove(model);
            }
        }
        catch (Exception e)
        {
            inventoryError = true;
            Log("Inventory grid update failed " + e);
        }
    }

    private void SelectHoseInventory(Session world)
    {
        if (inventoryError || (selectedInventory is null && !lines.Exists(l => l.display != null))) return;
        try
        {
            var controller = world.Get<TerminalControllerSessionComponent>();
            if (openTerminal?.GetValue(controller) is not TerminalScreenViewModel terminal ||
                terminal.GridInventoryViewModel is not {} view)
            {
                selectedInventory = null;
                return;
            }
            if (ReferenceEquals(selectedInventory,view)) return;
            var target = terminal.InventoryInteraction.InteractionInfo.InteractedEntity.Value;
            foreach (var line in lines)
            {
                if (line.display is not { Linked:true } bridge) continue;
                var other = target == bridge.A.Entity ? bridge.B : target == bridge.B.Entity ? bridge.A : null;
                if (other == null) continue;
                var right = view.RightInventory;
                selectGrid!.Invoke(right,
                    new object[]{InventoryPrimaryFilterType.Entity, other.System.Entity});
                if (right.SelectedPrimaryFilter?.Entity != other.System.Entity) return;
                selectedInventory = view;
                return;
            }
        }
        catch (Exception e)
        {
            inventoryError = true;
            Log("Inventory filter update failed " + e);
        }
    }
}
