using System.Numerics;

namespace SentryHose;

// Direct-mapped, exact and directional. Begin a new generation for every
// world snapshot, radius or filter change. Collisions just evict entries.
internal sealed class SweepCache
{
    private readonly (uint generation, Vector3 start, Vector3 end, float hit)[] entries=new (uint,Vector3,Vector3,float)[4096];
    private uint generation;
    internal void Begin()
    {
        if(++generation==0){Array.Clear(entries);generation=1;}
    }
    internal float Cast(Vector3 a,Vector3 b,Route.Cast query)
    {
        int key=HashCode.Combine(a,b)&(entries.Length-1);
        ref var item=ref entries[key];
        if(item.generation==generation && item.start==a && item.end==b)return item.hit;
        float hit=query(a,b);
        item=(generation,a,b,hit);
        return hit;
    }
}
