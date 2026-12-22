using System.Numerics;

namespace SentryHose;

// Compare with a fixed reference so slow motion accumulates and wakes the line.
// The simulation and contact queries stay active while the visible shape rests.
internal sealed class RestPose
{
    private readonly List<Vector3> guide=new();
    private long since;
    private float length;
    internal void Wake()=>guide.Clear();
    internal bool Hold(Route target,long now,bool eligible)
    {
        if(!eligible || target.Path.Count<2){Wake();return false;}
        var p=target.Path;
        // Station count and spacing change as the contact solver subdivides
        // a slope. Compare the same physical locations along the line.
        bool stable=guide.Count>0 && MathF.Abs(length-target.Length) < 0.008f &&
            Vector3.DistanceSquared(p[^1],guide[^1]) < 0.0005f*.0005f;
        int n=stable?guide.Count-1:Math.Clamp((int)MathF.Ceiling(target.Length/.10f),8,1600);
        if(!stable)guide.Clear();
        int j=1;
        float walked=0;
        for(int i=1;i<=n;i++){
            float s=target.Length*i/n;
            while(j<p.Count-1){
                float d=Vector3.Distance(p[j-1],p[j]);
                if(walked+d>=s)break;
                walked+=d;j++;
            }
            var v=p[j]-p[j-1];
            var point=p[j-1]+v*Math.Clamp((s-walked)/Math.Max(v.Length(),.00001f),0,1);
            if(!stable)guide.Add(point);
            else if(Vector3.DistanceSquared(point,guide[i-1]) > 0.008f*.008f){
                Wake();return false;
            }
        }
        if(stable)return now-since>=550;
        guide.Add(p[^1]);length=target.Length;since=now;
        return false;
    }
}

internal readonly record struct Rib(Vector3 Center,Vector3 Axis);

internal sealed class Bellows
{
    // One instance spans a 21.81 mm pitch with a 9 mm liner on either side.
    internal const float Pitch=.02181f;
    internal readonly List<Rib> Parts=new(424);
    private readonly List<Vector3> centers=new(424);
    internal float Begin,End;
    // Arc coordinate of each rib, including extra samples in tight bends.
    private readonly List<float> stations=new(424);
    internal float VisibleEnd(int count)=>count>=Parts.Count?End:
        count<=0?Begin:Math.Min(End,stations[count-1]+Pitch*.5f);

    private float minCosine=.98163f;
    private void Place(Vector3 center,Vector3 axis,float station,int depth=0)
    {
        if(Parts.Count>0 && depth<6){
            var prev=Parts[^1];
            // Bound the outside edge travel, including rotation. At 11 degrees
            // the two liner skirts still overlap by more than five millimetres.
            if(Vector3.Dot(axis,prev.Axis)<minCosine ||
                Vector3.DistanceSquared(center,prev.Center) > 0.026f*.026f){
                var mid=prev.Axis+axis;
                if(mid.LengthSquared()<1e-8f)
                    mid=Vector3.Cross(axis,Math.Abs(axis.Y) < 0.95f?Vector3.UnitY:Vector3.UnitX);
                Place((prev.Center+center)*.5f,Vector3.Normalize(mid),(stations[^1]+station)*.5f,depth+1);
                Place(center,axis,station,depth+1);
                return;
            }
        }
        Parts.Add(new Rib(center,axis));stations.Add(station);
    }

    internal void Fit(Route route,float nearest,bool heavy=false,Vector3? collarAxis=null)
    {
        minCosine=heavy?.9954f:.98163f;
        float length=route.Length;
        int n=(int)MathF.Ceiling(length/Pitch);
        int last=Math.Max(0,(int)MathF.Floor((length-nearest-4.5f)/Pitch));
        int first=Math.Min(n-1,(int)MathF.Ceiling((length-nearest+4.5f)/Pitch)-1);
        Begin=Math.Max(0,length-(first+1)*Pitch);End=length-last*Pitch;
        Parts.Clear();centers.Clear();stations.Clear();
        int segment=1;
        float walked=0;
        var path=route.Path;
        // The extra samples keep the same orientations when the camera and
        // the near-detail window move. Anchor rib phase to the coupling.
        for(int i=first+4;i>=last-4;i--){
            float distance=length-(i+.5f)*Pitch;
            while(segment<path.Count-1){
                float gap=Vector3.Distance(path[segment-1],path[segment]);
                if(distance<=walked+gap)break;
                walked+=gap;segment++;
            }
            var a=path[segment-1];var v=path[segment]-a;
            var point=a+v*((distance-walked)/v.Length());
            // Extrapolate only outside the metal joint. Every visible rib
            // follows the same bend as the continuous distant surface.
            if(distance>length && collarAxis is {} outward)
                point=path[^1]-outward*(distance-length);
            centers.Add(point);
        }
        for(int i=4;i<centers.Count-4;i++){
            // Average the tangent over both sides of a contact, so one
            // polyline corner cannot open the outside of the bellows.
            var axis=centers[i+4]-centers[i-4];
            if(collarAxis is {} collar && last==0 && i==centers.Count-5)
                axis=-collar;
            if(axis.LengthSquared()<1e-8f)axis=centers[i+1]-centers[i];
            if(axis.LengthSquared()<1e-8f)axis=Parts.Count>0?Parts[^1].Axis:Vector3.UnitX;
            Place(centers[i],Vector3.Normalize(axis),length-(first+4-i+.5f)*Pitch);
        }
    }
}
