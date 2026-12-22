using System.Runtime.CompilerServices;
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
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    internal bool MoveTail(IReadOnlyList<Vector3> previous,Vector3 tip,Vector3 tail,Cast cast,float limit)
    {
        if(previous.Count<3)return false;
        var delta=tip-previous[^1];
        // Spread larger throws over more than the terminal bend.
        if(delta.LengthSquared() > 0.36f)return false;
        float window=.72f+delta.Length()*2.5f;
        float span=0;
        int first=previous.Count-1;
        while(first>1 && span<window){
            span+=Vector3.Distance(previous[first],previous[first-1]);
            first--;
        }
        if(span < 0.22f || span<delta.Length()*3)return false;
        Clear();
        for(int i=0;i<=first;i++)Add(previous[i]);
        float arc=0;
        for(int i=first+1;i<previous.Count;i++){
            var a=previous[i-1];var b=previous[i];
            float d=Vector3.Distance(a,b);
            int steps=Math.Max(1,(int)MathF.Ceiling(d/(HeavyHead?.115f:.055f)));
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
        if(total < 0.001f)return false;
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
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    internal void Ease(Route target,float dt,float limit,Cast cast,Vector3 up,bool carrying=false,bool worn=false)
    {
        if(target.Path.Count<2){Clear();return;}
        ResetAt=0;
        float old=Length;
        prior.Clear();prior.AddRange(Path);
        Clear();
        if(prior.Count<2 || dt > 0.2f || old < 0.5f || Vector3.Distance(prior[^1],target.Path[^1])>1.5f){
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
        if(carrying && span>2 && dt > 0.001f){
            var side=Vector3.Cross(axis,up);
            float across=Vector3.Dot(side,motion)/dt;
            if(Math.Abs(across) > 0.35f){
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
            int steps=Math.Max(1,(int)MathF.Ceiling(len/(HeavyHead?.19f:.112f)));
            for(int k=1;k<=steps;k++){
                float u=(float)k/steps,d=arc+u*len,t=d/target.Length;
                while(j<prior.Count-1){
                    float l=Vector3.Distance(prior[j-1],prior[j]);
                    if(cursor+l>=old*t)break;
                    cursor+=l;j++;
                }
                var from=Vector3.Lerp(prior[j-1],prior[j],Math.Clamp((old*t-cursor)/Math.Max(.00001f,Vector3.Distance(prior[j-1],prior[j])),0,1));
                var goal=Vector3.Lerp(a,b,u);
                float fade=Math.Clamp((Math.Min(d,target.Length-d)-.07f)/(worn?.13f:.26f),0,1);
                var desired=goal;
                if(height>0 && fade > 0.9f && d > 0.38f){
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
                var p=carried+Contact.Limit((desired-carried)*(1-hold),dt*(worn?4:7));
                float rise=Vector3.Dot(desired-from,up);
                if(d < 0.38f)p=goal;
                // Never ratchet a released span upward each tick when the
                // straight blend crosses a lip. Use its swept support point.
                else if(!carrying && Vector3.DistanceSquared(from,p) > 0.0004f){
                    float hit=cast(from,p);
                    if(hit<1)p=Vector3.Lerp(from,p,Math.Max(0,hit-.01f));
                }
                else if(carrying && fade > 0.9f && rise > 0.14f && (rise > 0.32f || cast(from,desired)<1)){
                    // When a lateral run changes to an overhead run, climb on
                    // the clear side of the obstacle before crossing its edge.
                    var raised=from+up*Math.Min(rise,Math.Min(.18f,dt*11));
                    if(cast(from,raised)>=1)p=raised;
                    else if(cast(from,p)<1)p=from;
                }
                else if(carrying && fade > 0.1f && delta.LengthSquared() > 0.006f && cast(from,goal)<1){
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
                if(d > 0.38f && cast(Path[^1],p)<1){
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
        relaxed.Clear();relaxed.AddRange(Path);
        for(int pass=0;pass<(worn?1:5);pass++){
            bool changed=false;
            for(int i=2;i<relaxed.Count-2;i++){
                var p=relaxed[i];
                // Dampen deviations from the contact curve. Averaging the
                // curve itself flattens its shoulders into the support.
                var offset=(relaxed[i-1]-goals[i-1]+(relaxed[i+1]-goals[i+1]))*.5f;
                var next=Vector3.Lerp(p,goals[i]+offset,.64f);
                if(Vector3.DistanceSquared(p,next) < 0.00004f)continue;
                relaxed[i]=next;changed=true;
            }
            if(!changed)break;
        }
        for(int i=2;i<Path.Count-2;i++){
            var next=relaxed[i];
            if(next!=Path[i] && cast(Path[i],next)>=1 && cast(Path[i-1],next)>=1 && cast(next,Path[i+1])>=1)
                Path[i]=next;
        }
        Length=0;for(int i=1;i<Path.Count;i++)Length+=Vector3.Distance(Path[i-1],Path[i]);
        // Interpolation must not feed new hose after release. Allow the
        // residual wave to decay as the contact layout changes.
        if(!carrying && !worn)limit=Math.Min(limit,Math.Max(target.Length+.18f,old-3*dt));
        if(Length>limit)Prefix(target.Path,float.MaxValue);
    }

    // A ribbed hose resists curvature over a physical length. Work in arc
    // coordinates so contacts with many short segments have the same bending
    // stiffness as an isolated corner between two long straight spans.
    private readonly List<float> bendArc=new();
    internal void SpreadBends(Cast cast,float limit,Vector3 tail)
    {
        if(Path.Count<3 || !float.IsFinite(tail.X))return;
        float reach=HeavyHead?.78f:.57f;
        float step=reach/9;
        var tip=Path[^1];
        bendArc.Clear();bendArc.Add(0);
        for(int i=1;i<Path.Count;i++)
            bendArc.Add(bendArc[^1]+Vector3.Distance(Path[i-1],Path[i]));
        Vector3 Sample(float s){
            int i=bendArc.BinarySearch(s);
            if(i>=0)return Path[i];
            i=~i;
            if(i==0)return Path[0];
            if(i==Path.Count)return tip;
            return Vector3.Lerp(Path[i-1],Path[i],(s-bendArc[i-1])/(bendArc[i]-bendArc[i-1]));
        }
        // Keep the socket and coupling tangents. Ignore gentle catenaries.
        float start=Math.Max(bendArc[1],HeavyHead?.55f:.34f);
        float stop=Math.Min(bendArc[^2],Length-(HeavyHead?.29f:.18f));
        // Budget actual capsule checks, including retries, on dense routes.
        int copied=0,budget=420;
        float remaining=limit-Length;
        Span<Vector3> samples=stackalloc Vector3[96];
        Span<Vector3> curve=stackalloc Vector3[96];
        Span<Vector3> outward=stackalloc Vector3[96];
        for(int i=1;i<Path.Count-1 && budget>0;i++){
            float s=bendArc[i];
            if(s<start+step*3 || s>stop-step*3)continue;
            var incoming=Path[i]-Path[i-1];var outgoing=Path[i+1]-Path[i];
            float dot=Vector3.Dot(incoming,outgoing);
            if(dot>0 && dot*dot > 0.99995f*incoming.LengthSquared()*outgoing.LengthSquared())continue;
            float Sharpness(float at){
                var p=Sample(at);
                var a=p-Sample(at-2*step);var b=Sample(at+2*step)-p;
                return 1-Vector3.Dot(a,b)/Math.Max(1e-8f,a.Length()*b.Length());
            }
            if(Sharpness(s) < 0.085f)continue;
            // Group close turns so an S bend or both sides of a railing
            // share one solution. Bound the scratch window and query count.
            float lo=Math.Max(start,s-1.6f*reach),last=s;
            for(int j=i+1;j<Path.Count-1 && bendArc[j]<last+2*reach &&
                bendArc[j]<lo+8.5f*reach && bendArc[j]<stop-step*3;j++){
                if(Sharpness(bendArc[j])>=.085f)last=bendArc[j];
            }
            float hi=Math.Min(stop,last+1.6f*reach);
            int n=(int)MathF.Ceiling((hi-lo)/step);
            float dx=(hi-lo)/n;
            for(int j=0;j<=n;j++)samples[j]=Sample(lo+dx*j);
            // Triangular kernel with symmetric support. Fade to the exact
            // guide at each join so an accepted bend cannot move a fitting.
            for(int j=0;j<=n;j++){
                int width=Math.Min(9,Math.Min(j,n-j));
                var sum=Vector3.Zero;
                for(int k=1;k<=width;k++)
                    sum+=((samples[j+k]-samples[j])+(samples[j-k]-samples[j]))*(width+1-k);
                float t=width/9f;
                curve[j]=samples[j]+sum*(t*t*(3-2*t)/((width+1)*(width+1)));
            }
            for(int j=1;j<n;j++)
                outward[j]=2*curve[j]-curve[j-1]-curve[j+1];
            // If smoothing cuts through a support, spread its reaction
            // over the adjacent hose instead of pinning one sharp vertex.
            bool valid=false;
            float extra=0;
            for(int pass=0;pass<6;pass++){
                if(budget<n)break;
                budget-=n;
                int blocked=-1;
                float most=0;
                extra=lo-hi;
                for(int j=1;j<=n;j++){
                    var a=curve[j-1];var b=curve[j];
                    extra+=Vector3.Distance(a,b);
                    if(!HeadClearance(a,b,tip,tail)){blocked=-2;break;}
                    if(cast(a,b)>=1)continue;
                    if(blocked<0)blocked=j;
                    for(int k=j-1;k<=j;k++){
                        float d=Vector3.DistanceSquared(samples[k],curve[k]);
                        if(d>most){most=d;blocked=k;}
                    }
                }
                if(blocked==-1){valid=extra<=remaining+.00001f;break;}
                if(blocked<=0 || blocked>=n || most<1e-8f)break;
                // Project the original support onto the nearest part of
                // the new arc. Material can slide over a rail as it bends.
                float depth=0;
                Vector3 push=default;
                int center=blocked;
                int first=bendArc.BinarySearch(lo+dx*(blocked-6));
                if(first<0)first=~first;
                for(int m=first;m<Path.Count && bendArc[m]<=lo+dx*(blocked+6);m++){
                    int k=(int)MathF.Round((bendArc[m]-lo)/dx);
                    if(k<1 || k>=n)continue;
                    float best=float.MaxValue;
                    Vector3 correction=default;
                    int at=k;
                    for(int j=Math.Max(1,k-6);j<=Math.Min(n,k+6);j++){
                        var d=curve[j]-curve[j-1];var v=Path[m]-curve[j-1];
                        float t=Math.Clamp(Vector3.Dot(v,d)/Math.Max(1e-10f,d.LengthSquared()),0,1);
                        var gap=v-d*t;
                        if(gap.LengthSquared()>=best)continue;
                        best=gap.LengthSquared();correction=gap;at=t > 0.5f?j:j-1;
                    }
                    if(best<=depth || Vector3.Dot(correction,outward[k])<=0)continue;
                    depth=best;push=correction;center=at;
                }
                if(depth<1e-9f)break;
                blocked=center;
                push*=1+.012f/MathF.Sqrt(depth);
                for(int j=1;j<n;j++){
                    float t=Math.Abs(j-blocked)/(float)Math.Min(8,j<blocked?blocked:n-blocked);
                    if(t<1)curve[j]+=push*((1-t*t)*(1-t*t));
                }
            }
            // Reject a bend that would cross a thin wall on its way
            // to a clear final pose.
            for(int j=1;valid && j<n;j++){
                if(Vector3.DistanceSquared(samples[j],curve[j])<(HeavyHead?.30f*.30f:.15f*.15f))continue;
                valid=budget-- > 0 && cast(samples[j],curve[j])>=1;
            }
            if(!valid){
                while(i+1<Path.Count-1 && bendArc[i+1]<last+reach*.5f)i++;
                continue;
            }
            if(copied==0)anchors.Clear();
            while(copied<Path.Count && bendArc[copied]<lo)anchors.Add(Path[copied++]);
            for(int j=0;j<=n;j++)anchors.Add(curve[j]);
            while(copied<Path.Count && bendArc[copied]<=hi)copied++;
            remaining-=extra;start=hi;i=copied-1;
        }
        if(copied==0)return;
        while(copied<Path.Count)anchors.Add(Path[copied++]);
        Path.Clear();Length=0;
        foreach(var point in anchors)Add(point);
    }

    // A rotating free coupling can compress many stations into one crease.
    // Replace short folds with clear chords, then round the joins. Each
    // replacement lies inside the original length budget by construction.
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    internal void RelaxDrop(Cast cast,Vector3 tail)
    {
        if(Path.Count<6 || Length < 0.35f)return;
        var tip=Path[^1];
        int last=Path.Count-1,first=last;
        float offset=0;
        while(first>1 && offset<5f){
            offset+=Vector3.Distance(Path[first],Path[first-1]);
            first--;
        }
        // The guide already distributes ordinary turns. Decimating it to
        // short chords each frame would put a kink back at every rail.
        int crease=-1;
        for(int i=first+1;i<last-1;i++){
            var a=Path[i]-Path[i-1];var b=Path[i+1]-Path[i];
            if(Vector3.Dot(a,b) < 0.82f*a.Length()*b.Length()){crease=i;break;}
        }
        if(crease<0)return;
        // A fold next to the handle must not rebuild a supported bend
        // several metres away. Retain the approach up to the fold itself.
        float approach=0;
        int begin=crease;
        while(begin>first && approach < 0.55f){
            approach+=Vector3.Distance(Path[begin],Path[begin-1]);
            begin--;
        }
        first=begin;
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
                if(next > 0.26f && j>i)break;
                arc=next;j++;
            }
            // The outgoing and returning sides of a fold can be much
            // closer in space than they are along the tube. Bridge only
            // severe reversals, with the same full-radius sweep as a bend.
            int folded=j;
            for(int k=j+1;k<last && arc < 0.95f;k++){
                arc+=Vector3.Distance(prior[k-1],prior[k]);
                if(arc < 0.34f)continue;
                float chord=Vector3.Distance(prior[i],prior[k]);
                if(chord < 0.52f && chord<arc*.73f)folded=k;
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

    // The swept guide reserves room for a sphere at each fitting. Its
    // clearance points are not physical lengths of rigid hose. Fit the
    // visible centerline from the bore lip to the free span and back to
    // the actual ferrule. Keep the collision and payout history untouched.
    internal void FlexEnds(Route guide, Vector3 outward, float bore, Vector3 tail, bool heavy, Vector3 cutaway=default)
    {
        Clear();
        var p=guide.Path;
        if(p.Count<2)return;
        float length=guide.Length;
        var end=p[^1]-tail*((.13708f-(heavy?.115f:.122f))*1.5f);
        // Fade into the authored parking curve when both bends overlap.
        float blend=Math.Clamp((length-bore-.14f)/.55f,0,1);
        float front=Math.Min(bore+(heavy?.78f:.54f),length*.54f);
        float back=Math.Min(heavy?.52f:.33f,length*.44f);
        // The Heavy guide is scalloped towards the central dock. Use the
        // same angular profile as inlet() in build_models.py. Blend it out
        // on axial pulls where the bend direction is poorly defined.
        if(heavy && cutaway!=default){
            var pull=guide.At(front)-p[0];
            pull-=outward*Vector3.Dot(outward,pull);
            float slope=Vector3.Dot(pull,cutaway)/Math.Max(.12f,pull.Length());
            float cut=Math.Clamp(.5f+.5f*slope,0,1);
            bore=Math.Max(0,bore-.36f*MathF.Pow(cut,1.6f)*Math.Min(1,pull.Length()/.12f));
        }
        float lip=Math.Min(bore,front*.94f);
        var mouth=guide.At(lip);
        var a=guide.At(front);
        var b=guide.At(length-back);
        var forward=guide.At(front+.04f)-guide.At(front-.04f);
        var reverse=guide.At(length-back+.04f)-guide.At(length-back-.04f);
        if(forward.LengthSquared()<1e-9f)forward=outward;
        if(reverse.LengthSquared()<1e-9f)reverse=-tail;
        float h=Vector3.Distance(mouth,a)*.35f;
        float k=Vector3.Distance(b,end)*.39f;
        Add(p[0]);
        // Preserve the actual path in a partially closed or turning guide.
        float walked=0;
        for(int i=1;i<p.Count;i++){
            walked+=Vector3.Distance(p[i-1],p[i]);
            if(walked>=lip)break;
            Add(p[i]);
        }
        Add(mouth);
        Bend(mouth,mouth+outward*h,a-Vector3.Normalize(forward)*(.8f*h),a,lip,front);
        walked=0;
        for(int i=1;i<p.Count;i++){
            walked+=Vector3.Distance(p[i-1],p[i]);
            if(walked>=length-back)break;
            if(walked>front)Add(p[i]);
        }
        Add(b);
        Bend(b,b+Vector3.Normalize(reverse)*k,end+tail*k,end,length-back,length);

        void Bend(Vector3 x,Vector3 c,Vector3 d,Vector3 y,float from,float to)
        {
            for(int j=1;j<24;j++){
                float t=j/24f,u=1-t;
                var point=x*(u*u*u)+c*(3*u*u*t)+d*(3*u*t*t)+y*(t*t*t);
                if(blend<1){
                    var original=guide.At(from+(to-from)*t);
                    if(to==length)original+=(end-p[^1])*(t*t);
                    point=Vector3.Lerp(original,point,blend);
                }
                Add(point);
            }
            Add(y);
        }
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
    // Match the parked U-bend between the corner inlet and the central ferrule.
    // The straight lead grows as the coupling comes out of its cradle.
    internal void HeavyCradle(Vector3 outward,Vector3 diagonal,float pull)
    {
        Clear();
        const float radius=.149f*1.5f;
        float run=.366f*1.5f*MathF.Sqrt(2);
        Add(Vector3.Zero);
        for(int i=0;i<=36;i++){
            float a=i*MathF.PI/36;
            float across=radius*(1-MathF.Cos(a))+(i>18?run-2*radius:0);
            Add(outward*(pull+radius*MathF.Sin(a))+diagonal*across);
            if(i==18)Add(outward*(pull+radius)+diagonal*(run-radius));
        }
        Add(outward*(pull-.01454f*1.5f)+diagonal*run);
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
        if(Path.Count<2 || Vector3.Dot(Path[^2]-tip,tail) < 0.93f*Vector3.Distance(Path[^2],tip))return false;
        for(int i=1;i<Path.Count;i++)
            if(!HeadClearance(Path[i-1],Path[i],tip,tail))return false;
        return true;
    }

    internal bool HeavyHead {get;set;}
    private bool HeadClearance(Vector3 p,Vector3 q,Vector3 tip,Vector3 tail)
    {
        if(Vector3.DistanceSquared(p,tip)>1 && Vector3.DistanceSquared(q,tip)>1 && Vector3.DistanceSquared(p,q) < 0.09f)return true;
        var d=q-p;
        float len=Math.Max(1e-12f,d.LengthSquared());
        bool Hits(Vector3 center,float radius){
            var closest=p+d*Math.Clamp(Vector3.Dot(center-p,d)/len,0,1);
            return Vector3.DistanceSquared(closest,center)<radius*radius;
        }
        if(HeavyHead){
            // A wide, thin flange needs a disk test. A sphere around it
            // would reject even the straight hose leaving its own ferrule.
            float axial=Vector3.Dot(p-tip,tail);
            float slope=Vector3.Dot(d,tail);
            float lo=0,hi=1;
            if(Math.Abs(slope)<1e-6f){
                if(axial>-.125f || axial<-.59f)return true;
            }else{
                float a=(-.125f-axial)/slope,b=(-.59f-axial)/slope;
                lo=Math.Max(0,Math.Min(a,b));hi=Math.Min(1,Math.Max(a,b));
                if(lo>hi)return true;
            }
            var lateral=p-tip-tail*axial;
            var step=d-tail*slope;
            float t=Math.Clamp(-Vector3.Dot(lateral,step)/Math.Max(step.LengthSquared(),1e-12f),lo,hi);
            return (lateral+step*t).LengthSquared() > 0.82f*.82f;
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
    internal void LiftTail(Vector3 offset)
    {
        if(Path.Count<2 || offset.LengthSquared()<1e-12f)return;
        float window=Math.Min(Length,1.3f),arc=0;
        for(int i=Path.Count-1;i>0 && arc<window;i--){
            var old=Path[i];
            var moved=old+offset*(float)Hose.Rewind(1-arc/window);
            if(i<Path.Count-1)Length+=Vector3.Distance(moved,Path[i+1])-Vector3.Distance(old,Path[i+1]);
            arc+=Vector3.Distance(old,Path[i-1]);
            Length+=Vector3.Distance(moved,Path[i-1])-Vector3.Distance(old,Path[i-1]);
            Path[i]=moved;
        }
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
            if(d < 0.0001f)return;
            Length+=d;
        }
        Path.Add(p);
    }
    private static Vector3 Perp(Vector3 axis,Vector3 v)
    {
        var p=v-axis*Vector3.Dot(axis,v);
        if(p.LengthSquared()<1e-5f)p=Vector3.Cross(axis,Math.Abs(axis.Y) < 0.85f?Vector3.UnitY:Vector3.UnitX);
        return Vector3.Normalize(p);
    }
    // Sweep from both sides to find the near and far faces. Look for an
    // unobstructed pair of corners, then tighten against the inflated surface.
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private bool Wrap(int index,float fraction,float radius,Vector3 outward,Cast cast,float limit,Vector3 up)
    {
        Vector3 a=pins[index],b=pins[index+1],delta=b-a;
        float len=delta.Length();
        if(len < 0.001f || fraction<=0)return false;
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
        if(up.LengthSquared() > 0.01f && Vector3.Cross(axis,up).LengthSquared() > 0.25f){
            var rise=Perp(axis,up);
            float low=0;
            for(float h=.12f;h<1.6f;h*=1.65f){
                if(!Open(rise*h)){low=h;continue;}
                float high=h;
                for(int j=0;j<7;j++){
                    float mid=.5f*(low+high);
                    if(Open(rise*mid))high=mid;else low=mid;
                }
                // Long, taut spans skim the support at a shallow angle.
                  // Avoid leaving a large air gap above the inflated deck.
                  float clearance=len>16 && high<1 ? .14f : .42f;
                  var shift=rise*(high+radius*clearance);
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
            if(pull.LengthSquared() < 0.0001f)continue;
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
            if(low < 0.0008f)continue;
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
        var axis=d.LengthSquared() > 0.0001f?Vector3.Normalize(d):Vector3.UnitZ;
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

    // For a uniform field solve LÃƒâ€šÃ‚Â² - riseÃƒâ€šÃ‚Â² = (2a sinh(horizontal / 2a))Ãƒâ€šÃ‚Â²
    // using the available payout. Sample by arc length, including slopes.
    internal static void Catenary(Vector3 chord,Vector3 acceleration,float payout,Span<Vector3> offsets)
    {
        offsets.Clear();
        double g=acceleration.Length(),distance=chord.Length();
        if(g < 0.0001 || payout-distance < 0.000001 || offsets.Length<3)return;
        var up=-acceleration/(float)g;
        double rise=Vector3.Dot(chord,up);
        var horizontal=chord-up*(float)rise;
        double span=horizontal.Length();
        if(span < 0.001*distance)return;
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
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void AddLoaded(ReadOnlySpan<Vector3> samples,Cast cast)
    {
        for(int i=1;i<samples.Length-1;i++){
            var p=samples[i];
            var left=Vector3.Lerp(p,samples[i-1],.46f);
            var right=Vector3.Lerp(p,samples[i+1],.46f);
            var u=p-left;var v=right-p;
            float dot=Vector3.Dot(u,v)/Math.Max(1e-10f,u.Length()*v.Length());
            if(dot > 0.995f){Add(p);continue;}
            // At a convex support the entire chord may be blocked even
            // though a smaller radius still fits above the surface.
            for(int j=0;j<5 && cast(left,right)<1;j++){
                left=Vector3.Lerp(left,p,.4f);
                right=Vector3.Lerp(right,p,.4f);
            }
            // Quadratic Bezier chord error is |L - 2P + R| / (4 nÂ²).
            // Sample by geometric error, independent of unequal leg lengths.
            float error=(left-p+right-p).Length()*.25f;
            float turn=MathF.Acos(Math.Clamp(dot,-1,1));
            float ratio=Math.Max(u.Length(),v.Length())/Math.Max(.0001f,Math.Min(u.Length(),v.Length()));
            int steps=Math.Clamp((int)MathF.Ceiling(Math.Max(MathF.Sqrt(error/.0008f),HeavyHead ? turn*4 : turn*15*ratio)),3,64);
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
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void Drape(float limit,float sag,Cast cast,Func<Vector3,Vector3> gravity,Vector3 bow,Hose? reel)
    {
        float budget=limit-Length;
        if(budget<=.0001f || Length < 0.65f)return;
        float freedom=(float)(reel?.Freedom(budget)??1);
        if(reel!=null)sag=Math.Min(sag,(float)reel.Sag(Length));
        if(sag < 0.002f)return;
        anchors.Clear();anchors.AddRange(Path);
        float total=Length;
        Path.Clear();Length=0;Add(anchors[0]);
        Span<Vector3> offsets=stackalloc Vector3[321];
        Span<Vector3> nodes=stackalloc Vector3[321];
        Span<Vector3> loads=stackalloc Vector3[321];
        for(int k=1;k<anchors.Count;k++){
            var a=anchors[k-1];var b=anchors[k];var delta=b-a;
            float len=delta.Length();
            if(len < 0.52f || budget < 0.0001f){Add(b);continue;}
            var axis=delta/len;
            int n=Math.Clamp((int)MathF.Ceiling(len/(HeavyHead?.42f:.27f)),16,HeavyHead?160:320);
            var force=gravity(a);
            bool uniform=true;
            Vector3 Field(Vector3 point){
                var g=gravity(point);
                if(Vector3.DistanceSquared(g,force) > 0.0001f)uniform=false;
                return g;
            }
            var sagSamples=offsets[..(n+1)];
            sagSamples.Clear();
            Deflections(a,b,Field,sagSamples);
            float scale=Math.Min(len*.145f,sag*MathF.Sqrt(len/total));
            var normal=force-axis*Vector3.Dot(axis,force);
            float transversePeak=0;
            for(int i=1;i<n;i++)transversePeak=Math.Max(transversePeak,offsets[i].LengthSquared());
            if(transversePeak < 0.16f && bow!=default){
                // Even in a partial field the reel pays out a small bow
                // when most of the pull runs parallel to gravity.
                var lateral=Perp(axis,bow);
                if(Vector3.Dot(lateral,offsets[n/2])<0)lateral=-lateral;
                float residual=.48f*(1-(float)Hose.Rewind(MathF.Sqrt(transversePeak)/.4f));
                for(int i=1;i<n;i++)offsets[i]+=lateral*(residual*(float)Hose.Bend((double)i/n));
            }else if(uniform && normal.LengthSquared() > 0.0001f){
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
                if(g.LengthSquared() > 0.01f && cross.LengthSquared() > 0.001f){
                    float mag=g.Length();
                    var down=g/mag;
                    float reach=Vector3.Dot(load,down);
                    var side=Vector3.Normalize(cross);
                    float wave=sideRoom*(float)Hose.Bend(t)*MathF.Sin(MathF.PI*t*Math.Clamp(MathF.Round(len/4),1,8));
                    if(reach > 0.001f){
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
            if(dirty.Length<=n)dirty=new bool[n+32];
            Array.Fill(dirty,true,1,n);
            for(int pass=0;pass<6;pass++){
                bool clear=true;
                for(int i=1;i<n;i++)nodes[i]=a+delta*((float)i/n)+loads[i];
                for(int i=1;i<=n;i++){
                    if(!dirty[i])continue;
                    dirty[i]=false;
                    if(cast(nodes[i-1],nodes[i])>=1)continue;
                    dirty[i-1]=dirty[i]=true;
                    if(i<n)dirty[i+1]=true;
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
    private bool[] dirty=[];
    private readonly List<Vector3> stations=new(), floor=new(), relaxed=new();
    internal static bool InsideGuide(Vector3 p,Vector3 q,Vector3 axis,float depth,float radius)
    {
        float a=Vector3.Dot(p,axis),b=Vector3.Dot(q,axis);
        return a>=-.001f && a<depth+radius && b>=a && b<depth+radius+.11f &&
            (p-axis*a).LengthSquared() < 0.0001f && (q-axis*b).LengthSquared() < 0.0001f;
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    internal void Settle(float fall,float limit,Cast scene,Func<Vector3,Vector3> gravity,Hose reel)
    {

        if(fall<=0 || Length<1.1f || Path.Count<3)return;
        float free=(float)reel.Freedom(limit-Length);
        if(free < 0.001f)return;
        // The global length limit is not a request to pay out every metre.
        // Preserve the swept detour and allow local slack for the landing.
        limit=Math.Min(limit,Length+Math.Clamp(Length*.32f,1.5f,4f));
        var tip=Path[^1];var axis=Vector3.Normalize(Path[^2]-tip);
        float cast(Vector3 p,Vector3 q)=>HeadClearance(p,q,tip,axis)?scene(p,q):0;
        stations.Clear();floor.Clear();
        stations.Add(Path[0]);
        float step=HeavyHead?Math.Max(.22f,Length/180):Math.Max(.105f,Length/360);
        float s=0;
        for(int i=1;i<Path.Count;i++){
            var a=Path[i-1];var b=Path[i];
            float len=Vector3.Distance(a,b);
            int n=Math.Max(1,(int)MathF.Ceiling(len/step));
            for(int j=1;j<=n;j++){
                var p=Vector3.Lerp(a,b,(float)j/n);
                if(stations.Count>1 && Vector3.DistanceSquared(p,tip) > 0.05f && Vector3.DistanceSquared(stations[^2],p)<step*step &&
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
            if(drop > 0.001f && mag > 0.001f && i>1 && i<last-1){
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
                if(f<1 && side.LengthSquared() > 0.01f){
                    float t=s/Length;
                    var loose=p+Vector3.Normalize(side)*(Math.Min(.16f,Length*.017f)*free*
                        MathF.Sin(MathF.PI*t)*MathF.Sin(MathF.PI*t*Math.Clamp(Length/4,1,8))*Math.Min(1,travel/.3f));
                    if(cast(p,loose)>=1 && cast(stations[i],loose)>=1)p=loose;
                }
                moved|=travel > 0.001f;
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
        // An edge remains certified until one of its endpoints changes.
        if(dirty.Length<=last)dirty=new bool[last+32];
        Array.Fill(dirty,true,1,last);
        for(int pass=0;pass<10;pass++){
            bool clear=true;
            for(int i=1;i<=last;i++){
                if(!dirty[i])continue;
                dirty[i]=false;
                if(cast(floor[i-1],floor[i])>=1)continue;
                dirty[i-1]=dirty[i]=true;
                if(i<last)dirty[i+1]=true;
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
            if(!dirty[i] || cast(floor[i-1],floor[i])>=1)continue;
            int lo=i-1,hi=i;
            while(lo>0 && cast(floor[lo-1],stations[lo])<1)lo--;
            while(hi<last && cast(stations[hi],floor[hi+1])<1)hi++;
            for(int j=lo;j<=hi;j++)floor[j]=stations[j];
            i=hi;
        }
        // Relax the last unsupported ridges after the bridge repair.
        // Move only as far as the two incident capsules allow. Vertical
        // runs beside a step also pull toward their supporting edge.
        if(fall > 0.04f){
            for(int i=2;i<last-1;i++){
                var p=floor[i];
                var g=gravity(p);
                float mag=g.Length();
                if(mag < 0.001f)continue;
                var down=g/mag;
                float reach=Math.Min(.55f,mag*fall)*free;
                float fraction=cast(p,p+down*reach);
                if(fraction>=1 || reach*fraction < 0.011f)continue;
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
        // Solve tension in scratch space. Only the resulting displacement
        // and the two incident capsules need world queries. A blocked move
        // keeps the previous support instead of cutting through the lip.
        relaxed.Clear();relaxed.AddRange(floor);
        for(int pass=0;pass<16;pass++){
            bool changed=false;
            for(int j=2;j<last-1;j++){
                int i=(pass&1)==0?j:last-j;
                var p=relaxed[i];
                if(Vector3.DistanceSquared(p,tip) < 0.018f)continue;
                var next=Vector3.Lerp(p,(relaxed[i-1]+relaxed[i+1])*.5f,.68f);
                if(Vector3.DistanceSquared(next,p) < 0.000001f)continue;
                relaxed[i]=next;
                changed=true;
            }
            if(!changed)break;
        }
        for(int i=2;i<last-1;i++){
            var p=floor[i];var next=relaxed[i];
            if(p==next)continue;
            float fraction=cast(p,next);
            if(fraction<1)next=Vector3.Lerp(p,next,Math.Max(0,fraction-.01f));
            if(next!=p && cast(floor[i-1],next)>=1 && cast(next,floor[i+1])>=1)floor[i]=next;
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
                if(g.LengthSquared() > 0.0001f){
                    var up=-Vector3.Normalize(g);
                    for(float h=.002f;h < 0.04f;h*=2){
                        var a=floor[i-1]+up*h;var b=floor[i]+up*h;
                        if(cast(floor[i-2],a)<1 || cast(a,b)<1 || cast(b,floor[i+1])<1)continue;
                        floor[i-1]=a;floor[i]=b;joined=true;break;
                    }
                }
            }
            if(!joined){

                return;
            }
        }
        float length=0;
        for(int i=1;i<=last;i++){
            length+=Vector3.Distance(floor[i-1],floor[i]);
            if(length>limit)return;
        }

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

    // The player's collider can be excluded from world sweeps. Cover
    // the helmet, torso and legs along the unrolled character vertical.
    internal bool ClearsWearer(Vector3 tip,Vector3 tail,Vector3 up)
    {
        var chest=tip-tail*.75f;
        return !PassesNear(chest,.43f) && !PassesNear(chest+up*.38f,.37f) &&
               !PassesNear(chest-up*.48f,.42f) && !PassesNear(chest-up*.92f,.37f);
    }

    // Keep the side in character space. A connector twisting in its socket
    // or a few degrees of yaw across dead centre must not exchange shoulders.
    internal struct Shoulder
    {
        private int side;
        private float angle;
        internal bool Wrapped {get;private set;}
        internal bool Turning=>side!=0 && angle!=(side>0?0:MathF.PI);
        internal void OtherSide(){
            side=-side;angle=side>0?0:MathF.PI;
        }
        internal Vector3 Update(Vector3 pull,Vector3 tail,Vector3 up,float dt,bool blocked)
        {
            var right=Vector3.Normalize(Vector3.Cross(tail,up));
            float lateral=Vector3.Dot(pull,right),front=-Vector3.Dot(pull,tail);
            float span=Math.Max(.001f,MathF.Sqrt(front*front+lateral*lateral));
            bool active=Wrapped;
            Wrapped=blocked || front>span*(active?.36f:.55f);
            if(!Wrapped){side=0;return default;}
            if(side==0){
                side=lateral<0?-1:1;
                angle=side>0?0:MathF.PI;
            }
            // On a committed turn pass over the helmet, never through the
            // character. The dead band prevents repeated reversals at centre.
            if(lateral*side<-.32f*span)side=-side;
            float target=side>0?0:MathF.PI;
            float step=Math.Clamp(dt,0,.05f)*5;
            angle=MathF.Abs(target-angle)<=step?target:angle+MathF.CopySign(step,target-angle);
            return right*(.62f*MathF.Cos(angle))+up*(1.12f*MathF.Sin(angle));
        }
    }

    internal bool AroundBackpack(Vector3 entry,Vector3 tip,Vector3 tail,Vector3 offset,float radius,
        Cast cast,float sag,Func<Vector3,Vector3> gravity,Vector3 bow,Hose reel,float forward=.91f)
    {
        var knee=tip+tail*.30f;
        Clear();
        if(cast(tip,knee)<1)return false;
        pins.Add(entry);
        pins.Add(tip-tail*forward+offset);
        pins.Add(knee+offset);
        pins.Add(knee);
        return Solve(entry,knee,tip,default,default,radius,reel.Length,sag,cast,gravity,
            boot:true,bow:bow,reel:reel) && ClearsHead(tip,tail) && Length<=reel.Length;
    }

    // Keep only accepted ordinary wraps. Preview, emergency boot and hand
    // retries use separate scratch pins. Stored points never certify clearance.
    private readonly List<Vector3> supports=new(12);
    internal void RememberWrap(bool accepted)
    {
        supports.Clear();
        if(accepted && pins.Count>2)supports.AddRange(pins);
    }
    internal bool TryWrap(Vector3 entry,Vector3 exit,Vector3 end,Vector3 down,
        float radius,float limit,float sag,Cast cast,Func<Vector3,Vector3> gravity,
        Vector3 bow,Hose reel,float fall)
    {
        if(supports.Count<3 || Vector3.DistanceSquared(entry,supports[0]) > 0.01f ||
            Vector3.DistanceSquared(exit,supports[^1]) > 0.64f || cast(entry,exit)>=1)return false;
        pins.Clear();pins.Add(entry);
        float length=entry.Length()+Vector3.Distance(exit,end);
        for(int i=1;i<supports.Count;i++){
            var next=i==supports.Count-1?exit:supports[i];
            length+=Vector3.Distance(pins[^1],next);
            if(length>limit || cast(pins[^1],next)<1)return false;
            pins.Add(next);
        }
        // Re-run the normal fillet validation and let tension slide contacts.
        return Solve(entry,exit,end,down,default,radius,limit,sag,cast,gravity,
            bow:bow,reel:reel,fall:fall,warm:true) && Length<=limit;
    }

    internal bool SolveBoot(Vector3 entry,Vector3 foot,Vector3 knee,Vector3 end,float radius,float limit,Cast cast,float sag,Func<Vector3,Vector3> gravity,Vector3 bow,Hose reel,float fall)
    {
        Clear();
        pins.Add(entry);pins.Add(foot);pins.Add(knee);
        return Solve(entry,knee,end,default,default,radius,limit,sag,cast,gravity,boot:true,bow:bow,reel:reel,fall:fall);
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    internal bool Solve(Vector3 entry,Vector3 exit,Vector3 end,Vector3 down,Vector3 shift,
        float radius,float limit,float sag,Cast cast,Func<Vector3,Vector3>? gravity=null,bool boot=false,Vector3 bow=default,Hose? reel=null,float fall=0,bool warm=false)
    {
        Path.Clear();Length=0;
        if(!boot && !warm){pins.Clear();pins.Add(entry);pins.Add(exit);}
        int added=0;
        for(int i=0;!warm && i<pins.Count-1;i++)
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
                if(l < 0.0005f || r < 0.0005f){Add(corner);continue;}
                var u=(corner-prev)/l;var v=(next-corner)/r;
                float theta=MathF.Acos(Math.Clamp(Vector3.Dot(u,v),-1f,1f));
                if(theta < 0.015f){Add(corner);continue;}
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
            bool turnStart=entry.LengthSquared() > 0.0001f && Vector3.Dot(Vector3.Normalize(entry),chord)<-.5f;
            bool turnEnd=Vector3.DistanceSquared(exit,end) > 0.0001f &&
                Vector3.Dot(Vector3.Normalize(exit-end),chord) > 0.5f;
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
        if(success && sag > 0.002f){
            var field=gravity??(_=>down*9.80665f);
            Drape(limit,sag,cast,field,bow,reel);
            if(reel!=null)Settle(fall,limit,cast,field,reel);
        }
        if(success && reel!=null && !boot && Length>1.3f)
            SpreadBends(cast,limit,Vector3.Normalize(exit-end));
        if(!success){Path.Clear();Length=0;}
        return success;
    }
}
