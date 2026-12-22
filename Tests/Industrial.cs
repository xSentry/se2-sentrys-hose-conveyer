using Keen.Game2.Simulation.WorldObjects.Items;
using Keen.Game2.Simulation.GameSystems;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks.ResourceDistribution.Conveyors;
using Keen.Game2.Client.UI.TerminalScreen.ControlPanel;
using Keen.Game2.Client.UI.TerminalScreen;
using Keen.Game2.Simulation.GameSystems.Definitions;
using Keen.Game2.Simulation.WorldObjects.CubeGrids.ResourceDistribution.Conveyors;
using Keen.VRage.DCS.Definitions;
using Keen.Game2.Simulation.GameSystems.Toolbars;
using Keen.Game2.Simulation.WorldObjects.Tools;
using Keen.VRage.DCS.Components;
using Keen.Game2.Client.UI.HUD.Toolbar.ToolbarState;
using Keen.Game2.Client.GameSystems.BlockPlacement.BlockPlacer;
using Keen.Game2.Client.GameSystems.PlayerControl;
using Keen.Game2.Simulation.GameSystems.Progression;
using Keen.VRage.Core.Game.Components;
using Keen.VRage.Library.Reflection.DependencyInjections;
using Keen.VRage.Library.Utils;
using Keen.VRage.Physics.Data;
using Keen.Game2.Simulation.Utils;
using Keen.VRage.Core.Game.Definitions;
using Keen.VRage.Core.Game.Systems;
using Keen.VRage.Library.Mathematics;
using Keen.VRage.Core;
using Keen.VRage.Core.Game.Data;
using Keen.Game2.Simulation.StreamedUI.Categories;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.VRage.Core.Project;
using Keen.VRage.Core.Worlds;
using Keen.VRage.DCS.ObjectBuilders;
namespace SentryHose;
public sealed partial class HoseSystem
{
    private int gateTicks;


    int clientTicks;
    readonly List<Line> trial=new();
    void PairTest(){
        if (++clientTicks == 730)
        {
            foreach (var line in trial)
            {
                current = line;
                StartRewind();
            }
            Log("QA rewind");
        }
        if (clientTicks == 1300)
        {
            Log("QA stowed " + trial.Count(l => l.hose.Phase == HosePhase.Stowed) + " body=" + (localBody != null));
            var port = cached.Where(p => p.Reel && p.Free && p.Powered && !p.Heavy)
                .MinBy(p => (p.Position - camera.Position).Length());
            if (port != null && localBody != null)
            {
                current = new Line { held = port, nozzle = Frame.Socket(port).Parked };
                lines.Add(current);
                hose.Select(port.Capacity);
                hose.Grab();
                ToggleBackpack(client!, localBody);
            }
        }
        if (clientTicks == 1510)
        {
            Log("QA worn " + lines.Any(l => l.hose.Phase == HosePhase.Backpack) + " sinks=" + suitSinks.Count);
            OpenInventory();
        }
        if (clientTicks == 1740 && localBody != null) ToggleBackpack(client!, localBody);
        if(clientTicks!=240)return;
        foreach(var a1 in cached.Where(p=>p.Reel&&p.Powered&&p.Free).OrderByDescending(p=>p.Capacity).ToList()){
            var b1=cached.Where(p=>!p.Reel&&p.Powered&&p.Free&&a1.Fits(p)&&a1.System!=p.System)
                .MinBy(p=>(p.Position-a1.Position).Length());
            if(b1==null || (b1.Position-a1.Position).Length()>a1.Capacity)continue;
            var length=a1.Capacity;
            Log($"QA ready {length} heavy={a1.Heavy} refusal={ClientBridge(a1,b1).Refusal(length)}");
            var focus=current;
            current=new Line{held=a1,nozzle=Frame.Socket(a1).Parked};
            lines.Add(current);trial.Add(current);if(trial.Count==1)manual.Add(a1.Socket);
            current.hose.Select(length);current.hose.Grab();
            try{Connect(b1);Log($"QA pair {length} connected={display!=null}");}
            finally{current=focus;}
        }
    }
    private void Verify(Session host){
        if(++gateTicks%120!=0 && (gateTicks<600||gateTicks>624))return;

        var links=lines.Where(l=>l.display?.Linked==true && l.simulation?.Linked==true).ToList();
        Log($"QA links={links.Count} small={links.Count(l=>l.hose.Length==25)} large={links.Count(l=>l.hose.Length==150)} visible={links.Count(l=>l.deployed!=null)} manual={manual.Count} keyboard={keyboard!=null} faces={links.Count(l=>l.display!.B.Face!=null)}");
                Log($"QA cached={cached.Count} reels={cached.Count(p=>p.Reel)} live={cached.Count(p=>p.Reel&&p.Powered&&p.Free)} saved={lengths.Count} attempts={attempts} host={Ports(host).Count()}");
        int index=(gateTicks-600)/6;
        if(gateTicks>=600 && index<trial.Count && gateTicks%6!=5){
            var line=trial[index];
            try{TestCargo(host,line.simulation!);}catch(Exception e){Log("QA cargo failed "+e);}
        }
    }
    private void TestCargo(Session host, Bridge pair,bool verify=false)
    {
        var plate=host.Get<ItemDefinitionPostProcessor>().AllItems.First(i=>i.Guid==new Guid("292eba9e-e5f8-4951-8038-e476a677b584"));

        var reachableA=ConveyorSystemComponent.IterateReachableInventories(pair.B.Node,pair.B.System,plate);
        InventoryComponent a=null,b=null;
        foreach(var i in reachableA)
            if(pair.A.System.IsInventoryRegistered(i) && plate.CanFitInventoryFilter(i)){
                foreach(var j in ConveyorSystemComponent.IterateReachableInventories(i,plate))
                    if(pair.B.System.IsInventoryRegistered(j) && plate.CanFitInventoryFilter(j)){a=i;b=j;break;}
                if(a!=null)break;
            }
        if(a==null || b==null)throw new Exception("No compatible inventory pair");
        Log($"QA {pair.A.Capacity} frame={gateTicks} reach={pair.Reaches(pair.A,pair.B)}/{pair.Reaches(pair.B,pair.A)} counts={a.CountItem(plate)}/{b.CountItem(plate)}");
        if(gateTicks%6==0){
            if(a.CountItem(plate)!=0 || b.CountItem(plate)!=0)throw new Exception("Nonempty test inventories");
            Log($"QA insert {a.AddItemByDef(plate,null,1)}");
        }
        if(gateTicks%6==1 || gateTicks%6==2){
            var from=gateTicks%6==1?a:b;
            var to=gateTicks%6==1?b:a;
            if(from.CountItem(plate)!=1 || to.CountItem(plate)!=0)throw new Exception("Missing plate");
            foreach(var reachable in ConveyorSystemComponent.IterateReachableInventories(from,plate))
                if(reachable==to){from.TransferByDef(reachable,plate,null,1,false);return;}
            throw new Exception("Unreachable destination");
        }
        if(gateTicks%6==3){
            if(a.CountItem(plate)!=1 || b.CountItem(plate)!=0)throw new Exception("Return failed");
            a.RemoveItemByDef(plate,1);
        }
    }
}
