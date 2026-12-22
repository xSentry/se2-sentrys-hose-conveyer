using System;
using System.Collections;
using System.Linq;
using System.Collections.Generic;
using System.Reflection;
using Keen.Game2.Simulation.StreamedUI.Terminal.ControlPanel;
using Keen.Game2.Simulation.StreamedUI.Terminal.ControlPanel.BlockDetails;
using Keen.VRage.Core.Game.Components;
using Keen.VRage.Core.Game.Systems;
using Keen.VRage.DCS.Components;
using Keen.VRage.DCS.Definitions;
using Keen.VRage.DCS.ObjectBuilders;
using Keen.VRage.Library.Reflection.DependencyInjections;
using Socket=Keen.Game2.Simulation.WorldObjects.CubeBlocks.MechanicalBlocks.ConnectorComponent;
using Panel=Keen.Game2.Simulation.StreamedUI.Terminal.ControlPanel.StreamedControlPanelSessionComponent;

using System.Collections.Immutable;
using System.Reflection;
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

namespace SentryHose;

public sealed partial class HoseSystem
{
    const BindingFlags PrivateInstance=BindingFlags.Instance|BindingFlags.NonPublic;
    readonly HashSet<object> prepared = new();
    private readonly Queue<(ConnectorComponent socket,int metres)> settings=[];
    private readonly HashSet<ConnectorComponent> manual=[];
    private string Describe(Port a,Line? line)=>
        $"{(a.Powered?"":"No power | ")}{line?.hose.Phase??HosePhase.Stowed} | {a.Capacity} m | Auto rewind {(Auto(a)?"on":"off")}";
    private void ApplySettings()
    {
        while(settings.TryDequeue(out var cmd))
        {

            var a=cached.Find(p=>p.Reel && (p.Position-cmd.socket.WorldSpacePivotTransform.Position).Length() < 0.2);
            if(a==null) continue;
            var line=lines.Find(l=>l.Busy(a.Socket.Entity));
            if(cmd.metres is -2 or -3){orders.Enqueue((cmd.socket,cmd.metres==-3));continue;}
            if(cmd.metres==0 && !manual.Remove(a.Socket))manual.Add(a.Socket);
            BackpackNotice(Describe(a,line));
        }
    }
    private bool Auto(Port a)=>config.AutoRetract!=manual.Contains(a.Socket);
    // Each session caches a list of model factories per block composition.
    // Replace only our entry, leaving the global index and stock connectors alone.
    void PreparePanel(Session host,Entity entity) {
        var composition=entity.GetComposition();
        if(!prepared.Add(composition))return;
        try {
            var panel=host.SessionComponents.Get<Panel>();
            typeof(Panel).GetMethod("IsBlockEligible",PrivateInstance,null,new[]{typeof(Entity)},null).Invoke(panel,new object[]{entity});
            var cache=typeof(Panel).GetField("_compositionToDetailsCache",PrivateInstance).GetValue(panel);
            var list=(IList)cache.GetType().GetProperty("Item").GetValue(cache,new object[]{composition});
            for(int i=0;i<list.Count;i++){
                var item=list[i];
                var type=item.GetType();
                var original=(BlockDetailViewModelInfo)type.GetProperty("ViewModel").GetValue(item);
                var model=original.Type.Type;
                if(!typeof(ConnectorBlockDetailModel).IsAssignableFrom(model) &&
                   !typeof(MechanicalBlockAlignmentDetailModel).IsAssignableFrom(model))continue;
                var custom=new BlockDetailViewModelInfo{
                    Type=original.Type,Actions=original.Actions,Dtor=original.Dtor,Dependencies=original.Dependencies,
                    Ctor=(view,block)=>{
                        original.Ctor(view,block);
                        if(block.TryGet<Socket>() is {} port && Port.IsReel(port.Entity))Bind(view,port);
                    }
                };
                list[i]=Activator.CreateInstance(type,custom,type.GetProperty("OrderingPriority").GetValue(item),type.GetProperty("Dependencies").GetValue(item));
                Log("Panel bound "+model.Name);
            }
        } catch(Exception error){ Log("Panel unavailable: "+error); }
    }

    void Bind(BlockDetailModel view,Socket port) {
        try {
            var change=view.GetType().GetEvent("PropertyChanged");
            var original=view.GetType().GetMethod("OnPropertyChanged",PrivateInstance|BindingFlags.DeclaredOnly).CreateDelegate(change.EventHandlerType,view);
            void Changed(object sender,object args) {
                var key=(string)args.GetType().GetProperty("PropertyName").GetValue(args);
                lock(gate)switch(key) {
                    case "ConnectButton": settings.Enqueue((port,-3)); break;
                    case "DisconnectButton": settings.Enqueue((port,-2)); break;
                    case "StartAligningButton": settings.Enqueue((port,0)); break;
                    case "StopAligningButton": settings.Enqueue((port,-1)); break;
                    default: original.DynamicInvoke(sender,args); break;
                }
            }
            Action<object,object> action=Changed;
            var handler=action.Method.CreateDelegate(change.EventHandlerType,action.Target);
            change.AddEventHandler(view,handler);
            change.RemoveEventHandler(view,original);
            if(view is ConnectorBlockDetailModel details){
                status[port]=new(details);
                details.IsConnected=Busy(port.Entity);
            }
            if(view is MechanicalBlockAlignmentDetailModel alignment){
                alignment.CanTryStartAligning=true;
                alignment.CanTryStopAligning=true;
            }
        } catch(Exception error) {Log("Panel event unavailable: "+error);}
    }
}
