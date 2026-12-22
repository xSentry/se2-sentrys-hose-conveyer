using Keen.VRage.DCS.Definitions;
using Keen.VRage.Library.Definitions;
using Keen.Game2.Client.WorldObjects.CubeBlocks.MechanicalBlocks;
using System;
using System.Linq;
using System.Reflection;
using System.Collections.Immutable;
using Keen.VRage.Core;
using Keen.VRage.Core.Model;
using Keen.VRage.Core.Game.Components;
using Keen.VRage.Core.Game.Systems;
using Keen.VRage.Library.Utils;
using Keen.VRage.Library.Mathematics;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks.Models;

namespace SentryHose;

// Retail 4.1 exposes the block renderer but omits VRage.Render from the
// script references. Bind the session's public render contract once.
internal sealed class RenderContracts
{
    static readonly Type Contract = Type.GetType("Keen.VRage.Render.Contracts.RenderContracts, VRage.Render",true);
    static readonly MethodInfo NewRoot = Contract.GetMethod("CreateRootEntity");
    static readonly MethodInfo NewModel = Contract.GetMethod("CreateModelEntity");
    static readonly PropertyInfo Model = typeof(BlockModelComponent).GetProperty("Model");
    internal readonly object Service;
    internal RenderContracts(Session world) { Service = world.TryGet(Contract); }
    internal RootEntity CreateRootEntity(string name,in WorldTransform pose,bool autoActivate) =>
        new(NewRoot.Invoke(Service,new object[]{name,pose,autoActivate}));

    internal static BlockModelComponent? Block(Keen.VRage.DCS.Components.Entity? e)=>
        e?.Components.OfType<BlockModelComponent>().FirstOrDefault();
    static readonly object Glow=Activator.CreateInstance(Type.GetType("Keen.VRage.Render.Data.HighlightProperties, VRage.Render",true)!,
        new ColorSRGB{PackedValue=218169343},3f)!;
    internal IDisposable? Highlight(ModelEntity model){
        var system=Contract.GetMethod("GetMeshEffectSystem")!.Invoke(Service,null)!;
        var method=system.GetType().GetMethods().Single(m=>m.Name=="CreateHighlight" && m.GetParameters().Length==3);
        return (IDisposable?)method.Invoke(system,new object[]{model.Handle,Glow,StringId.Get("Stowed")});
    }
    internal static IDisposable? Section(object renderer,string section){
        var method=renderer.GetType().GetInterfaces().Single(i=>i.Name=="IHighlightable").GetMethod("AddHighlight")!;
        var id=Nullable.GetUnderlyingType(method.GetParameters()[1].ParameterType)!;
        return (IDisposable?)method.Invoke(renderer,new object[]{Glow,Activator.CreateInstance(id,StringId.Get(section))!});
    }
    internal ModelEntity CreateModelEntity(string name,BlockModelComponent block,RelativeTransform offset,RootEntity root) {
        ResourceHandle handle=(ResourceHandle<ModelAsset>)Model.GetValue(block);
        return new(NewModel.Invoke(Service,new object[]{name,handle,offset,root.Value,Type.Missing,Type.Missing,null}));
    }
    internal sealed class RootEntity(object value) : IDisposable {
        internal readonly object Value=value;
        delegate void Move(in WorldTransform pose);
        readonly Move update=value.GetType().GetMethod("UpdateTransform").CreateDelegate<Move>(value);
        internal void UpdateTransform(in WorldTransform pose)=>update(in pose);
        internal void Activate()=>Value.GetType().GetMethod("Activate").Invoke(Value,null);
        public void Dispose()=>((IDisposable)Value).Dispose();
    }
    internal sealed class ModelEntity(object value) : IDisposable {

        internal object Handle=>value;
        internal void SetVisibleParts(ImmutableArray<StringId> ids)=>value.GetType().GetMethod("SetVisibleParts").Invoke(value,new object[]{ids});
        public void Dispose()=>((IDisposable)value).Dispose();
    }
}
