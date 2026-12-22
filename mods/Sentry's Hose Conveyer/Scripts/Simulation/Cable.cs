using System.Runtime.CompilerServices;
using System.Numerics;

namespace SentryHose;

// A rigid capsule's inverse inertia per unit mass in its principal frame.
// Work in velocity impulses (N s/kg) so different link masses can share the solver.
internal static class Contact
{
    internal static Vector3 Inertia(Vector3 moment,Vector3 axis,float transverse,float axial)
        =>moment*transverse+axis*(Vector3.Dot(moment,axis)*(axial-transverse));

    internal static Vector3 Resolve(ref Vector3 velocity,ref Vector3 spin,Vector3 axis,Vector3 arm,
        Vector3 normal,Vector3 surface,float transverse,float axial,float bounce,float friction,float massRatio=0)
    {
        var relative=velocity+Vector3.Cross(spin,arm)-surface;
        float speed=Vector3.Dot(relative,normal);
        if(speed>=0)return default;
        float Mobility(Vector3 direction){
            var moment=Vector3.Cross(arm,direction);
            return 1+massRatio+Vector3.Dot(moment,Inertia(moment,axis,transverse,axial));
        }
        float impulse=-speed*(speed<-.55f?1+bounce:1)/Mobility(normal);
        var push=normal*impulse;
        var slip=relative-normal*speed;
        float sliding=slip.Length();
        if(sliding > 0.0001f){
            var tangent=slip/sliding;
            push-=tangent*Math.Min(impulse*friction,sliding/Mobility(tangent));
        }
        velocity+=push;
        spin+=Inertia(Vector3.Cross(arm,push),axis,transverse,axial);
        return push;
    }

    internal static Vector3 Limit(Vector3 v,float bound)
        =>v.LengthSquared()>bound*bound?Vector3.Normalize(v)*bound:v;
}

// Articulated finite cylinders. Gravity and solid contacts set the equilibrium
// path. Each link stores linear and angular motion relative to that path.
// Ball joints transmit impulse; neither a bump nor release resets the chain.
internal sealed class Cable
{
    private struct Link
    {
        public Vector3 X,Arm,V,W,Before,OldArm,Rest,Base,Transport;
    }
    private Link[] links=[];
    private Vector3[] displacement=[];
    private int count;
    private float half,invI,diameter,axial;
    private Vector3 lastTip,lastSpeed;
    internal readonly Route Shape=new();
    internal int Count=>count;
    internal Vector3 Center(int i)=>links[i].X;
    internal Vector3 Joint(int i)=>links[i].X+links[i].Arm;
    internal void Share(int i,Vector3 delta)=>links[i].V-=delta;
    // Keep linear mass density independent of the number of links.
    internal float LinkMass=> 0.25f*(2*half/.145f);
    // Keep probes and contact velocities on the swept guide when tension
    // has already reduced the visible wave amplitude to zero.
    internal void Tauten()
    {
        Shape.Clear();Peak=0;
        for(int i=0;i<count;i++){
            ref var l=ref links[i];
            l.X=l.Base;l.Arm=l.Rest;
            l.V=l.W=default;
        }
    }

    internal void Rest()
    {
        lastSpeed=default;
        for(int i=0;i<count;i++){
            ref var l=ref links[i];
            l.V=l.W=l.Transport=default;
        }
    }
    internal float Peak{get;private set;}
    internal void Reset(){count=0;Shape.Clear();Peak=0;lastSpeed=default;}

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    internal void Fit(Route guide,Vector3 movement,float dt)
    {
        if(guide.Length < 0.32f){Reset();return;}
        // Scale the physics mesh with the tube. Render ribs remain independent.
        diameter=guide.HeavyHead?.306f:.153f;
        Shape.HeavyHead=guide.HeavyHead;
        int n=Math.Clamp((int)MathF.Ceiling(guide.Length/(guide.HeavyHead?.24f:.145f)),4,1050);
        bool init=count==0 || movement.LengthSquared()>16 || dt > 0.15f;
        if(!init && n>count*.85f && n<count*1.14f)n=count;
        int old=init?0:count;
        if(n>links.Length){
            Array.Resize(ref links,n+24);
            displacement=new Vector3[n+25];
        }
        half=.5f*guide.Length/n;
        invI=12/(4*half*half+.75f*diameter*diameter);
        axial=8/(diameter*diameter);
        // Re-index from the coupling when hose pays through the outlet.
        int keep=Math.Min(n,old);
        if(keep>0 && old!=n)Array.Copy(links,old-keep,links,n-keep,keep);
        var a=guide.Path[0];
        int seg=1;
        float walked=0;
        for(int i=0;i<n;i++){
            float s=(i+1)*half*2;
            while(seg<guide.Path.Count-1){
                float span=Vector3.Distance(guide.Path[seg-1],guide.Path[seg]);
                if(walked+span>=s)break;
                walked+=span;seg++;
            }
            var p=guide.Path[seg-1];var q=guide.Path[seg];
            var b=Vector3.Lerp(p,q,Math.Clamp((s-walked)/Math.Max(.000001f,Vector3.Distance(p,q)),0,1));
            ref var l=ref links[i];
            var center=(a+b)*.5f;
            var arm=(b-a)*.5f;
            if(i<n-keep || Vector3.Dot(arm,l.Rest)<0 || (center-l.Base).LengthSquared()>1){
                l=new Link{X=center,Arm=arm};
            }else{
                var flow=Contact.Limit((center-l.Base+movement)/Math.Max(.002f,dt),180);
                l.Transport=Vector3.Lerp(l.Transport,flow,1-MathF.Exp(-dt*30));
                l.X+=center-l.Base;
                l.Arm=Unit(arm+l.Arm-l.Rest,arm)*arm.Length();
            }
            l.Base=center;l.Rest=arm;
            a=b;
        }
        count=n;
        if(old>0 && dt > 0.001f){
            var v=(a-lastTip+movement)/dt;
            var kick=Contact.Limit(v-lastSpeed,5);
            var axis=Unit(links[n-1].Rest,Vector3.UnitZ);
            links[n-2].V-=(kick-axis*Vector3.Dot(axis,kick))*.65f;
            lastSpeed=v;
        }else lastSpeed=default;
        lastTip=a;
    }
    private static Vector3 Unit(Vector3 v,Vector3 fallback)=>v.LengthSquared()>1e-10f?Vector3.Normalize(v):fallback;
    internal Vector3 Hit(int i,Vector3 point,Vector3 normal,Vector3 surface,float overlap,float massRatio=0)
    {
        ref var l=ref links[i];
        var push=Contact.Resolve(ref l.V,ref l.W,Unit(l.Arm,Vector3.UnitX),point-l.X,normal,surface-l.Transport,invI,axial,.22f,.47f,massRatio);
        l.X+=normal*Math.Clamp(overlap,0,.045f);
        return push;
    }

    private void Rotate(ref Link l,Vector3 torque)
    {
        var angle=Vector3.Cross(torque*invI,l.Arm);
        l.Arm=Unit(l.Arm+angle,l.Rest)*l.Rest.Length();
    }

    // Broad phase on the longest world axis. The narrow phase uses
    // closest points on finite segments, including parallel return runs.
    private float[] keys=[];
    private int[] order=[];
    private readonly List<(int,int)> pairs=[];
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void GatherPairs()
    {
        pairs.Clear();
        if(count<5 || 2*half < 0.06f)return;
        if(keys.Length<count){keys=new float[links.Length];order=new int[links.Length];}
        Vector3 min=links[0].X,max=min;
        for(int i=1;i<count;i++){
            min=Vector3.Min(min,links[i].X);max=Vector3.Max(max,links[i].X);
        }
        var span=max-min;
        int k=span.X>span.Y?0:1;
        if(span.Z>span[k])k=2;
        for(int i=0;i<count;i++){keys[i]=links[i].X[k];order[i]=i;}
        Array.Sort(keys,order,0,count);
        float reach=2*half+diameter+.013f;
        for(int a=0;a<count;a++)for(int b=a+1;b<count && keys[b]-keys[a]<reach;b++){
            int i=order[a],j=order[b];
            if(Math.Abs(i-j)*half*2<diameter*2.22f)continue;
            if(Vector3.DistanceSquared(links[i].X,links[j].X)<reach*reach)pairs.Add((i,j));
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void Separate()
    {
        foreach(var (i,j) in pairs){
            ref var a=ref links[i];ref var b=ref links[j];
            var da=a.Arm*2;var db=b.Arm*2;
            var r=a.X-a.Arm-b.X+b.Arm;
            float aa=da.LengthSquared(),bb=db.LengthSquared(),ab=Vector3.Dot(da,db);
            if(aa<1e-8f || bb<1e-8f)continue;
            float ar=Vector3.Dot(da,r),br=Vector3.Dot(db,r),det=aa*bb-ab*ab;
            float s=det<1e-10f?.5f:Math.Clamp((ab*br-bb*ar)/det,0,1);
            float t=Math.Clamp((ab*s+br)/bb,0,1);
            s=Math.Clamp((ab*t-ar)/aa,0,1);
            var d=r+da*s-db*t;
            if(d.LengthSquared()>=diameter*diameter)continue;
            var n=Unit(d,Unit(a.Before-b.Before,Vector3.UnitY));
            float wa=i==0 || i==count-1?0:1,wb=j==0 || j==count-1?0:1;
            var offset=n*(Math.Min(.026f,diameter-d.Length())/Math.Max(1,wa+wb));
            // Resist sliding only while loaded, bounded by the normal correction.
            var slip=(a.X-a.Before)-(b.X-b.Before);
            offset-=Contact.Limit(slip-n*Vector3.Dot(slip,n),offset.Length()*.34f);
            a.X+=offset*wa;b.X-=offset*wb;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    internal void Step(float dt)
    {
        if(count==0 || dt<=0)return;
        for(int i=0;i<count;i++){
            ref var l=ref links[i];
            l.Before=l.X;l.OldArm=l.Arm;
            l.V+=(l.Base-l.X)*(32*dt);
            l.X+=l.V*dt;
            l.W+=Vector3.Cross(l.Arm,l.Rest)*(dt*240/(half*half));

        }
        // Opposed bending moments at the joints preserve angular
        // momentum. Resist a fold more strongly as the inside ribs close.
        for(int i=1;i<count;i++){
            ref var left=ref links[i-1];ref var right=ref links[i];
            var u=Unit(left.Arm,Vector3.UnitX);var v=Unit(right.Arm,u);
            var axis=Vector3.Cross(u,v);
            float cos=Math.Clamp(Vector3.Dot(u,v),-1f,1f);
            float turn=MathF.Acos(cos);
            float preferred=Math.Min(1.3f,2*half/Math.Max(.19f,diameter));
            float extra=Math.Max(0,turn-preferred);
            var moment=(axis*48+Unit(axis,default)*(extra*extra*780))*dt;
            var relative=right.W-left.W;
            moment+=Contact.Limit(relative-u*Vector3.Dot(relative,u),18)*(dt*1.6f);
            left.W+=moment;right.W-=moment;
            Rotate(ref left,left.W*(dt/invI));

        }
        Rotate(ref links[count-1],links[count-1].W*(dt/invI));
        GatherPairs();
        // Alternating direction avoids bias toward one fitting.
        for(int pass=0;pass<8;pass++){
            if((pass&1)==0)Separate();
            links[0].X=links[0].Base;links[0].Arm=links[0].Rest;
            links[count-1].X=links[count-1].Base;links[count-1].Arm=links[count-1].Rest;
            for(int j=1;j<count;j++){
                int i=(pass&1)==0?j:count-j;
                ref var a=ref links[i-1];ref var b=ref links[i];
                var gap=b.X-b.Arm-a.X-a.Arm;
                float length=gap.Length();
                if(length < 0.000005f)continue;
                var dir=gap/length;
                var ra=Vector3.Cross(a.Arm,dir);var rb=Vector3.Cross(b.Arm,dir);
                float wa=i==1?0:1,wb=i==count-1?0:1;
                float impulse=length/(wa*(1+invI*ra.LengthSquared())+wb*(1+invI*rb.LengthSquared()));
                a.X+=dir*(impulse*wa);b.X-=dir*(impulse*wb);
                Rotate(ref a,ra*(impulse*wa));Rotate(ref b,rb*(impulse*wb));
            }
        }
        Peak=0;
        float damp=MathF.Exp(-dt*3.4f);
        for(int i=0;i<count;i++){
            ref var l=ref links[i];
            l.X=l.Base+Contact.Limit(l.X-l.Base,.45f);
            l.V=Contact.Limit((l.X-l.Before)*(damp/dt),12);
            var axis=Unit(l.Arm,Vector3.UnitX);
            l.W=Contact.Limit((Vector3.Cross(l.OldArm,l.Arm)/Math.Max(1e-8f,l.Arm.LengthSquared()*dt)+axis*Vector3.Dot(axis,l.W))*damp,32);
            Peak=Math.Max(Peak,Vector3.Distance(l.X,l.Base));
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    internal void DrawPath(Route guide,float limit,Route.Cast? cast=null,float freedom=1)
    {
        Shape.Clear();
        if(count<4 || Peak < 0.0004f)return;
        displacement[0]=displacement[count]=default;
        for(int i=1;i<count;i++){
            ref var a=ref links[i-1];ref var b=ref links[i];
            displacement[i]=(a.X-a.Base+b.X-b.Base+a.Arm-a.Rest-b.Arm+b.Rest)*.5f;
        }
        // Filter only the displayed centerline, leaving impulses in the solver.
        for(int pass=0;pass<3;pass++){
            Vector3 prev=default;
            for(int i=1;i<count;i++){
                var d=displacement[i];
                displacement[i]=(prev+d*2+displacement[i+1])*.25f;
                prev=d;
            }
        }
        // A blocked ripple should not require five full-chain retries.
        // On the thick hose test one attenuated wave, then use the already
        // swept guide if even the smaller motion crosses a support.
        float minimum=freedom*(guide.HeavyHead?.5f:.0625f);
        for(float weight=freedom;weight > 0.001f && weight>=minimum;weight*=.5f){
            Shape.Clear();
            float s=0;
            Shape.Add(default);
            bool clear=true,previousMoved=false;
            for(int j=1;clear && j<guide.Path.Count;j++){
                var a=guide.Path[j-1];var b=guide.Path[j];
                float len=Vector3.Distance(a,b);
                int steps=Math.Max(1,(int)MathF.Ceiling(len/(guide.HeavyHead?.15f:.08f)));
                for(int k=1;k<=steps;k++){
                    float t=(float)k/steps,d=s+t*len;
                    float index=Math.Clamp(d/(2*half),0,count);
                    int l=Math.Min(count-1,(int)index);
                    // Hermite interpolation keeps tangents continuous
                    // where a traveling wave crosses a link boundary.
                    float u=index-l;
                    var a0=displacement[l];var a1=displacement[l+1];
                    var m0=(a1-displacement[Math.Max(0,l-1)])*.5f;
                    var m1=(displacement[Math.Min(count,l+2)]-a0)*.5f;
                    var delta=Vector3.Lerp(a0,a1,u*u*(3-2*u))+u*(1-u)*((1-u)*m0-u*m1);
                    float fade=Math.Clamp(Math.Min(d,guide.Length-d)/.28f,0,1);
                    var rest=Vector3.Lerp(a,b,t);
                    var moved=rest+delta*(weight*fade*fade*(3-2*fade));
                    // A wave can push an otherwise valid path through a corner.
                    // Check both the transverse sweep and the rendered span.
                    bool displaced=Vector3.DistanceSquared(rest,moved)>(guide.HeavyHead?9e-6f:1e-6f);
                    if(!displaced && guide.HeavyHead)moved=rest;
                    if(cast!=null && (displaced && cast(rest,moved)<1 ||
                        (displaced || previousMoved) && cast(Shape.Path[^1],moved)<1)){
                        clear=false;
                        break;
                    }
                    previousMoved=displaced;
                    Shape.Add(moved);
                }
                s+=len;
            }
            if(clear && Shape.Length<=limit)return;
        }
        Shape.Clear();
    }
}
