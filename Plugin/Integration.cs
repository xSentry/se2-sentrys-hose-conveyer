#if HOSE_SMOKE
using Avalonia.Interactivity;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Keen.VRage.UI.Shared.ObjectInspector.PropertyElements.Methods;
using Keen.Game2.Simulation.GameSystems.Player;
using Keen.Game2.Simulation.WorldObjects.Tools;
using Keen.Game2.Simulation.GameSystems.Definitions;
using Keen.VRage.Core.Game.Definitions;
using System.Reflection;
using Keen.Game2.Simulation.GameSystems.Progression;
using Keen.VRage.Audio.Components;
using Keen.VRage.Core.Game.GameSystems.Audio;
using Keen.VRage.Audio;
using Keen.Game2.Client.GameSystems.Interaction;
using Keen.Game2.Client.UI.TerminalScreen;
using Keen.Game2.Client.WorldObjects.Shared;
using Keen.Game2.Simulation.GameSystems.Blueprints;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.Game2.Simulation.WorldObjects.CubeGrids;
using Keen.Game2.Simulation.WorldObjects.Items;
using Keen.Game2.Simulation.Utils;
using Keen.VRage.Core.Game.Systems;
using Keen.VRage.Core.Game.Components;
using Keen.VRage.DCS.Components;
using Keen.VRage.DCS.ObjectBuilders;
using Keen.VRage.Library.Reflection.DependencyInjections;
using Keen.VRage.Library.Memory;
using Keen.VRage.Library.Mathematics;
using Keen.VRage.Physics.Data;
using Keen.VRage.Core;

namespace SentryHose;
public sealed partial class HosePlugin
{
    private int integrationFrame;
    private async System.Threading.Tasks.Task TestButtons(Keen.VRage.UI.Shared.ObjectInspector.PropertyElements.Methods.MethodPropertyElement<HoseActions>[] buttons)
    {
        try
        {
            var rendered=new Dictionary<object,Button>();
            using var observer=Control.LoadedEvent.AddClassHandler<Button>((button,args)=>{
                if(button.DataContext is MethodPropertyElement<HoseActions> data)rendered[data]=button;
                else if(button.FindAncestorOfType<MethodPropertyControl>()?.DataContext is MethodPropertyElement<HoseActions> parent)rendered[parent]=button;
            });
            Log("Buttons "+string.Join(",",buttons.Select(b=>b.Method.Name)));
            foreach(var n in new[]{0,3,3,1,0,2})
            {
                await System.Threading.Tasks.Task.Delay(n==3?2400:500);
                await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(()=>
                {
                    if(!rendered.TryGetValue(buttons[n],out var visual))throw new Exception($"Missing rendered button {n} of {rendered.Count}");
                    Log($"Rendered click {buttons[n].Method.Name} enabled={visual.IsEffectivelyEnabled} visible={visual.IsEffectivelyVisible}");
                    typeof(Button).GetMethod("OnClick",BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(visual,null);
                });
            }
        }
        catch(Exception e){Log("Button failure "+e);}
    }
    private readonly List<Entity> copies=[];
    private int audioTicks;
    private Port? audioPort;
    private string command="";
    private void IntegrationUI(Session local,Entity? character)
    {
        if(step!=98 || ++integrationFrame<190 || integrationFrame%10!=0)return;
        if(audioTicks>0 && audioPort?.Socket.Entity.TryGet<SpatialAudioComponent>() is {} emitter)
        {
            audioTicks--;
            if(audioTicks==12)Sound(audioPort,"Connector");
            if(audioTicks==7)Motor.Play(emitter,1f,force:true);
            if(audioTicks==0)emitter.Stop(Motor,fadeOut:true);
        }
        var path=Path.Combine(Root,"Command");
        if(!File.Exists(path))return;
        var next=ReadTrial("Command");
        if(next==command || next=="")return;
        command=next;
        var p=cached.Where(p=>p.Reel && Frame.Socket(p).Size==(next.Contains("small")?.5:1.5)).MinBy(p=>(p.Position-camera.Position).Length());
        if(p==null)return;
        Log("QA command "+command);
        if(next.StartsWith("audio"))
        {
            Log($"Emitter={p.Socket.Entity.TryGet<SpatialAudioComponent>()!=null} distance={(p.Position-camera.Position).Length()}");
            audioTicks=18;audioPort=p;Sound(p,"Button");
        }
        if(next.StartsWith("open"))
        {
            var controller=local.Get<TerminalControllerSessionComponent>()!;
            _=controller.OpenTerminal(new PlayerKeybindsInputHandlerDefinition.GridScreenSelection{Panel=GridScreenMode.ControlPanel},p.Socket.Entity,character);
        }
        if(next.StartsWith("sound")) Sound(p,next.Split(' ')[1]);
        if(next.StartsWith("disconnect")) {var pair=lines.FirstOrDefault(l=>l.display?.A.Socket==p.Socket);pair?.simulation?.A.Socket.RequestDisconnect();}
    }
    private Entity? welderGrid;
    private void Integration(Session host)
    {
        var initial=host.Get<ProgressionInitialUnlockPostProcessor>();
        foreach(var id in ids)Log($"Initial {id} unlocked={initial.AllBlocks.Contains(composites[new Guid(id)])}");
        var eye=Frame.At(camera,1);
        var rig=new GridBuilder(host);
        rig.SetPosition(eye.Point(9,12,16));
        rig.SetMotionType(BodyArgs.Motion.Static);
        rig.SetRotation((Vector3)(-eye.Out),(Vector3)eye.Up);
        rig.SetBuildProgress(rig.AddBlock(Vector3I.Zero,IntegerOrientation.Identity,host.Get<DefaultPrefabsPostProcessor>().GetDefaultPrefabFor(composites[new Guid("404da348-c979-48b6-84af-e587cfba6011")])),1);
        welderGrid=rig.BuildOne();
        var samples=new List<Entity>();
        for(int i=0;i<2;i++){
            var prefab=host.Get<DefaultPrefabsPostProcessor>().GetDefaultPrefabFor(composites[new Guid(ids[i*2])]);
            var sample=new GridBuilder(host);
            sample.SetMotionType(BodyArgs.Motion.Static);
            sample.SetPosition(eye.Point(10+i*5,14,14));
            sample.SetRotation((Vector3)(-eye.Out),(Vector3)eye.Up);
            sample.SetBuildProgress(sample.AddBlock(Vector3I.Zero,IntegerOrientation.Identity,prefab),1);
            samples.Add(sample.BuildOne());
            var terminal=new GridBuilder(host);
            terminal.SetMotionType(BodyArgs.Motion.Static);
            terminal.SetPosition(eye.Point(i==0?-.92:.86,.15,2.1));
            terminal.SetRotation((Vector3)(-eye.Out),(Vector3)eye.Up);
            terminal.SetBuildProgress(terminal.AddBlock(Vector3I.Zero,IntegerOrientation.Identity,prefab),1);
            terminal.SetBuildProgress(terminal.AddBlock(new Vector3I(0,i==0?2:4,i),IntegerOrientation.Identity,
                host.Get<DefaultPrefabsPostProcessor>().GetDefaultPrefabFor(composites[new Guid("03aa68ed-c169-45e6-ae4b-3c0af3665f89")])),1);
            terminal.BuildOne();
        }
        foreach(var port in Ports(host).Where(p=>samples.Contains(p.Conveyor.Block.Grid.Entity)).ToArray())
        {
            var b=port.Socket.Entity.Get<CubeBlockComponent>();
            var (bundle,_)=GridSerializationExtensions.SerializeGridToBundle(b.Grid,null,host,pivotBlock:b)!.Value;
            var count=BlueprintHelpers.CountBlocks(bundle);
            var errors=BlueprintHelpers.ValidateBundle(bundle);
            Log($"Blueprint size={Frame.Socket(port).Size} count={count} validation={errors??"OK"}");
            if(count.Blocks!=1 || !string.IsNullOrEmpty(errors))continue;
            var source=bundle.RootBuilders[0].TryGetDirectChilds()[0];
            var builder=new GridBuilder(host);
            builder.SetPosition(eye.Point(-4+copies.Count*4,11,15));
            builder.SetMotionType(BodyArgs.Motion.Static);
            builder.SetRotation((Vector3)(-eye.Out),(Vector3)eye.Up);
            builder.AddBlock(Vector3I.Zero,IntegerOrientation.Identity,source);
            bool large=port.Capacity==150;
            builder.SetBuildProgress(builder.AddBlock(new Vector3I(0,large?4:2,large?1:0),IntegerOrientation.Identity,
                host.Get<DefaultPrefabsPostProcessor>().GetDefaultPrefabFor(composites[new Guid("03aa68ed-c169-45e6-ae4b-3c0af3665f89")])),1);
            var copy=builder.BuildOne();
            copies.Add(copy);
            Log($"Pasted grid {copies.Count}");
        }
    }
    private void VerifyCopies(Session host)
    {
        foreach(var p in Ports(host).Where(p=>copies.Contains(p.Socket.Entity.Get<CubeBlockComponent>().Grid.Entity)).ToArray())
        {
            var block=p.Socket.Entity.Get<CubeBlockComponent>();
            Log($"Copy size={Frame.Socket(p).Size} independent={p.Reel && p.Free && !Busy(p.Socket.Entity)} paint={block.Color} build={block.BuildProgress}");
            using Buffer<ItemAmount,Inline16<ItemAmount>> materials=new();
            block.GetTotalItems(materials);
            foreach(var x in materials)Log($"Recipe {x.Item.DisplayName} {x.Amount}");
            var inventory=p.System.IterateAllInventories().Single();
            Log($"Bounds {block.AABB}");
            foreach(float goal in new[]{.02f,.25f,.5f,.75f,1f})
            {
                float change=goal-block.EffectiveBuildProgress;
                using Buffer<ItemAmount,Inline16<ItemAmount>> delta=new();
                block.GetItemsDelta(delta,ref change);
                foreach(var x in delta)
                {
                    Log($"Debit {x.Item.DisplayName} {x.Amount}");
                    if(x.Amount<0) inventory.AddItemByDef(x.Item,null,-x.Amount);
                    if(x.Amount>0)
                    {
                        if(inventory.CountItem(x.Item)<x.Amount)throw new Exception("Short parts");
                        inventory.RemoveItemByDef(x.Item,x.Amount);
                    }
                }
                block.ChangeBuildProgress(change);
                Log($"Progress {block.BuildProgress} costs={delta.Count} usable={p.Usable}");
            }
            foreach(var x in materials)Log($"Left {x.Item.DisplayName} {inventory.CountItem(x.Item)}");
            try{Weld(host,block);}catch(Exception e){Log("QA weld "+e);}
            var (bundle,_)=GridSerializationExtensions.SerializeGridToBundle(block.Grid,null,host,pivotBlock:block)!.Value;
            var offset=new Vector3I(Frame.Socket(p).Size==.5?2:6,0,0);
            GridBuilder.AddBlockToGrid(block.Grid.Entity,offset,IntegerOrientation.Identity,bundle.RootBuilders[0].TryGetDirectChilds()[0]);
            var receiver=host.Get<DefaultPrefabsPostProcessor>().GetDefaultPrefabFor(composites[new Guid(ids[1])]);
            var other=new GridBuilder(host);
            other.SetMotionType(BodyArgs.Motion.Static);
            var view=Frame.At(camera,1);
            other.SetPosition(p.Position+view.Up*3);
            other.SetRotation((Vector3)(-view.Out),(Vector3)view.Up);
            other.SetBuildProgress(other.AddBlock(Vector3I.Zero,IntegerOrientation.Identity,receiver),1);
            other.SetBuildProgress(other.AddBlock(new Vector3I(0,2,0),IntegerOrientation.Identity,
                host.Get<DefaultPrefabsPostProcessor>().GetDefaultPrefabFor(composites[new Guid("03aa68ed-c169-45e6-ae4b-3c0af3665f89")])),1);
            partners.Add(block.Grid.Entity,other.BuildOne());
        }
    }
    private void Weld(Session host,CubeBlockComponent block)
    {
        var mode=host.Get<GameModeSessionComponent>();
        var tools=host.GetEntitiesOfType<IntegrityToolComponent>().Where(e=>e.TryGet<CubeBlockComponent>()?.Grid.Entity==welderGrid).Select(e=>e.Get<IntegrityToolComponent>()).ToArray();
        Log($"QA tools={tools.Length} creative={mode.CreativeGlobal}");
        if(tools.Length==0)return;
        var tool=tools[0];
        var weld=typeof(IntegrityToolComponent).GetMethod("TryWeld",BindingFlags.Instance|BindingFlags.NonPublic)!;
        var original=mode.CreativeGlobal;
        try
        {
            mode.CreativeGlobal=false;
            block.ChangeBuildProgress(.02f-block.EffectiveBuildProgress);
            float change=1-block.EffectiveBuildProgress;
            using Buffer<ItemAmount,Inline16<ItemAmount>> parts=new();
            block.GetItemsDelta(parts,ref change);
            var cargo=(InventoryComponent)typeof(IntegrityToolComponent).GetProperty("Inventory",BindingFlags.NonPublic|BindingFlags.Instance)!.GetValue(tool)!;
            var empty=weld.Invoke(tool,[block,1f]);
            Log($"Empty weld {empty} progress={block.BuildProgress}");
            foreach(var x in parts)cargo.AddItemByDef(x.Item,null,x.Amount);
            var outcome=weld.Invoke(tool,[block,1f]);
            Log($"Native weld survival={!mode.IsCreative(host.SessionComponents!)} result={outcome} progress={block.BuildProgress}");
            foreach(var x in parts)Log($"Weld remaining {x.Item.DisplayName} prepaid={block.CountPrepaidItem(x.Item)} inventory={cargo.CountItem(x.Item)}");
        }
        finally {mode.CreativeGlobal=original;}
    }
    private readonly Dictionary<Entity,Entity> partners=[];
    private readonly List<Line> mergeLines=[];
    private void LinkCopies(Session host)
    {
        foreach(var (grid,other) in partners)
        {
            var a=Ports(host).First(p=>p.Socket.Entity.Get<CubeBlockComponent>().Grid.Entity==grid);
            var b=Ports(host).Single(p=>p.Socket.Entity.Get<CubeBlockComponent>().Grid.Entity==other);
            var pair=new Bridge(a,b);
            if(!pair.Attach(a.Capacity))throw new Exception("Test pair did not link "+pair.Refusal(a.Capacity));
            var line=new Line{simulation=pair};
            line.hose.Select(a.Capacity);line.hose.Grab();line.hose.RequestLink();line.hose.ConfirmLink();
            lines.Add(line);
            mergeLines.Add(line);
            Log($"Before merge linked={pair.Linked} route={pair.Reaches(a,b) && pair.Reaches(b,a)}");
        }
    }
    private void MoveReceivers(Session host)
    {
        foreach(var line in mergeLines)
        {
            var pair=line.simulation!;
            var grid=pair.A.Socket.Entity.Get<CubeBlockComponent>().Grid.Entity;
            var receiver=pair.B.Socket.Entity.Get<CubeBlockComponent>();
            if(partners[grid]!=receiver.Grid.Entity || !pair.Linked)throw new Exception("Unexpected QA grid");
            var (bundle,_)=GridSerializationExtensions.SerializeGridToBundle(receiver.Grid,null,host,pivotBlock:receiver)!.Value;
            var offset=pair.A.Capacity==25?new Vector3I(-2,0,0):new Vector3I(-4,0,1);
            receiver.Grid.RemoveBlock(receiver);
            GridBuilder.AddBlockToGrid(grid,offset,IntegerOrientation.Identity,bundle.RootBuilders[0].TryGetDirectChilds()[0]);
        }
    }
    private void VerifyMerge(Session host)
    {
        Log($"Released on merge={mergeLines.Count(l=>l.simulation==null)}");
        foreach(var copy in copies)
        {
            var ports=Ports(host).Where(p=>p.Socket.Entity.Get<CubeBlockComponent>().Grid.Entity==copy).ToArray();
            var target=ports.Single(p=>!p.Reel);
            ports=ports.Where(p=>p.Reel).ToArray();
            Log($"Merged receiver free={target.Free} rejected={!new Bridge(ports[0],target).Attach(20)} sameGrid={target.System==ports[0].System}");
            // Leave exactly one powered receiver available to the terminal.
            if(ports[0].Capacity==150)target.Conveyor.Block.Grid.SetGridPower(false);
            Log($"Grid paste reels={ports.Length} free={ports.All(p=>p.Reel && p.Free && !Busy(p.Socket.Entity))} sameSystem={ports.Select(p=>p.System).Distinct().Count()==1}");
        }
    }
}
#endif

