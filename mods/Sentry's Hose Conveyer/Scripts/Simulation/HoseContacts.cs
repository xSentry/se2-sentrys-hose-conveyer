using System.Numerics;

namespace SentryHose;

// Independent hoses share a contact pass after their world solves. A short
// capsule covers every span, including the long, straight payout segments.
internal sealed class HoseContacts
{
    internal readonly Route Shape=new();
    private const int Chunk=12;
    private readonly List<Vector3> points=[],rest=[],prior=[];
    private readonly List<float> stations=[];
    private readonly List<(Vector3 lo,Vector3 hi)> bounds=[];
    private Vector3 origin,lower,upper,up;
    private float radius,limit;
    private bool moved;
    private float spread;
    internal void Reset()=>Shape.Clear();

    // Retain a baseline even during separation. The next frame may
    // re-enter contact or change the guide's tessellation.
    internal void Remember(Route source)=>Shape.Prefix(source.Path,float.MaxValue);

    internal void Begin(Route source,Vector3 offset,float r,float capacity,bool returning=false,Vector3 gravity=default)
    {
        radius=r;limit=capacity;
        up=gravity.LengthSquared() > 0.01f?-Vector3.Normalize(gravity):default;
        points.Clear();stations.Clear();prior.Clear();
        float s=0;
        points.Add(Vector3.Zero);stations.Add(0);
        for(int i=1;i<source.Path.Count;i++){
            var a=source.Path[i-1];var b=source.Path[i];
            float len=Vector3.Distance(a,b);
            int steps=Math.Max(1,(int)MathF.Ceiling(len/(source.Length>16?1.7f*r:1.3f*r)));
            for(int j=1;j<=steps;j++){
                points.Add(Vector3.Lerp(a,b,(float)j/steps));
                stations.Add(s+len*j/steps);
            }
            s+=len;
        }
        // Track the side of contact across a change of tessellation.
        int k=1;float walked=0;
        for(int i=0;i<points.Count;i++){
            if(Shape.Path.Count<2){prior.Add(points[i]);continue;}
            float d=stations[i]*Shape.Length/Math.Max(.001f,s);
            while(k<Shape.Path.Count-1){
                float gap=Vector3.Distance(Shape.Path[k-1],Shape.Path[k]);
                if(walked+gap>=d)break;
                walked+=gap;k++;
            }
            var p=Shape.Path[k-1];var q=Shape.Path[k];
            prior.Add(origin-offset+Vector3.Lerp(p,q,Math.Clamp((d-walked)/Math.Max(.00001f,Vector3.Distance(p,q)),0,1)));
        }
        rest.Clear();rest.AddRange(points);
        origin=offset;moved=false;
        // A taut line carries transverse forces well beyond the nearest
        // rib. Spreading them avoids paying for a sharp local kink.
        spread=Math.Max(radius*7,Math.Min(24,s*.16f));
        // Advect the previous route with both endpoints. Limit the relative
        // recovery per step, including samples newly entering a contact patch.
        // A binary "was touching" mask can drop a whole bend on remeshing.
        if(!returning && Shape.Path.Count>1 && Math.Abs(Shape.Length-s)<4 &&
            Vector3.DistanceSquared(prior[^1],points[^1])<1 && prior[0].LengthSquared()<1){
            var head=points[^1]-prior[^1];
            for(int i=1;i<points.Count-1;i++){
                // Keep only the actual fittings rigid. A long taper here
                // lets changes of the last fillet jump through the blend.
                float free=Math.Min(stations[i]-.57f,s-stations[i]-.26f);
                if(free<=0)continue;
                var advected=prior[i]+Vector3.Lerp(-prior[0],head,stations[i]/s);
                var delta=advected-points[i];
                // Preserve upward relief while following the freshly swept
                // guide at supports. Never warm-start through a rising edge.
                if(up!=default)delta=up*Math.Max(0,Vector3.Dot(delta,up));
                float dist=delta.Length();
                if(dist<=.018f)continue;
                float fade=Math.Clamp(free/.32f,0,1);
                points[i]+=delta*((dist-.018f)/dist*fade*fade*(3-2*fade));
                moved=true;
            }
        }
        Shape.HeavyHead=source.HeavyHead;
        Refit();
    }

    private void Refit()
    {
        bounds.Clear();
        lower=upper=points[0];
        for(int i=0;i<points.Count-1;i+=Chunk){
            var lo=points[i];var hi=lo;
            for(int j=i+1;j<=i+Chunk && j<points.Count;j++){
                lo=Vector3.Min(lo,points[j]);hi=Vector3.Max(hi,points[j]);
            }
            bounds.Add((lo,hi));
            lower=Vector3.Min(lower,lo);upper=Vector3.Max(upper,hi);
        }
    }

    internal static Vector3 Gap(Vector3 a,Vector3 b,Vector3 c,Vector3 d,out float s,out float t)
    {
        var u=b-a;var v=d-c;var w=a-c;
        float aa=Math.Max(1e-12f,u.LengthSquared()),bb=Math.Max(1e-12f,v.LengthSquared());
        float ab=Vector3.Dot(u,v),ar=Vector3.Dot(u,w),br=Vector3.Dot(v,w);
        float det=aa*bb-ab*ab;
        s=det<1e-12f?0:Math.Clamp((ab*br-bb*ar)/det,0,1);
        t=Math.Clamp((ab*s+br)/bb,0,1);
        s=Math.Clamp((ab*t-ar)/aa,0,1);
        return w+u*s-v*t;
    }

    private float Mobility(float at)=>Math.Clamp(Math.Min(at-.38f,stations[^1]-at-.09f)/.35f,0,1);
    private void Deflect(int index,float at,Vector3 delta)
    {
        // Spread the reaction across neighbouring ribs instead of kinking
        // a single sample. Keep the two rigid fittings fixed.
        float width=Math.Min(spread,Math.Min(at,stations[^1]-at));
        int first=index;
        while(first>1 && at-stations[first-1]<width)first--;
        for(int i=Math.Max(1,first);i<points.Count-1 && stations[i]-at<width;i++){
            float u=Math.Abs(stations[i]-at)/width;
            if(u>=1)continue;
            points[i]+=delta*((1-u*u*(3-2*u))*Mobility(stations[i]));
        }
        moved=true;
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveOptimization)]
    internal bool Separate(HoseContacts other)
    {
        float gap=radius+other.radius+.009f;
        var shift=other.origin-origin;
        var separation=Vector3.Max(lower-other.upper-shift,other.lower+shift-upper);
        if(separation.X>gap || separation.Y>gap || separation.Z>gap)return false;
        bool hit=false;
        int over=0;
        bool supported=up!=default && Vector3.Dot(up,other.up) > 0.95f;
        for(int a=0;a<bounds.Count;a++)for(int b=0;b<other.bounds.Count;b++){
            var x=bounds[a];var y=other.bounds[b];
            var diff=Vector3.Max(x.lo-y.hi-shift,y.lo+shift-x.hi);
            if(diff.X>gap || diff.Y>gap || diff.Z>gap)continue;
            for(int i=a*Chunk;i<Math.Min((a+1)*Chunk,points.Count-1);i++)
            for(int j=b*Chunk;j<Math.Min((b+1)*Chunk,other.points.Count-1);j++){
                var p=points[i];var q=points[i+1];
                var a0=shift+other.points[j];var a1=shift+other.points[j+1];
                var space=Vector3.Max(Vector3.Min(p,q)-Vector3.Max(a0,a1),Vector3.Min(a0,a1)-Vector3.Max(p,q));
                if(space.X>gap || space.Y>gap || space.Z>gap)continue;
                var d=Gap(p,q,a0,a1,out float s,out float t);
                float len=d.Length();
                if(len>=gap-.0005f)continue;
                float u=stations[i]+s*(stations[i+1]-stations[i]);
                float v=other.stations[j]+t*(other.stations[j+1]-other.stations[j]);
                float weight=Mobility(u)+other.Mobility(v);
                if(weight < 0.15f)continue;
                var old=Vector3.Lerp(prior[i],prior[i+1],s)-shift-Vector3.Lerp(other.prior[j],other.prior[j+1],t);
                var da=points[i+1]-points[i];var db=other.points[j+1]-other.points[j];
                // A deck cannot give way. Over shallow spans let the line
                // already above the other take the load. Keep the same
                // ordering across neighbouring capsules during this pass.
                if(supported && Math.Abs(Vector3.Dot(da,up)) < 0.45f*da.Length() &&
                    Math.Abs(Vector3.Dot(db,up)) < 0.45f*db.Length()){
                    if(over==0)over=Vector3.Dot(old,up)<-.002f?-1:1;
                    float h=Vector3.Dot(d,up);
                    float rise=MathF.Sqrt(Math.Max(0,gap*gap-len*len+h*h))-over*h;
                    var top=over>0?this:other;
                    float at=over>0?u:v;
                    float freedom=top.Mobility(at);
                    if(freedom > 0.15f){
                        top.Deflect(over>0?i:j,at,up*Math.Min(.25f,rise/freedom));
                        hit=true;
                        continue;
                    }
                }
                var axis=Vector3.Cross(da,db);
                if(axis.LengthSquared()>1e-9f){
                    axis=Vector3.Normalize(axis);
                    if(Vector3.Dot(axis,old)<0)axis=-axis;
                }else axis=old.LengthSquared()>1e-8f?Vector3.Normalize(old):Vector3.UnitY;
                var n=len > 0.0001f && Vector3.Dot(d,old)>=0?d/len:axis;
                var delta=n*Math.Min(.12f,(gap-Vector3.Dot(d,n))/weight);
                Deflect(i,u,delta);other.Deflect(j,v,-delta);hit=true;
            }
        }
        if(hit){Refit();other.Refit();}
        return hit;
    }

    internal bool AvoidHead(Vector3 center,Vector3 up,bool heavy=true)
    {
        if(Vector3.DistanceSquared(center,Vector3.Clamp(center,lower,upper))>1)return false;
        bool hit=false;
        for(int i=1;i<points.Count-1;i++){
            var d=points[i]-center;
            if(d.LengthSquared()>1)continue;
            float y=Vector3.Dot(d,up);
            var radial=d-up*y;
            float r=radial.Length();
            float side=(heavy?.67f:.217f)+radius-r,face=(heavy?.17f:.185f)+radius-Math.Abs(y);
            if(side<=0 || face<=0 || Mobility(stations[i]) < 0.1f)continue;
            var delta=face<side || r < 0.001f?up*MathF.CopySign(face,y):radial*(side/r);
            Deflect(i,stations[i],Contact.Limit(delta,.13f));hit=true;
        }
        if(hit)Refit();
        return hit;
    }

    internal bool Changed=>moved;
    internal void Finish(Route.Cast? cast=null)
    {
        Shape.Clear();
        if(!moved)return;
        Shape.Add(default);
        for(int i=1;i<points.Count;i++){
            var p=points[i];
            if(cast!=null && (p!=rest[i] || points[i-1]!=rest[i-1]) &&
                (cast(rest[i],p)<1 || cast(points[i-1],p)<1)){
                Shape.Clear();return;
            }
            Shape.Add(p);
        }
        // The free head takes up the extra arc on the following step.
        // Allow up to one part in a thousand of transient elastic strain.
        if(Shape.Length>limit*1.001f)Shape.Clear();
    }
}
