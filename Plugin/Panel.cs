using System.Collections.Immutable;
using System.Reflection;
using Keen.VRage.UI.Shared.ObjectInspector.PropertyElements.Methods;
using Keen.Game2.Client.UI.TerminalScreen.ControlPanel;
using Keen.Game2.Simulation.StreamedUI.Terminal.ControlPanel;
using Keen.Game2.Simulation.StreamedUI.Terminal.ControlPanel.BlockDetails;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks.MechanicalBlocks;
using Keen.VRage.DCS.Components;
using Keen.VRage.Library.Collections.Readers;
using Keen.VRage.Library.Localization;
using Keen.VRage.Library.Serialization;
using Keen.VRage.Library.UI;
using Keen.VRage.Library.UI.PropertyInspector;
using Keen.VRage.Library.Utils;
using Keen.VRage.Multiplayer.SecureIds;
using Keen.VRage.UI.Shared.ObjectInspector.Core;
using MonoMod.RuntimeDetour;

namespace SentryHose;

public sealed partial class HosePlugin
{
    private readonly Dictionary<EntityId,ConnectorComponent> terminalIds=[];
    private readonly Queue<(ConnectorComponent socket,int metres)> settings=[];
    private readonly HashSet<ConnectorComponent> manual=[];
    private static readonly FieldInfo selection=typeof(ControlPanelViewModel).GetField("_inspectedBlocks",BindingFlags.NonPublic|BindingFlags.Instance)!;
    private void InstallPanel()
    {
        var serverType=typeof(ControlPanelEntityModel).Assembly.GetType(typeof(ControlPanelEntityModel).FullName+"Server",true)!;
        hooks.Add(new Hook(serverType.GetConstructors().Single(),ObserveBlock));
        hooks.Add(new Hook(typeof(ControlPanelViewModel).GetMethod("UpdateBlockDetailsInfo",BindingFlags.NonPublic|BindingFlags.Instance)!,ShowControls));
        hooks.Add(new Hook(typeof(LocalizationPackage).GetMethod("TryGetBaseCultureTexts")!,AddCulture));
    }

    private delegate bool GetCulture(LocalizationPackage package,out DictionaryReader<StringId,ContentText> texts);
    private bool AddCulture(GetCulture original,LocalizationPackage package,out DictionaryReader<StringId,ContentText> texts)
    {
        if(!original(package,out texts)) return false;
        var entries=new Dictionary<StringId,ContentText>();
        foreach(var e in texts) entries[e.Key]=e.Value;
        foreach(var e in English()) if(!entries.ContainsKey(e.Key)) entries[e.Key]=new ContentText {Text=e.Value,ContentId="Sentry Hose"};
        texts=entries;
        return true;
    }

    private delegate void CreateModel(ControlPanelEntityModel model,Entity e,ControlPanelGridModel grid,EntityId id,ImmutableArray<SubclassOf<BlockDetailModel>> types,ControlPanelGroupModel? group);
    private void ObserveBlock(CreateModel original,ControlPanelEntityModel model,Entity e,ControlPanelGridModel grid,EntityId id,ImmutableArray<SubclassOf<BlockDetailModel>> types,ControlPanelGroupModel? group)
    {
        original(model,e,grid,id,types,group);
        if(Port.IsReel(e) && e.TryGet<ConnectorComponent>() is {} socket)
            lock(gate) terminalIds[id]=socket;
    }

    public sealed class HoseActions : ConnectorBlockDetailModel
    {
        internal Action<int>? Set;
        [Button("Toggle"),Label("Automatic rewind")] public void Automatic()=>Set?.Invoke(0);
        [Button("Show"),Label("Hose status")] public void Status()=>Set?.Invoke(-1);
        [Button("Connect"),Label("Hose")] public void Attach()=>Set?.Invoke(-3);
        [Button("Retract"),Label("Reel")] public void Rewind()=>Set?.Invoke(-2);
    }

    private void ShowControls(Action<ControlPanelViewModel> original,ControlPanelViewModel vm)
    {
        original(vm);
        try
        {
            if(vm.Inspector is not {} inspector || selection.GetValue(vm) is not List<ControlPanelEntityViewModel> {Count:1} blocks)return;
            lock(gate)
            {
                if(!terminalIds.TryGetValue(blocks[0].Model.EntityId,out var socket))return;
                inspector.Show(inspector.Title,vm.DetailModels.Where(m=>m is not ConnectorBlockDetailModel && m is not MechanicalBlockAlignmentDetailModel).Cast<IAccessible>().ToList());
                Populate(inspector,socket);
                var buttons=inspector.PropertyElements.OfType<MethodPropertyElement<HoseActions>>().ToArray();
                if(buttons.Length==4)
                {
                    statusButton=new(buttons[0]);
                    panelSocket=socket;
                    lastStatus=null;
#if HOSE_SMOKE
                    if(step==98)_=TestButtons(buttons);
#endif
                }
            }
        }
        catch(Exception ex){Log("Hose panel "+ex.Message);}
    }
    private HoseActions Populate(TerminalInspectorViewModel inspector,ConnectorComponent socket)
    {
        var actions=new HoseActions{Set=value=>{lock(gate)settings.Enqueue((socket,value));
#if HOSE_SMOKE
            Log($"Panel pressed {value}");
#endif
            }};
        var member=new ObjectManipulator(actions).Root;
        foreach(string action in new[]{"Status","Attach","Rewind","Automatic"})
            PropertyElementFactory.GenerateMethodPropertyElement(member,typeof(HoseActions).GetMethod(action)!,inspector);
        return actions;
    }
    private WeakReference<MethodPropertyElement<HoseActions>>? statusButton;
    private ConnectorComponent? panelSocket;
    private string? lastStatus;
    private string Describe(Port a,Line? line)=>
        $"{(a.Powered?"":"No power | ")}{line?.hose.Phase??HosePhase.Stowed} | {a.Capacity} m | Auto rewind {(Auto(a)?"on":"off")}";
    private void RefreshStatus()
    {
        if(panelSocket is not {} socket)return;
        if(statusButton==null || !statusButton.TryGetTarget(out var button) || !terminalIds.ContainsValue(socket))
        {
            panelSocket=null;
            statusButton=null;
            return;
        }
        var a=cached.Find(p=>p.Reel && (p.Position-socket.WorldSpacePivotTransform.Position).Length()<.2);
        if(a==null)return;
        var label=Describe(a,lines.Find(l=>l.Busy(a.Socket.Entity)));
        if(lastStatus==label)return;
        lastStatus=label;
        Avalonia.Threading.Dispatcher.UIThread.Post(()=>button.Content=label);
    }
    private void ApplySettings()
    {
        while(settings.TryDequeue(out var cmd))
        {
            if(!terminalIds.ContainsValue(cmd.socket))continue;
            var a=cached.Find(p=>p.Reel && (p.Position-cmd.socket.WorldSpacePivotTransform.Position).Length()<.2);
            if(a==null) continue;
            var line=lines.Find(l=>l.Busy(a.Socket.Entity));
            if(cmd.metres is -2 or -3){orders.Enqueue((cmd.socket,cmd.metres==-3));continue;}
            if(cmd.metres==0 && !manual.Remove(a.Socket))manual.Add(a.Socket);
            Say(Describe(a,line));
        }
    }
    private bool Auto(Port a)=>config.AutoRetract!=manual.Contains(a.Socket);
}
