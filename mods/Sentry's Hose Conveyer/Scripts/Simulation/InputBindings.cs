using System.Collections;
using Keen.Game2.Client.UI.TerminalScreen;
using Keen.Game2.Simulation.WorldObjects.CubeGrids.ResourceDistribution.Conveyors;
using System.Reflection;
using Keen.Game2.Client.GameSystems.Interaction;
using Keen.Game2.Client.WorldObjects.Shared;
using Keen.Game2.Simulation.StreamedUI.Terminal;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks.ResourceDistribution.Conveyors;
using Keen.VRage.Core.Game.Systems;
using Keen.VRage.Core.Game.Components;
using Keen.VRage.Library.Reflection.DependencyInjections;
using Selection=Keen.Game2.Client.WorldObjects.Shared.PlayerKeybindsInputHandlerDefinition;
namespace SentryHose;

public sealed partial class HoseSystem
{
    // Keep the original handler and activation flags. Only replace the binding
    // on the player's current context while the hose owns this interaction.
    sealed class Binding
    {
        IDictionary? handlers;
        object? action,previous,installed;
        Action? trigger;
        void OnButton<T>(bool pressed,T activation){if(pressed)trigger?.Invoke();}
        internal void Restore(){
            if(handlers!=null && Equals(handlers[action!],installed))handlers[action!]=previous;
            handlers=null;action=previous=installed=trigger=null;
        }
        internal bool Take(object context,object key,Action callback){
            var table=(IDictionary)context.GetType().GetField("_handlers",PrivateInstance)!.GetValue(context)!;
            if(handlers==table && Equals(action,key) && Equals(table[key],installed))return true;
            if(table[key] is not {} old)return false;
            var type=old.GetType();
            var original=(Delegate)type.GetField("Item1")!.GetValue(old)!;
            var parameters=original.Method.GetParameters();
            if(parameters.Length!=2 || parameters[0].ParameterType!=typeof(bool))return false;
            var method=typeof(Binding).GetMethod(nameof(OnButton),PrivateInstance)!.MakeGenericMethod(parameters[1].ParameterType);
            var replacement=method.CreateDelegate(original.GetType(),this);
            var entry=Activator.CreateInstance(type,replacement,type.GetField("Item2")!.GetValue(old));
            Restore();
            handlers=table;action=key;previous=old;trigger=callback;installed=entry;
            table[key]=entry;
            return true;
        }
    }
    readonly Binding primary=new(),inventory=new();
    bool bindingsFailed;
    void BindKeys(Session world){
        if(bindingsFailed)return;
        try{
            var component=localBody?.Entity.TryGet<InteractorEntityComponent>();
            if((captureUse || carryingInput) && config.Grab=="F" && component!=null && useAction?.GetValue(component) is UseAction use &&
                typeof(InteractorEntityComponent).GetField("_actionInputContext",PrivateInstance)?.GetValue(component) is {} context &&
                typeof(UseAction).GetField("_definition",PrivateInstance)?.GetValue(use) is UseActionDefinition def)
                _ = primary.Take(context,typeof(UseActionDefinition).GetProperty("InteractPrimary")!.GetValue(def)!,()=>Interlocked.Exchange(ref pendingUse,1));
            else primary.Restore();
            if(lines.Any(l=>l.hose.Phase==HosePhase.Backpack && l.wearer==localBody)){
                foreach(var e in world.GetEntitiesOfType<PlayerKeybindsInputHandlerComponent>()){
                    var handler=e.Get<PlayerKeybindsInputHandlerComponent>();
                    var type=typeof(PlayerKeybindsInputHandlerComponent);
                    if(type.GetProperty("TerminalTarget",PrivateInstance)?.GetValue(handler)!=localBody?.Entity)continue;
                    var definition=(Selection)type.GetField("_definition",PrivateInstance)!.GetValue(handler)!;
                    var contexts=(IDictionary)type.GetField("_inputContexts",PrivateInstance)!.GetValue(handler)!;
                    foreach(var item in definition.ScreenSelections)
                        if(item.Screen is Selection.CharacterScreenSelection {Panel:CharacterScreenMode.Character})
                            foreach(var input in contexts.Values)
                                if(inventory.Take(input,item.GetType().GetProperty("Action")?.GetValue(item)??item.GetType().GetField("Action")!.GetValue(item)!,OpenInventory))return;
                }
            }
            inventory.Restore();
        }catch(Exception error){
            primary.Restore();inventory.Restore();bindingsFailed=true;Log("Input binding failed "+error);
        }
    }
    void OpenInventory(){
        var worn=lines.Find(l=>l.hose.Phase==HosePhase.Backpack && l.wearer==localBody);
        if(client==null || worn?.held is not {Powered:true,Free:true} reel || localBody==null)return;
        var dummy=Port.Dummies(reel.Conveyor).FirstOrDefault(d=>ConveyorElementTranslator.TryGetSubgraphNodeIdFromDummy(d,reel.Entity,out var id) &&
            id==reel.Entity.Get<MechanicalConveyorComponent>().Definition.SubgraphNodeId);
        _=client.Get<TerminalControllerSessionComponent>().ToggleTerminal(
            new Selection.GridScreenSelection{Panel=GridScreenMode.Inventory},reel.Entity,localBody.Entity,dummy);
    }
}
