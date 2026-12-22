using Keen.VRage.Library.Mathematics;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.Game2.Simulation.GameSystems;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks.MechanicalBlocks;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks.ResourceDistribution.Conveyors;
using Keen.Game2.Simulation.WorldObjects.CubeGrids.ResourceDistribution.Conveyors;
using Keen.VRage.DCS.Components;
using Keen.VRage.Core.Game.Systems;
using System.Reflection;
using Keen.VRage.Library.Reflection.DependencyInjections;
using System.Runtime.CompilerServices;

namespace SentryHose;

public sealed partial class HoseSystem
{
    static string Escape(string name)=>name.Replace("%","%25").Replace("/","%2F").Replace(" ","%20");
    static string Unescape(string name)=>name.Replace("%20"," ").Replace("%2F","/").Replace("%25","%");
    private bool dirty=true;
    private List<Port> cached=[];
    private int age;
    private void Refresh(Session world)
    {
        if(!dirty && ++age<30) return;
        cached=Ports(world).ToList();
        dirty=false;
        age=0;
    }
    private const string Prefix="SentryHose/v1/";
    private sealed record Entry(Entity Source, Entity? Target,int Length,string Address="",bool Flip=false,int Index=0)
    {
        internal int WaitForPower;
        internal Port? HostSource,HostTarget;
        internal bool Applied;
    }
    // SE2 can deserialize a reference to a streamed block as a stub. Match its saved
    // pivot AND occupied cell only during load, before another block can be placed.
    private static string Address(Port port)
    {
        var c=port.Entity.Get<CubeBlockComponent>().AABB.Min;
        var p=port.Position;
        return FormattableString.Invariant($"{Math.Round(p.X*1000)},{Math.Round(p.Y*1000)},{Math.Round(p.Z*1000)},{c.X},{c.Y},{c.Z}");
    }
    private readonly ConditionalWeakTable<EntityNameSessionComponent,List<Entry>> pending=new();

    static readonly FieldInfo NameMap=typeof(EntityNameSessionComponent).GetField("_entityNames",BindingFlags.Instance|BindingFlags.NonPublic)!;
    EntityNameSessionComponent? loaded;
    private void Store(Session world){
        var names=world.SessionComponents.Get<EntityNameSessionComponent>();
        var map=(Dictionary<string,Entity>)NameMap.GetValue(names)!;
        var ob=new EntityNameSessionComponentObjectBuilder();
        lock(gate)
        {
            if(server==null || server.SessionComponents?.TryGet<EntityNameSessionComponent>()!=names) return;
            try
            {
                var entries=new Dictionary<Entity,Entry>();
                if(pending.TryGetValue(names,out var queue))
                    foreach(var e in queue) if(e.Source.CompositionData!=null) entries[e.Source]=e;
                if(lengths.Count!=0 || manual.Count!=0)
                {
                    var ports=Ports(server).Where(p=>p.Reel).ToList();
                    foreach(var socket in lengths.Keys.Union(manual))
                    {
                        var local=cached.Find(p=>p.Socket==socket);
                        if(local==null) continue;
                        var host=ports.Find(p=>(p.Position-local.Position).Length() < 0.12);
                        if(host!=null) entries.TryAdd(host.Socket.Entity,new(host.Socket.Entity,null,host.Capacity,Flip:manual.Contains(socket)));
                    }
                }
                foreach(var line in lines)
                    if(line.simulation is {} pair && line.hose.Phase==HosePhase.Connected)
                        entries[pair.A.Socket.Entity]=new(pair.A.Socket.Entity,pair.B.Entity,line.hose.Length,Address(pair.A)+";"+Address(pair.B)+(pair.B.Face is {} d?"~"+Escape(d.Name!):""),Flip:line.display!=null && manual.Contains(line.display.A.Socket),Index:(int)Math.Round(line.indexAngle/(Math.PI/4)));
                int n=0;
                foreach(var e in entries.Values)
                {
                    var location=e.Address;
                    if(location=="" && e.Source.CompositionData!=null && Port.From(e.Source) is {} a)
                        location=Address(a)+";"+(e.Target?.CompositionData!=null && Port.From(e.Target) is {} b ? Address(b) : "");
                    if(location=="") continue;
                    // The record ID is opaque to v1 readers. Preserve the bayonet
                    // orientation here without changing the address or length fields.
                    string key=Prefix+(n++)+"."+e.Index+"/"+e.Length+"/"+location+(e.Flip?"!":"");
                    ob.NamedEntities.TryAdd(key+"/a",e.Source);
                    if(e.Target!=null)ob.NamedEntities.TryAdd(key+"/b",e.Target);
                }

                foreach(var key in map.Keys.Where(k=>k.StartsWith(Prefix,StringComparison.Ordinal)&&!ob.NamedEntities.ContainsKey(k)).ToArray())map.Remove(key);
                foreach(var p in ob.NamedEntities)map[p.Key]=p.Value;
            }
            catch(Exception e){Log("Hose save: "+e);}
        }
    }

    private void LoadLines(EntityNameSessionComponent names){
        if(loaded==names)return;
        var ob=new EntityNameSessionComponentObjectBuilder();
        foreach(var p in (Dictionary<string,Entity>)NameMap.GetValue(names)!)
            if(p.Key.StartsWith(Prefix,StringComparison.Ordinal))ob.NamedEntities.Add(p.Key,p.Value);
        loaded=names;
        var queue=Decode(ob);
        if(queue.Count>0) {pending.AddOrUpdate(names,queue);Log($"Loaded {queue.Count} hose settings");}
    }
    private static List<Entry> Decode(EntityNameSessionComponentObjectBuilder ob)
    {
        var queue=new List<Entry>();
        foreach(var key in ob.NamedEntities.Keys.Where(k=>k.StartsWith(Prefix,StringComparison.Ordinal)).ToArray())
        {
            if(key.Split('/').Length!=6 || !key.EndsWith("/a") || !int.TryParse(key.Split('/')[3],out int metres) || metres is not (5 or 10 or 20 or 25 or 50 or 150 or 250))continue;
            ob.NamedEntities.TryGetValue(key[..^1]+"b",out var b);
            var fields=key.Split('/');
            var id=fields[2].Split('.');
            int index=id.Length==2 && int.TryParse(id[1],out int value)?value%8:0;
            if(ob.NamedEntities[key] is {} a) queue.Add(new(a,b,metres,fields[4].TrimEnd('!'),fields[4].EndsWith('!'),index));
        }
        foreach(var key in ob.NamedEntities.Keys.Where(k=>k.StartsWith(Prefix,StringComparison.Ordinal)).ToArray())ob.NamedEntities.Remove(key);
        return queue;
    }
    private int attempts,restoreDelay;
    private EntityNameSessionComponent? restoreReady;

    private static bool Ready(Port port,out Vector3D position)
    {
        position=default;
        if(!port.Registered)return false;
        // A streamed mechanical pivot can lag behind its conveyor.
        try {position=port.Position;return true;}
        catch(NullReferenceException){return false;}
    }

    // Only enumerate the host scene on its own simulation thread. During
    // startup the server can be constructing archetypes while the client
    // ticks. The gate protects this handoff, not engine-internal changes.
    private void PrepareRestore(Session host)
    {
        if(restoreReady!=null || host.SessionComponents?.TryGet<EntityNameSessionComponent>() is not {} names ||
            !pending.TryGetValue(names,out var queue))return;
        if(restoreDelay>0){restoreDelay--;return;}
        restoreDelay=29;
        var hosts=Ports(host).Where(p=>Ready(p,out _)).ToList();
        List<Port>? surfaces=null;
        Port? Resolve(Entity entity,string address)
        {
            int split=address.IndexOf('~');
            if(split<0)return hosts.Find(p=>p.Entity==entity) ?? hosts.Find(p=>Address(p)==address);
            string name=Unescape(address[(split+1)..]);
            if(entity.CompositionData!=null && Port.Faces(entity).FirstOrDefault(f=>f.Face?.Name==name && Ready(f,out _)) is {} direct)
                return direct;
            surfaces??=host.GetEntitiesOfType<ConveyorComponent>().SelectMany(Port.Faces).Where(f=>Ready(f,out _)).ToList();
            string position=address[..split];
            return surfaces.Find(f=>f.Face?.Name==name && Address(f)==position);
        }
        localPorts.Clear();
        foreach(var port in cached)
            if(port.Registered && ServerCopy(host,port.Entity) is {} remote)
                localPorts[remote]=port;
        foreach(var entry in queue){
            entry.HostSource=entry.HostTarget=null;
            var coords=entry.Address.Split(';');
            if(coords.Length!=2)continue;
            entry.HostSource=Resolve(entry.Source,coords[0]);
            if(entry.HostSource!=null && entry.Target!=null)entry.HostTarget=Resolve(entry.Target,coords[1]);
        }
        restoreReady=names;
    }
    readonly Dictionary<Entity,Port> localPorts=new();
    private void Restore(Session world)
    {
        if(restoreReady is not {} names)return;
        restoreReady=null;
        if(!pending.TryGetValue(names,out var queue))return;
        Port? LocalPort(Port? host)
        {
            if(host==null || !Ready(host,out var pivot))return null;
            if(host.Face is {} face)return FindSurface(world,pivot,face.Name!);
            if(localPorts.TryGetValue(host.Entity,out var copy) && Ready(copy,out _))return copy;
            return cached.Where(p=>Ready(p,out var local) && p.Reel==host.Reel && (pivot-local).Length() < 0.18)
                .MinBy(p=>(p.Position-pivot).Length());
        }
        for(int i=queue.Count-1;i>=0;i--)
        {
            var entry=queue[i];
            if(LocalPort(entry.HostSource) is not {Reel:true} a)continue;
            lengths[a.Socket]=a.Capacity;
            if(!entry.Applied && entry.Flip)manual.Add(a.Socket);
            entry.Applied=true;
            if(entry.Target!=null)
            {
                if(LocalPort(entry.HostTarget) is not {Reel:false} b)continue;
                var pair=new Bridge(a,b,b.Face==null?null:entry.HostTarget);
                // The pivots can exist several ticks before the distributor
                // starts supplying power. Give both worlds time to initialize.
                // Never reattach a line after a player takes either end.
                if(!Busy(a.Entity) && !Busy(b.Entity) && a.Fits(b) &&
                    a.System!=b.System && pair.Span<=a.Capacity){
                    if(!a.Usable || !b.Usable || !a.Powered || !pair.ReceiverPowered || a.Node<0 || b.Node<0){
                        if(++entry.WaitForPower<=20)continue;
                        Log("Saved hose parked because power or conveyor is unavailable");
                    }
                    else if(pair.Attach(a.Capacity)){
                        var line=new Line{display=pair,sourcePivot=a.Position,targetPivot=b.Position,visible=true,
                            indexAngle=entry.Index*(Math.PI/4),transitionStart=Environment.TickCount64-Line.LockCompleteMs-100};
                        line.hose.Select(a.Capacity);
                        line.hose.Grab();
                        line.hose.RequestLink();
                        lines.Add(line);
                    }else if(++entry.WaitForPower<=20)continue;
                    else Log("Saved hose unavailable: "+pair.Refusal(a.Capacity));
                }
            }
            queue.RemoveAt(i);
        }
        if(queue.Count==0 || ++attempts>60){
            pending.Remove(names);
            localPorts.Clear();
            if(queue.Count>0)Log($"Restore expired with {queue.Count} unresolved records, {queue.Count(e=>e.Target!=null)} attached");
        }
    }
}
