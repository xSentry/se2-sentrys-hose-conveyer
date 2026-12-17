using System.Numerics;

namespace SentryHose;

// Rebuild the guide from the current endpoints and solid geometry.
internal sealed class Route
{
    internal delegate float Cast(Vector3 a,Vector3 b);
    private readonly List<Vector3> pins=new(16);
    internal readonly List<Vector3> Path=new(96);
    internal float Length {get;private set;}
    internal int Contacts=>Math.Max(0,pins.Count-2);
    internal void Clear(){pins.Clear();Path.Clear();Length=0;}
    // Retain every original fillet when the reel pulls the end back.
    // Re-sampling at a fixed point count would cut corners on long lines.
    internal void Prefix(IReadOnlyList<Vector3> path,float distance)
    {
        Clear();
        if(path.Count==0)return;
        Add(path[0]);
        for(int i=1;i<path.Count && distance>0;i++)
        {
            float span=Vector3.Distance(path[i-1],path[i]);
            Add(span>distance?Vector3.Lerp(path[i-1],path[i],distance/span):path[i]);
            distance-=span;
        }
    }
    // Keep a continuous terminal span during contact transitions. Move
    // only the last free section and sweep it at the full hose radius.
    internal bool MoveTail(IReadOnlyList<Vector3> previous,Vector3 tip,Vector3 tail,Cast cast,float limit)
    {
        if(previous.Count<3)return false;
        var delta=tip-previous[^1];
        if(delta.LengthSquared()>.0064f)return false;
        float span=0;
        int first=previous.Count-1;
        while(first>1 && span<.72f){
            span+=Vector3.Distance(previous[first],previous[first-1]);
            first--;
        }
        if(span<.22f)return false;
        Clear();
        for(int i=0;i<=first;i++)Add(previous[i]);
        float arc=0;
        for(int i=first+1;i<previous.Count;i++){
            var a=previous[i-1];var b=previous[i];
            float d=Vector3.Distance(a,b);
            int steps=Math.Max(1,(int)MathF.Ceiling(d/.055f));
            for(int j=1;j<=steps;j++){
                float s=(float)j/steps,t=Math.Clamp((arc+d*s)/span,0,1);
                var old=Vector3.Lerp(a,b,s);
                var p=old+delta*(t*t*(3-2*t));
                if(cast(Path[^1],p)<1 || cast(old,p)<1)return false;
                Add(p);
            }
            arc+=d;
        }
        return Length<=limit && ClearsHead(tip,tail);
    }

    // Within the hollow roller guide the block's box collider includes the
    // empty bore. Interpolate the two tangents up to the open face instead.
    // Move the existing span with its end fittings and limit the speed
    // of interior contact changes. Never switch wraps in a single frame.
    private Vector3[] samples=[];
    internal bool Follow(IReadOnlyList<Vector3> previous,Vector3 tip,float budget)
    {
        if(previous.Count<2)return false;
        int n=previous.Count;
        if(samples.Length<n)Array.Resize(ref samples,n+32);
        float total=0;
        for(int i=1;i<n;i++)total+=Vector3.Distance(previous[i-1],previous[i]);
        if(total<.001f)return false;
        float walked=0,cursor=0,peak=0;
        int j=1;
        var move=tip-previous[^1];
        for(int i=0;i<n;i++){
            if(i>0)walked+=Vector3.Distance(previous[i-1],previous[i]);
            float t=walked/total;
            var carried=previous[i]+move*(t*t*(3-2*t));
            if(Path.Count<2){samples[i]=carried;continue;}
            while(j<Path.Count-1){
                float arc=Vector3.Distance(Path[j-1],Path[j]);
                if(cursor+arc>=Length*t)break;
                cursor+=arc;j++;
            }
            float d=Vector3.Distance(Path[j-1],Path[j]);
            samples[i]=Vector3.Lerp(Path[j-1],Path[j],Math.Clamp((Length*t-cursor)/Math.Max(.000001f,d),0,1));
            peak=Math.Max(peak,Vector3.Distance(carried,samples[i]));
        }
        if(Path.Count>=2 && peak<=budget)return false;
        float mix=peak>0?budget/peak:0;
        Path.Clear();Length=0;walked=0;
        for(int i=0;i<n;i++){
            if(i>0)walked+=Vector3.Distance(previous[i-1],previous[i]);
            float t=walked/total;
            var carried=previous[i]+move*(t*t*(3-2*t));
            Add(i==n-1?tip:Vector3.Lerp(carried,samples[i],mix));
        }
        return true;
    }
    // Blend in arc coordinates so changes in tessellation or contact
    // count cannot teleport the displayed cable. End collars stay seated.
    private readonly List<Vector3> prior=new(), goals=new();
    internal int ResetAt;
    internal void Ease(Route target,float dt,float limit,Cast cast,Vector3 up,bool carrying=false)
    {
        if(target.Path.Count<2){Clear();return;}
        ResetAt=0;
        float old=Length;
        prior.Clear();prior.AddRange(Path);
        Clear();
        if(prior.Count<2 || dt>.2f || old<.5f || Vector3.Distance(prior[^1],target.Path[^1])>1.5f){
            Prefix(target.Path,float.MaxValue);return;
        }
        float arc=0,cursor=0;
        int j=1;
        var motion=target.Path[^1]-prior[^1];
        // The hose needs time to rise out of its sag before the moving
        // chord crosses a low obstacle. Only probe across the span, never
        // along it. Static, dropped and latched hoses use the actual guide.
        var chord=prior[^1]-prior[0];
        float span=chord.Length();
        float near=0,far=0,height=0;
        var axis=chord/Math.Max(.001f,span);
        if(carrying && span>2 && dt>.001f){
            var side=Vector3.Cross(axis,up);
            float across=Vector3.Dot(side,motion)/dt;
            if(Math.Abs(across)>.35f){
                var ahead=side*Math.Clamp(across*.18f,-.72f,.72f);
                var a=prior[0]+axis*.68f;
                var b=prior[^1]+ahead;
                float enter=cast(a,b);
                if(enter>0 && enter<1){
                    float back=cast(b,a);
                    if(back>0 && back<1){
                        near=.68f+enter*(span-.68f);
                        far=span-back*(span-.68f);
                        for(float h=.20f;h<=1.41f;h+=.20f){
                            if(cast(a+up*h,b+up*h)<1)continue;
                            height=h;
                            break;
                        }
                    }
                }
            }
        }
        float hold=MathF.Exp(-dt*26);
        Add(target.Path[0]);goals.Clear();goals.Add(Path[0]);
        for(int i=1;i<target.Path.Count;i++){
            var a=target.Path[i-1];var b=target.Path[i];
            float len=Vector3.Distance(a,b);
            int steps=Math.Max(1,(int)MathF.Ceiling(len/.112f));
            for(int k=1;k<=steps;k++){
                float u=(float)k/steps,d=arc+u*len,t=d/target.Length;
                while(j<prior.Count-1){
                    float l=Vector3.Distance(prior[j-1],prior[j]);
                    if(cursor+l>=old*t)break;
                    cursor+=l;j++;
                }
                var from=Vector3.Lerp(prior[j-1],prior[j],Math.Clamp((old*t-cursor)/Math.Max(.00001f,Vector3.Distance(prior[j-1],prior[j])),0,1));
                var goal=Vector3.Lerp(a,b,u);
                float fade=Math.Clamp((Math.Min(d,target.Length-d)-.07f)/.26f,0,1);
                var desired=goal;
                if(height>0 && fade>.9f && d>.38f){
                    float along=Vector3.Dot(goal-prior[0],axis);
                    float outside=Math.Max(0,Math.Max(near-along,along-far));
                    float weight=Math.Clamp((1.45f-outside)/1.2f,0,1);
                    float climb=Vector3.Dot(prior[0]+axis*along-goal,up)+height;
                    // Ease towards a clearance envelope. Returning straight to
                    // the sagged goal at the crest causes a repeated bounce.
                    if(climb>0)desired+=up*(climb*weight*weight*(3-2*weight));
                }
                var delta=from+motion*(t*t*(3-2*t))-desired;
                var carried=desired+delta*(fade*fade*(3-2*fade));
                var p=carried+Contact.Limit((desired-carried)*(1-hold),dt*7);
                float rise=Vector3.Dot(desired-from,up);
                if(d<.38f)p=goal;
                // Never ratchet a released span upward each tick when the
                // straight blend crosses a lip. Use its swept support point.
                else if(!carrying && delta.LengthSquared()>.006f && cast(from,goal)<1)p=goal;
                else if(carrying && fade>.9f && rise>.14f && (rise>.32f || cast(from,desired)<1)){
                    // When a lateral run changes to an overhead run, climb on
                    // the clear side of the obstacle before crossing its edge.
                    var raised=from+up*Math.Min(rise,Math.Min(.18f,dt*11));
                    if(cast(from,raised)>=1)p=raised;
                    else if(cast(from,p)<1)p=from;
                }
                else if(carrying && fade>.1f && delta.LengthSquared()>.006f && cast(from,goal)<1){
                    // Slide across a raised obstruction without retaining
                    // the earlier bend once the far side opens up.
                    var side=goal-from;
                    side-=up*Vector3.Dot(side,up);
                    var slide=from+Contact.Limit(side,dt*6);
                    if(cast(from,slide)<1)slide=from;
                    var lift=slide+up*Math.Min(.125f,dt*7);
                    if(cast(slide,lift)>=1 && cast(from,lift)>=1)p=lift;
                    else if(cast(from,p)<1)p=from;
                }
                if(desired!=goal && cast(from,p)<1)p=from;
                if(d>.38f && cast(Path[^1],p)<1){
                    // Preserve local continuity where a narrow contact
                    // falls between consecutive samples.
                    bool clear=false;
                    var prev=Path[^1];
                    for(int step=1;step<=8;step++){
                        var raised=Vector3.Lerp(p,from,step/8f);
                        if(cast(prev,raised)<1)raised=from+up*(step*.025f);
                        if(cast(prev,raised)<1)continue;
                        p=raised;clear=true;break;
                    }
                    if(!clear){
                        p=goal;
                        for(int h=Path.Count-1;h>0 && cast(Path[h],h==Path.Count-1?p:Path[h+1])<1;h--){
                            ResetAt=h;Path[h]=goals[h];
                        }
                    }
                }
                if(i==target.Path.Count-1 && k==steps && p!=goal){
                    p=goal;
                    for(int h=Path.Count-1;h>0 && cast(Path[h],h==Path.Count-1?p:Path[h+1])<1;h--)
                        Path[h]=goals[h];
                }
                Add(p);
                if(goals.Count<Path.Count)goals.Add(goal);
            }
            arc+=len;
        }
        for(int pass=0;pass<5;pass++){
            for(int i=2;i<Path.Count-2;i++){
                var a=Path[i-1];var b=Path[i+1];var p=Path[i];
                var next=Vector3.Lerp(p,(a+b)*.5f,.64f);
                if(Vector3.DistanceSquared(p,next)<.00004f)continue;
                if(cast(p,next)>=1 && cast(a,next)>=1 && cast(next,b)>=1)Path[i]=next;
            }
        }
        Length=0;for(int i=1;i<Path.Count;i++)Length+=Vector3.Distance(Path[i-1],Path[i]);
        // Interpolation must not feed new hose after release. Allow the
        // residual wave to decay as the contact layout changes.
        if(!carrying)limit=Math.Min(limit,Math.Max(target.Length+.18f,old-3*dt));
        if(Length>limit)Prefix(target.Path,float.MaxValue);
    }

    // A rotating free coupling can compress many stations into one crease.
    // Replace short folds with clear chords, then round the joins. Each
    // replacement lies inside the original length budget by construction.
    internal void RelaxDrop(Cast cast,Vector3 tail)
    {
        if(Path.Count<6 || Length<.35f)return;
        var tip=Path[^1];
        int last=Path.Count-1,first=last;
        float offset=0;
        while(first>1 && offset<5f){
            offset+=Vector3.Distance(Path[first],Path[first-1]);
            first--;
        }
        // Keep both terminal segments intact and check the coupling shell
        // as well as the game colliders. Never take a shortcut through it.
        float Sweep(Vector3 a,Vector3 b)=>HeadClearance(a,b,tip,tail)?cast(a,b):0;
        prior.Clear();prior.AddRange(Path);
        float budget=Length;
        goals.Clear();goals.Add(prior[first]);
        for(int i=first;i<last-1;){
            float arc=0;
            int j=i;
            while(j<last-1){
                float next=arc+Vector3.Distance(prior[j],prior[j+1]);
                if(next>.26f && j>i)break;
                arc=next;j++;
            }
            // The outgoing and returning sides of a fold can be much
            // closer in space than they are along the tube. Bridge only
            // severe reversals, with the same full-radius sweep as a bend.
            int folded=j;
            for(int k=j+1;k<last && arc<.95f;k++){
                arc+=Vector3.Distance(prior[k-1],prior[k]);
                if(arc<.34f)continue;
                float chord=Vector3.Distance(prior[i],prior[k]);
                if(chord<.52f && chord<arc*.73f)folded=k;
            }
            if(folded>j && Sweep(prior[i],prior[folded])<1)folded=j;
            j=folded;
            while(j>i+1 && Sweep(prior[i],prior[j])<1)j--;
            goals.Add(prior[j]);
            i=j;
        }
        if(goals.Count<3)return;
        Path.Clear();Length=0;
        for(int i=0;i<=first;i++)Add(prior[i]);
        AddLoaded(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(goals),Sweep);
        Add(prior[last-1]);Add(tip);
        bool valid=Length<=budget+.0001f && Path[^1]==tip;
        for(int i=first+1;valid && i<Path.Count;i++)valid=Sweep(Path[i-1],Path[i])>=1;
        if(!valid)Prefix(prior,float.MaxValue);
    }

    internal void Guide(Vector3 outward,Vector3 tip,Vector3 tail)
    {
        Clear();
        float lead=tip.Length()*.36f;
        Vector3 a=outward*lead,b=tip+tail*lead;
        for(int i=0;i<=36;i++){
            float t=i/36f,u=1-t;
            Add(a*(3*u*u*t)+b*(3*u*t*t)+tip*(t*t*t));
        }
    }
    // A roller pays in the straight run while the ferrule turns in the
    // vertical plane. The final quarter circle matches the parked mesh.
    internal Vector3 Cradle(Vector3 outward,Vector3 up,double fraction)
    {
        Clear();
        float t=(float)Math.Clamp(fraction,0,1);
        float angle=(.91f+.09f*t)*MathF.PI*.5f;
        const float radius=.105f;
        float straight=.02238f+.02462f*(1-t);
        float lead=(1-t)*.306f;
        Add(Vector3.Zero);
        Add(outward*lead);
        for(int i=1;i<=24;i++){
            float a=angle*i/24;
            Add(outward*(lead+radius*MathF.Sin(a))-up*(radius*(1-MathF.Cos(a))));
        }
        var towardFeed=up*MathF.Sin(angle)-outward*MathF.Cos(angle);
        Add(Path[^1]-towardFeed*straight);
        return towardFeed;
    }
    // Minkowski clearance for the rigid barrel and the larger locking lip.
    // Test whole spans, including long straight runs that have no interior vertices.
    internal bool ClearsHead(Vector3 tip,Vector3 tail)
    {
        if(Path.Count<2 || Vector3.Dot(Path[^2]-tip,tail)<.93f*Vector3.Distance(Path[^2],tip))return false;
        for(int i=1;i<Path.Count;i++)
            if(!HeadClearance(Path[i-1],Path[i],tip,tail))return false;
        return true;
    }

    private static bool HeadClearance(Vector3 p,Vector3 q,Vector3 tip,Vector3 tail)
    {
        if(Vector3.DistanceSquared(p,tip)>1 && Vector3.DistanceSquared(q,tip)>1 && Vector3.DistanceSquared(p,q)<.09f)return true;
        var d=q-p;
        float len=Math.Max(1e-12f,d.LengthSquared());
        bool Hits(Vector3 center,float radius){
            var closest=p+d*Math.Clamp(Vector3.Dot(center-p,d)/len,0,1);
            return Vector3.DistanceSquared(closest,center)<radius*radius;
        }
        return !Hits(tip-tail*.211f,.195f) && !Hits(tip-tail*.375f,.269f);
    }
    // Blend by arc fraction, not by vertex index. The payout path and the
    // roller curve have different sample counts and nonuniform spacing.
    internal void Approach(Route entry,float t)
    {
        Span<Vector3> samples=stackalloc Vector3[65];
        for(int i=0;i<samples.Length;i++){
            float u=i/64f;
            samples[i]=Vector3.Lerp(At(Length*u),entry.At(entry.Length*u),t);
        }
        samples[^1]=Vector3.Lerp(Path[^1],entry.Path[^1],t);
        Clear();
        foreach(var p in samples)Add(p);
    }
    internal Vector3 At(float distance)
    {
        for(int i=1;i<Path.Count;i++)
        {
            float d=Vector3.Distance(Path[i-1],Path[i]);
            if(d>0 && distance<=d)return Vector3.Lerp(Path[i-1],Path[i],Math.Clamp(distance/d,0,1));
            distance-=d;
        }
        return Path.Count==0?default:Path[^1];
    }
    internal void Add(Vector3 p)
    {
        if(Path.Count>0)
        {
            float d=Vector3.Distance(Path[^1],p);
            if(d<.0001f)return;
            Length+=d;
        }
        Path.Add(p);
    }
    private static Vector3 Perp(Vector3 axis,Vector3 v)
    {
        var p=v-axis*Vector3.Dot(axis,v);
        if(p.LengthSquared()<1e-5f)p=Vector3.Cross(axis,Math.Abs(axis.Y)<.85f?Vector3.UnitY:Vector3.UnitX);
        return Vector3.Normalize(p);
    }
    // Sweep from both sides to find the near and far faces. Look for an
    // unobstructed pair of corners, then tighten against the inflated surface.
    private bool Wrap(int index,float fraction,float radius,Vector3 outward,Cast cast,float limit,Vector3 up)
    {
        Vector3 a=pins[index],b=pins[index+1],delta=b-a;
        float len=delta.Length();
        if(len<.001f || fraction<=0)return false;
        float back=cast(b,a);
        if(back<=0)return false;
        var axis=delta/len;
        var u=Perp(axis,outward);
        var v=Vector3.Cross(axis,u);
        var near=a+axis*Math.Max(0,len*fraction-radius*1.6f);
        var far=b-axis*Math.Max(0,len*back-radius*1.6f);
        if(Vector3.Dot(far-near,axis)<0)near=far=(near+far)*.5f;
        bool Open(Vector3 shift)=>cast(a,near+shift)>=1 && cast(near+shift,far+shift)>=1 && cast(far+shift,b)>=1;
        // A low obstacle can be cleared above without swapping sides
        // halfway through a pull. Retain the short lateral search for
        // walls, ceilings, steep pulls and limited payout.
        if(up.LengthSquared()>.01f && Vector3.Cross(axis,up).LengthSquared()>.25f){
            var rise=Perp(axis,up);
            float low=0;
            for(float h=.12f;h<1.6f;h*=1.65f){
                if(!Open(rise*h)){low=h;continue;}
                float high=h;
                for(int j=0;j<7;j++){
                    float mid=.5f*(low+high);
                    if(Open(rise*mid))high=mid;else low=mid;
                }
                var shift=rise*(high+radius*.42f);
                if(Open(shift) && Vector3.Distance(a,near+shift)+Vector3.Distance(far+shift,b)+Vector3.Distance(near,far)<limit){
                    pins.Insert(index+1,near+shift);
                    pins.Insert(index+2,far+shift);
                    return true;
                }
                break;
            }
        }
        for(float h=Math.Max(radius,.035f);h<=Math.Min(limit,6);h*=1.7f)
        {
            float best=float.PositiveInfinity;
            Vector3 offset=default;
            for(int j=0;j<8;j++)
            {
                float angle=(j%2==0?1:-1)*((j+1)/2)*MathF.PI/4;
                var direction=u*MathF.Cos(angle)+v*MathF.Sin(angle);
                if(!Open(direction*h))continue;
                float lo=0,hi=h;
                for(int k=0;k<6;k++)
                {
                    float mid=(lo+hi)*.5f;
                    if(Open(direction*mid))hi=mid;else lo=mid;
                }
                if(Open(direction*(hi+radius*.5f)))hi+=radius*.5f;
                if(hi<best-.0005f){best=hi;offset=direction*hi;}
            }
            if(float.IsFinite(best)){
                pins.Insert(index+1,near+offset);
                pins.Insert(index+2,far+offset);
                return true;
            }
        }
        return false;
    }
    // Slide a contact in the direction of the resultant tension. Only
    // accept a move when both incident capsules and the swept contact are
    // clear. Reserve the tangent setbacks for a round bend at the corner.
    private readonly List<Vector3> backup=new(16);
    private bool Slide(float radius,Cast cast)
    {
        if(pins.Count<=2)return false;
        backup.Clear();backup.AddRange(pins);
        bool changed=false;
        for(int i=1;i<pins.Count-1;i++){
            var p=pins[i];var a=pins[i-1];var b=pins[i+1];
            float al=Vector3.Distance(a,p),bl=Vector3.Distance(b,p);
            if(Math.Min(al,bl)<radius*2)continue;
            var u=(a-p)/al;var v=(b-p)/bl;
            var pull=u+v;
            if(pull.LengthSquared()<.0001f)continue;
            float theta=MathF.Acos(Math.Clamp(-Vector3.Dot(u,v),-1f,1f));
            var dir=Vector3.Normalize(pull);
            // At a convex corner the inside of a circular bend is closer
            // to the obstacle than the intersection of its two tangents.
            float reserve=radius*1.35f*(1/Math.Max(.1f,MathF.Cos(.5f*theta))-1)+.002f;
            float step=Math.Min(radius*.38f,.16f*Math.Min(al,bl));
            float low=0,high=step;
            for(int j=0;j<5;j++){
                float d=(low+high)*.5f;
                var test=p+dir*(d+reserve);
                if(cast(p,test)>=1 && cast(a,test)>=1 && cast(test,b)>=1)low=d;
                else high=d;
            }
            if(low<.0008f)continue;
            var next=p+dir*low;
            if(Vector3.Distance(next,a)+Vector3.Distance(next,b)>=al+bl || cast(a,next)<1 || cast(next,b)<1)continue;
            pins[i]=next;changed=true;
        }
        return changed;
    }

    // Equilibrium under distributed transverse load. Integrate curvature
    // twice, then subtract the end displacement to fix both contact points.
    // In a uniform field this is the usual 4*t*(1-t) cable approximation.
    internal static void Deflections(Vector3 from,Vector3 to,Func<Vector3,Vector3> gravity,Span<Vector3> offsets)
    {
        var d=to-from;
        var axis=d.LengthSquared()>.0001f?Vector3.Normalize(d):Vector3.UnitZ;
        int n=offsets.Length-1;
        Vector3 slope=default;
        offsets[0]=default;
        for(int i=1;i<=n;i++){
            var g=gravity(from+d*((i-.5f)/n));
            var transverse=g-axis*Vector3.Dot(g,axis);
            var change=transverse*(-8f/(n*n*Math.Max(9.80665f,transverse.Length()*.5f)));
            offsets[i]=offsets[i-1]+slope+change*.5f;
            slope+=change;
        }
        var drift=offsets[n];
        for(int i=1;i<=n;i++)offsets[i]-=drift*((float)i/n);
    }

    // For a uniform field solve L² - rise² = (2a sinh(horizontal / 2a))²
    // using the available payout. Sample by arc length, including slopes.
    internal static void Catenary(Vector3 chord,Vector3 acceleration,float payout,Span<Vector3> offsets)
    {
        offsets.Clear();
        double g=acceleration.Length(),distance=chord.Length();
        if(g<.0001 || payout-distance<.000001 || offsets.Length<3)return;
        var up=-acceleration/(float)g;
        double rise=Vector3.Dot(chord,up);
        var horizontal=chord-up*(float)rise;
        double span=horizontal.Length();
        if(span<.001*distance)return;
        double ratio=Math.Sqrt(Math.Max(0,(payout-rise)*(payout+rise)))/span;
        if(ratio<=1)return;
        double lo=0,hi=16;
        for(int i=0;i<32;i++){
            double u=(lo+hi)*.5;
            if(Math.Sinh(u)<ratio*u)lo=u;else hi=u;
        }
        double a=span/(lo+hi);
        double x0=span*.5-a*Math.Atanh(rise/payout);
        double s0=a*Math.Sinh(-x0/a),y0=Math.Sqrt(a*a+s0*s0);
        for(int i=1;i<offsets.Length-1;i++){
            double t=(double)i/(offsets.Length-1),s=s0+payout*t;
            double x=x0+a*Math.Asinh(s/a),y=Math.Sqrt(a*a+s*s)-y0;
            offsets[i]=horizontal*(float)(x/span-t)+up*(float)(y-rise*t);
        }
    }

    // Round local support transitions only where the swept tube fits.
    private void AddLoaded(ReadOnlySpan<Vector3> samples,Cast cast)
    {
        for(int i=1;i<samples.Length-1;i++){
            var p=samples[i];
            var left=Vector3.Lerp(p,samples[i-1],.46f);
            var right=Vector3.Lerp(p,samples[i+1],.46f);
            var u=p-left;var v=right-p;
            float dot=Vector3.Dot(u,v)/Math.Max(1e-10f,u.Length()*v.Length());
            if(dot>.995f){Add(p);continue;}
            // At a convex support the entire chord may be blocked even
            // though a smaller radius still fits above the surface.
            for(int j=0;j<5 && cast(left,right)<1;j++){
                left=Vector3.Lerp(left,p,.4f);
                right=Vector3.Lerp(right,p,.4f);
            }
            int steps=Math.Clamp((int)MathF.Ceiling(MathF.Acos(Math.Clamp(dot,-1,1))*
                Math.Max(u.Length(),v.Length())/Math.Max(.0001f,Math.Min(u.Length(),v.Length()))*15),3,64);
            int before=Path.Count;
            float prior=Length;
            Add(left);
            for(int j=1;j<=steps;j++){
                float t=(float)j/steps;
                var point=Vector3.Lerp(Vector3.Lerp(left,p,t),Vector3.Lerp(p,right,t),t);
                if(cast(Path[^1],point)<1){
                    Path.RemoveRange(before,Path.Count-before);Length=prior;Add(p);break;
                }
                Add(point);
            }
        }
    }

    // Load the free runs *after* fitting the two rigid ends and clearing
    // obstacles. A constrained wrist or U-turn must not cancel every span.
    private readonly List<Vector3> anchors=new(128);
    private void Drape(float limit,float sag,Cast cast,Func<Vector3,Vector3> gravity,Vector3 bow,Hose? reel)
    {
        float budget=limit-Length;
        if(budget<=.0001f || Length<.65f)return;
        float freedom=(float)(reel?.Freedom(budget)??1);
        if(reel!=null)sag=Math.Min(sag,(float)reel.Sag(Length));
        if(sag<.002f)return;
        anchors.Clear();anchors.AddRange(Path);
        float total=Length;
        Path.Clear();Length=0;Add(anchors[0]);
        Span<Vector3> offsets=stackalloc Vector3[321];
        Span<Vector3> nodes=stackalloc Vector3[321];
        Span<Vector3> loads=stackalloc Vector3[321];
        for(int k=1;k<anchors.Count;k++){
            var a=anchors[k-1];var b=anchors[k];var delta=b-a;
            float len=delta.Length();
            if(len<.52f || budget<.0001f){Add(b);continue;}
            var axis=delta/len;
            int n=Math.Clamp((int)MathF.Ceiling(len/.27f),16,320);
            var force=gravity(a);
            bool uniform=true;
            Vector3 Field(Vector3 point){
                var g=gravity(point);
                if(Vector3.DistanceSquared(g,force)>.0001f)uniform=false;
                return g;
            }
            var sagSamples=offsets[..(n+1)];
            sagSamples.Clear();
            Deflections(a,b,Field,sagSamples);
            float scale=Math.Min(len*.145f,sag*MathF.Sqrt(len/total));
            var normal=force-axis*Vector3.Dot(axis,force);
            float transversePeak=0;
            for(int i=1;i<n;i++)transversePeak=Math.Max(transversePeak,offsets[i].LengthSquared());
            if(transversePeak<.16f && bow!=default){
                // Even in a partial field the reel pays out a small bow
                // when most of the pull runs parallel to gravity.
                var lateral=Perp(axis,bow);
                if(Vector3.Dot(lateral,offsets[n/2])<0)lateral=-lateral;
                float residual=.48f*(1-(float)Hose.Rewind(MathF.Sqrt(transversePeak)/.4f));
                for(int i=1;i<n;i++)offsets[i]+=lateral*(residual*(float)Hose.Bend((double)i/n));
            }else if(uniform && normal.LengthSquared()>.0001f){
                float depth=scale*Math.Min(1.6f,normal.Length()/9.80665f);
                float payout=Math.Min(len+budget,MathF.Sqrt(len*len+16*depth*depth/3));
                Catenary(delta,force,payout,sagSamples);
                scale=1;
            }
            // Let each station descend to its own support. Where a deck
            // prevents vertical motion, feed excess length sideways.
            nodes[0]=a;nodes[n]=b;
            float sideRoom=Math.Min(.38f,len*.052f)*freedom;
            for(int i=1;i<n;i++){
                float t=(float)i/n;
                var rest=a+delta*t;
                var g=uniform?force:gravity(rest);
                float edge=Math.Min(t,1-t)*len;
                float fade=Math.Min(1,edge/Math.Min(len*.23f,.18f));
                var load=offsets[i]*scale;
                var cross=Vector3.Cross(axis,g);
                if(g.LengthSquared()>.01f && cross.LengthSquared()>.001f){
                    float mag=g.Length();
                    var down=g/mag;
                    float reach=Vector3.Dot(load,down);
                    var side=Vector3.Normalize(cross);
                    float wave=sideRoom*(float)Hose.Bend(t)*MathF.Sin(MathF.PI*t*Math.Clamp(MathF.Round(len/4),1,8));
                    if(reach>.001f){
                        float contact=cast(rest,rest+down*reach);
                        if(contact<1){
                            float room=Math.Max(0,contact*reach-.003f);
                            // The last few cm are eased out to avoid a hard
                            // switch between suspended and supported spans.
                            load=down*room+side*(wave*Math.Min(1,(reach-room)/.12f));
                        }
                    }
                }
                load*=fade;
                float hit=cast(rest,rest+load);
                if(hit<1)load*=Math.Max(0,hit-.002f/Math.Max(.0001f,load.Length()));
                loads[i]=load;
            }
            // A narrow support can fall between stations. Raise only the
            // two neighbours of the blocked edge, preserving the rest.
            for(int pass=0;pass<6;pass++){
                bool clear=true;
                for(int i=1;i<n;i++)nodes[i]=a+delta*((float)i/n)+loads[i];
                for(int i=1;i<=n;i++){
                    if(cast(nodes[i-1],nodes[i])>=1)continue;
                    clear=false;
                    var p=a+delta*((float)(i-1)/n);var q=i==n?b:a+delta*((float)i/n);
                    float lo=0,hi=1;
                    for(int j=0;j<7;j++){
                        float t=(lo+hi)*.5f;
                        if(cast(Vector3.Lerp(p,nodes[i-1],t),Vector3.Lerp(q,nodes[i],t))>=1)lo=t;else hi=t;
                    }
                    if(i>1)loads[i-1]*=lo*.995f;
                    if(i<n)loads[i]*=lo*.995f;
                }
                if(clear)break;
            }
            for(int pass=0;pass<2;pass++){
                for(int i=1;i<n;i++){
                    var mid=(nodes[i-1]+nodes[i+1])*.5f;
                    var next=Vector3.Lerp(nodes[i],mid,.52f);
                    if(Vector3.DistanceSquared(nodes[i],next)<1e-7f)continue;
                    if(cast(nodes[i],next)>=1 && cast(nodes[i-1],next)>=1 && cast(next,nodes[i+1])>=1)nodes[i]=next;
                }
            }
            // The first and last centimetres leave the fittings tangentially.
            var first=a+axis*Math.Min(.055f,len/n*.48f);
            var last=b-axis*Math.Min(.055f,len/n*.48f);
            if(cast(first,nodes[2])>=1)nodes[1]=first;
            if(cast(nodes[n-2],last)>=1)nodes[n-1]=last;
            float arc=0;
            for(int i=1;i<=n;i++){
                if(cast(nodes[i-1],nodes[i])<1){arc=float.PositiveInfinity;break;}
                arc+=Vector3.Distance(nodes[i-1],nodes[i]);
            }
            if(arc-len<=budget){
                AddLoaded(nodes[..(n+1)],cast);
                budget-=Math.Max(0,arc-len);
            }
            Add(b);
        }
    }

    // Release the artificial supports at fillet boundaries. Keep the
    // short collars fixed and find actual support along the entire run.
    private readonly List<Vector3> stations=new(), floor=new();
    internal static bool InsideGuide(Vector3 p,Vector3 q,Vector3 axis,float depth,float radius)
    {
        float a=Vector3.Dot(p,axis),b=Vector3.Dot(q,axis);
        return a>=-.001f && a<depth+radius && b>=a && b<depth+radius+.11f &&
            (p-axis*a).LengthSquared()<.0001f && (q-axis*b).LengthSquared()<.0001f;
    }
#if HOSE_SMOKE
    internal string SettleResult="";
#endif
    internal void Settle(float fall,float limit,Cast scene,Func<Vector3,Vector3> gravity,Hose reel)
    {
#if HOSE_SMOKE
        SettleResult="idle";
#endif
        if(fall<=0 || Length<1.1f || Path.Count<3)return;
        float free=(float)reel.Freedom(limit-Length);
        if(free<.001f)return;
        var tip=Path[^1];var axis=Vector3.Normalize(Path[^2]-tip);
        float cast(Vector3 p,Vector3 q)=>HeadClearance(p,q,tip,axis)?scene(p,q):0;
        stations.Clear();floor.Clear();
        stations.Add(Path[0]);
        float step=Math.Max(.105f,Length/520);
        float s=0;
        for(int i=1;i<Path.Count;i++){
            var a=Path[i-1];var b=Path[i];
            float len=Vector3.Distance(a,b);
            int n=Math.Max(1,(int)MathF.Ceiling(len/step));
            for(int j=1;j<=n;j++){
                var p=Vector3.Lerp(a,b,(float)j/n);
                if(stations.Count>1 && Vector3.DistanceSquared(p,tip)>.05f && Vector3.DistanceSquared(stations[^2],p)<step*step &&
                    cast(stations[^2],p)>=1)stations.RemoveAt(stations.Count-1);
                stations.Add(p);
            }
        }
        int last=stations.Count-1;
        bool moved=false;
        for(int i=0;i<=last;i++){
            var p=stations[i];
            if(i>0)s+=Vector3.Distance(stations[i-1],p);
            var g=gravity(p);
            float mag=g.Length();
            float edge=Math.Min(s-.24f,Vector3.Distance(p,stations[last])-.145f);
            float transverseLoad=Vector3.Cross(stations[last],g).Length()/Math.Max(.0001f,mag*stations[last].Length());
            float drop=Math.Min(fall*mag,Math.Min(10,edge*2.35f))*free*(float)Hose.Rewind(transverseLoad/.55f);
            if(drop>.001f && mag>.001f && i>1 && i<last-1){
                var down=g/mag;
                float f=cast(p,p+down*drop);
                float travel=Math.Max(0,f*drop-.007f);
                if(f>=1){
                    var chord=stations[last];
                    float transverse=Vector3.Cross(chord,down).Length()/Math.Max(.001f,chord.Length());
                    travel=Math.Min(travel,Length*.12f*transverse*(float)Hose.Bend(s/Length));
                }
                p+=down*travel;
                var side=Vector3.Cross(stations[last],down);
                if(f<1 && side.LengthSquared()>.01f){
                    float t=s/Length;
                    var loose=p+Vector3.Normalize(side)*(Math.Min(.16f,Length*.017f)*free*
                        MathF.Sin(MathF.PI*t)*MathF.Sin(MathF.PI*t*Math.Clamp(Length/4,1,8))*Math.Min(1,travel/.3f));
                    if(cast(p,loose)>=1 && cast(stations[i],loose)>=1)p=loose;
                }
                moved|=travel>.001f;
            }
            floor.Add(p);
        }
        if(!moved)return;
        // A single probe can see a much lower deck through a narrow gap.
        // Tension limits the free descent on either side of a support.
        // Work in distance along the original guide, so a nearly vertical
        // span still drops and a raised lip never gets pushed down.
        for(int pass=0;pass<2;pass++){
            float allowed=0;
            for(int j=1;j<last;j++){
                int i=pass==0?j:last-j;
                int neighbour=pass==0?i-1:i+1;
                float descent=Vector3.Distance(stations[i],floor[i]);
                allowed=Math.Min(descent,allowed+1.65f*Vector3.Distance(stations[i],stations[neighbour]));
                if(descent>allowed+.001f)floor[i]=Vector3.Lerp(stations[i],floor[i],allowed/descent);
            }
        }
        // A thin rail can lie between probes. Back off just the affected
        // pair to its last clear height, then relax the adjacent slopes.
        for(int pass=0;pass<10;pass++){
            bool clear=true;
            for(int i=1;i<=last;i++){
                if(cast(floor[i-1],floor[i])>=1)continue;
                clear=false;
                float lo=0,hi=1;
                for(int j=0;j<8;j++){
                    float t=(lo+hi)*.5f;
                    if(cast(Vector3.Lerp(stations[i-1],floor[i-1],t),Vector3.Lerp(stations[i],floor[i],t))>=1)lo=t;else hi=t;
                }
                for(int k=i-1;k<=i;k++)floor[k]=Vector3.Lerp(stations[k],floor[k],lo*.998f);
            }
            if(clear)break;
        }
        // If a thin edge still splits two stations, keep just that
        // run on the original guide and reconnect on both sides.
        for(int i=1;i<=last;i++){
            if(cast(floor[i-1],floor[i])>=1)continue;
            int lo=i-1,hi=i;
            while(lo>0 && cast(floor[lo-1],stations[lo])<1)lo--;
            while(hi<last && cast(stations[hi],floor[hi+1])<1)hi++;
            for(int j=lo;j<=hi;j++)floor[j]=stations[j];
            i=hi;
        }
        // Relax the last unsupported ridges after the bridge repair.
        // Move only as far as the two incident capsules allow. Vertical
        // runs beside a step also pull toward their supporting edge.
        if(fall>.04f){
            for(int i=2;i<last-1;i++){
                var p=floor[i];
                var g=gravity(p);
                float mag=g.Length();
                if(mag<.001f)continue;
                var down=g/mag;
                float reach=Math.Min(.55f,mag*fall)*free;
                float fraction=cast(p,p+down*reach);
                if(fraction>=1 || reach*fraction<.011f)continue;
                var push=down*(reach*fraction-.007f);
                for(int trial=0;trial<5;trial++){
                    var next=p+push;
                    if(cast(floor[i-1],next)>=1 && cast(next,floor[i+1])>=1){
                        floor[i]=next;break;
                    }
                    push*=.5f;
                }
            }
        }
        // A drop over a lip can put metres between adjacent stations.
        // Restore the spacing before bending the hose onto the lower deck.
        stations.Clear();stations.Add(floor[0]);
        for(int i=1;i<=last;i++){
            var a=floor[i-1];var b=floor[i];
            int count=Math.Max(1,(int)MathF.Ceiling(Vector3.Distance(a,b)/(step*1.35f)));
            for(int j=1;j<count;j++)stations.Add(Vector3.Lerp(a,b,(float)j/count));
            stations.Add(b);
        }
        floor.Clear();floor.AddRange(stations);last=floor.Count-1;
        // Line tension spreads a height change on either side of a
        // contact. Alternate directions to avoid dragging the line.
        for(int pass=0;pass<16;pass++){
            for(int j=2;j<last-1;j++){
                int i=(pass&1)==0?j:last-j;
                var a=floor[i-1];var b=floor[i+1];var p=floor[i];
                if(Vector3.DistanceSquared(p,tip)<.018f)continue;
                var next=Vector3.Lerp(p,(a+b)*.5f,.68f);
                if(Vector3.DistanceSquared(next,p)<.000001f)continue;
                if(cast(p,next)>=1 && cast(a,next)>=1 && cast(next,b)>=1)floor[i]=next;
            }
        }
        // Splitting a grazing sweep can put a station inside the contact
        // tolerance. Bridge that station or lift it just clear of the lip.
        // Recheck the two adjoining spans before accepting either repair.
        for(int i=1;i<=last;i++){
            if(cast(floor[i-1],floor[i])>=1)continue;
            bool joined=false;
            for(int width=2;width<=6 && !joined;width++){
                for(int lo=Math.Max(0,i-width);lo<i && lo+width<=last;lo++){
                    int hi=lo+width;
                    if(cast(floor[lo],floor[hi])<1)continue;
                    floor.RemoveRange(lo+1,width-1);
                    last-=width-1;i=lo+1;joined=true;break;
                }
            }
            if(joined)continue;
            if(i>=2 && i<last){
                var g=gravity(floor[i]);
                if(g.LengthSquared()>.0001f){
                    var up=-Vector3.Normalize(g);
                    for(float h=.002f;h<.04f;h*=2){
                        var a=floor[i-1]+up*h;var b=floor[i]+up*h;
                        if(cast(floor[i-2],a)<1 || cast(a,b)<1 || cast(b,floor[i+1])<1)continue;
                        floor[i-1]=a;floor[i]=b;joined=true;break;
                    }
                }
            }
            if(!joined){
#if HOSE_SMOKE
                SettleResult=$"contact-{i}/{last}-{Vector3.Distance(floor[i],tip):F2}";
#endif
                return;
            }
        }
        float length=0;
        for(int i=1;i<=last;i++){
            length+=Vector3.Distance(floor[i-1],floor[i]);
            if(length>limit)return;
        }
#if HOSE_SMOKE
        SettleResult="settled";
#endif
        anchors.Clear();anchors.AddRange(Path);
        Path.Clear();Length=0;Add(floor[0]);
        AddLoaded(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(floor),cast);
        Add(tip);
        for(int i=1;i<Path.Count;i++){
            if(cast(Path[i-1],Path[i])>=1)continue;
            Path.Clear();Length=0;foreach(var p in floor)Add(p);break;
        }
        if(Length>limit || !ClearsHead(tip,axis)){
            Path.Clear();Length=0;foreach(var p in anchors)Add(p);
        }
    }

    internal bool PassesNear(Vector3 center,float radius)
    {
        for(int i=1;i<Path.Count;i++)
        {
            var delta=Path[i]-Path[i-1];
            float t=Vector3.Dot(center-Path[i-1],delta)/Math.Max(1e-10f,delta.LengthSquared());
            if(Vector3.DistanceSquared(center,Path[i-1]+delta*Math.Clamp(t,0,1))<radius*radius)return true;
        }
        return false;
    }

    // When the wearer faces the reel, bring the line around a shoulder
    // before turning into the rear-facing coupling.
    internal bool AroundBackpack(Vector3 entry,Vector3 tip,Vector3 tail,Vector3 side,float radius,
        Cast cast,float sag,Func<Vector3,Vector3> gravity,Vector3 bow,Hose reel)
    {
        var knee=tip+tail*.26f;
        if(cast(tip,knee)<1)return false;
        if(Vector3.Dot(entry-tip,side)<0)side=-side;
        for(int i=0;i<2;i++,side=-side)
        {
            Clear();
            pins.Add(entry);
            pins.Add(tip-tail*.76f+side*.56f);
            pins.Add(knee+side*.56f);
            pins.Add(knee);
            if(Solve(entry,knee,tip,default,default,radius,reel.Length,sag,cast,gravity,
                boot:true,bow:bow,reel:reel) && ClearsHead(tip,tail) && Length<=reel.Length)return true;
        }
        Clear();
        return false;
    }

    internal bool SolveBoot(Vector3 entry,Vector3 foot,Vector3 knee,Vector3 end,float radius,float limit,Cast cast,float sag,Func<Vector3,Vector3> gravity,Vector3 bow,Hose reel,float fall)
    {
        Clear();
        pins.Add(entry);pins.Add(foot);pins.Add(knee);
        return Solve(entry,knee,end,default,default,radius,limit,sag,cast,gravity,boot:true,bow:bow,reel:reel,fall:fall);
    }

    internal bool Solve(Vector3 entry,Vector3 exit,Vector3 end,Vector3 down,Vector3 shift,
        float radius,float limit,float sag,Cast cast,Func<Vector3,Vector3>? gravity=null,bool boot=false,Vector3 bow=default,Hose? reel=null,float fall=0)
    {
        Path.Clear();Length=0;
        // Fixed guides have explicit support points. Every other
        // solve starts with the direct span, even if a detour was valid.
        if(!boot){pins.Clear();pins.Add(entry);pins.Add(exit);}
        int added=0;
        for(int i=0;i<pins.Count-1;i++)
        {
            float f=cast(pins[i],pins[i+1]);
            if(f>=1)continue;
            if(++added>4 || pins.Count>=14 || !Wrap(i,f,radius,entry,cast,limit,reel!=null?-down:default))
            {
                pins.Clear();
                return false;
            }
        }
        Add(Vector3.Zero);
        bool sliding=!boot && Slide(radius,cast);
        // Use circular fillets with a lower bend-radius bound. A rejected fillet
        // must never leave the original sharp corner in the visible path.
        bool Fillets()
        {
            for(int i=0;i<pins.Count;i++)
            {
                var corner=pins[i];
                var prev=i==0?Vector3.Zero:pins[i-1];
                var next=i+1==pins.Count?end:pins[i+1];
                float l=Vector3.Distance(prev,corner),r=Vector3.Distance(next,corner);
                if(l<.0005f || r<.0005f){Add(corner);continue;}
                var u=(corner-prev)/l;var v=(next-corner)/r;
                float theta=MathF.Acos(Math.Clamp(Vector3.Dot(u,v),-1f,1f));
                if(theta<.015f){Add(corner);continue;}
                float tan=MathF.Tan(theta*.5f);
                float room=MathF.Min(l*(i==0?.86f:.485f),r*(i==pins.Count-1?.86f:.485f));
                if(theta>3.105f || room<radius*1.22f*tan)return false;
                var normal=Vector3.Normalize(v-u*Vector3.Dot(u,v));
                int steps=Math.Max(2,(int)MathF.Ceiling(theta/.109f));
                float bend=MathF.Min(radius*3,room/tan);
                bool accepted=false;
                for(int attempt=0;attempt<3;attempt++)
                {
                    float rho=attempt==2?radius*1.22f:bend;
                    var a=corner-u*(rho*tan);
                    var last=a;
                    int count=Path.Count;
                    float length=Length;
                    Add(a);
                    accepted=true;
                    for(int j=1;j<=steps;j++)
                    {
                        float angle=theta*j/steps;
                        var p=a+rho*(u*MathF.Sin(angle)+normal*(1-MathF.Cos(angle)));
                        if(cast(last,p)<1){accepted=false;break;}
                        Add(p);last=p;
                    }
                    if(accepted)break;
                    Path.RemoveRange(count,Path.Count-count);Length=length;
                    bend=Math.Max(radius*1.22f,bend*.7f);
                }
                if(!accepted)return false;
            }
            Add(end);
            return true;
        }
        bool success=Fillets();
        if(!success && sliding){
            pins.Clear();pins.AddRange(backup);
            Path.Clear();Length=0;Add(Vector3.Zero);
            success=Fillets();
        }
        // A rotating socket may end up pointing away from its destination.
        // Split a hairpin into two quarter turns instead of kinking the tube.
        if(!success && pins.Count==2 && Vector3.Distance(entry,exit)>8*radius)
        {
            var chord=Vector3.Normalize(exit-entry);
            bool turnStart=entry.LengthSquared()>.0001f && Vector3.Dot(Vector3.Normalize(entry),chord)<-.5f;
            bool turnEnd=Vector3.DistanceSquared(exit,end)>.0001f &&
                Vector3.Dot(Vector3.Normalize(exit-end),chord)>.5f;
            if(turnStart || turnEnd)
            {
                for(int j=0;j<8 && !success;j++)
                {
                    var axis=turnStart?Vector3.Normalize(entry):Vector3.Normalize(exit-end);
                    var lateral=Perp(axis,down);
                    var loopOffset=(lateral*MathF.Cos(j*MathF.PI/4)+Vector3.Cross(axis,lateral)*MathF.Sin(j*MathF.PI/4))*radius*4.5f;
                    var first=turnStart?entry+loopOffset:entry;
                    var last=turnEnd?exit+loopOffset:exit;
                    if(cast(entry,first)<1 || cast(first,last)<1 || cast(last,exit)<1)continue;
                    if(turnEnd)pins.Insert(1,last);
                    if(turnStart)pins.Insert(1,first);
                    Path.Clear();Length=0;Add(Vector3.Zero);
                    success=Fillets();
                    pins.RemoveRange(1,pins.Count-2);
                }
            }
        }
        if(success && sag>.002f){
            var field=gravity??(_=>down*9.80665f);
            Drape(limit,sag,cast,field,bow,reel);
            if(reel!=null)Settle(fall,limit,cast,field,reel);
        }
        if(!success){Path.Clear();Length=0;}
        return success;
    }
}
