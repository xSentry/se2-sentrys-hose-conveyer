using V=System.Numerics.Vector3;
using Vector3D = Keen.VRage.Library.Mathematics.Vector3D;
using Keen.Game2.Client.GameSystems.UI3D;
using Keen.VRage.Core;
using Keen.VRage.Library.Mathematics;

namespace SentryHose;

internal sealed class HoseView
{
    // Sample the solid center of the UI texture across a continuous surface.
    // The default quad UVs feather each individual edge, opening seams in tubes.
    internal static void Solid(UI3DSessionComponent ui,Vector3D a,Vector3D b,Vector3D c,Vector3D d,ColorSRGB color)
    {
        var eye=ui.CameraTransform;
        var uv=new Vector2(.5f,.5f);
        ui.DrawQuad((Vector3)(a-eye),uv,(Vector3)(b-eye),uv,(Vector3)(c-eye),uv,(Vector3)(d-eye),uv,color);
    }

    // Quantize only the final lighting value. Avoid repeating the sRGB
    // conversion at every rib of a long, nearly straight run.
    private static readonly ColorSRGB[] rubberColors=Enumerable.Range(0,1025).Select(i=>{
        float value=i/4096f;
        return new ColorSRGB(value,value*1.03f,value*1.07f,1);
    }).ToArray();

    private static (float sin,float cos)[] Circle(int count,float offset)=>
        Enumerable.Range(0,count).Select(j=>MathF.SinCos(MathF.Tau*(j+offset)/count)).ToArray();
    private static readonly (float sin,float cos)[] nearRim=Circle(12,0),nearNormals=Circle(12,.5f),
        farRim=Circle(8,0),farNormals=Circle(8,.5f);

    internal Keen.Game2.Client.GameSystems.CameraSystems.CameraComponent? Camera;
    // Planes come from the actual render camera, including spectator views.
    // Cull complete bounding spheres before tessellating individual ribs.
    private readonly record struct Plane(V Normal,float Offset)
    {
        internal static Plane From(double a,double b,double c,double d,Vector3D eye)
        {
            double length=Math.Sqrt(a*a+b*b+c*c);
            if(length<1e-8)return default;
            return new(new V((float)(a/length),(float)(b/length),(float)(c/length)),
                (float)((a*eye.X+b*eye.Y+c*eye.Z+d)/length));
        }
    }

    internal void Draw(UI3DSessionComponent ui,Vector3D origin,Route route,double size,float detailBegin,float detailEnd,bool heavy)
    {
        if(route.Path.Count<2)return;
        float scale=(float)size;
        if(detailBegin==0 && detailEnd>=route.Length)return;
        var eye=ui.CameraTransform;
        var toEye=Local(eye-origin);
        Span<Plane> planes=stackalloc Plane[4];
        bool clip=false;
        if(Camera is {} camera){
            var m=camera.ViewProjectionMatrix;
            for(int i=0;i<2;i++){
                double sign=i==0?-1:1;
                planes[i]=Plane.From(m.M14+sign*m.M11,m.M24+sign*m.M21,m.M34+sign*m.M31,m.M44+sign*m.M41,eye);
                planes[i+2]=Plane.From(m.M14+sign*m.M12,m.M24+sign*m.M22,m.M34+sign*m.M32,m.M44+sign*m.M42,eye);
            }
            // Skip culling if UI and world transforms refer to different eyes.
            clip=true;
            foreach(var plane in planes)clip&=Math.Abs(plane.Offset) < 0.5f;
        }
        float pitch=scale*.189f/13;
        // Reduce radial tessellation only once the entire tube is far
        // away. Keep the same rib pitch and a single topology per span.
        bool nearView=true;
        if(route.Length>16 && detailEnd==0){
            float threshold=heavy?16:10;
            nearView=false;
            for(int i=1;i<route.Path.Count;i++){
                var a=route.Path[i-1];var v=route.Path[i]-a;
                var closest=a+v*Math.Clamp(V.Dot(toEye-a,v)/Math.Max(v.LengthSquared(),1e-10f),0,1);
                if(V.DistanceSquared(toEye,closest)<threshold*threshold){nearView=true;break;}
            }
        }
        var rim=nearView?nearRim:farRim;
        var normals=nearView?nearNormals:farNormals;
        int facets=rim.Length;
        Span<Vector3> rings=stackalloc Vector3[2*facets];
        var uv=new Vector2(.5f,.5f);
        var previous=rings[..facets];
        var current=rings[facets..];
        V side=default;
        float distance=0;
        bool first=true;
        float priorRadius=0;
        ReadOnlySpan<float> steps=[0,.003f,.011f,.01454f];
        for(int i=1;i<route.Path.Count;i++)
        {
            // Sample LOD locally, even for one taut 150 m span.
            var start=route.Path[i-1];
            var delta=route.Path[i]-start;
            float span=delta.Length();
            if(span < 0.00005f)continue;
            var axis=delta/span;
            int chunks=(int)Math.Ceiling(span/1.5f);
            float len=span/chunks;
            for(int chunk=0;chunk<chunks;chunk++)
            {
                V a=start+axis*(len*chunk), b=a+axis*len;
                if(clip){
                    var mid=(a+b)*.5f-toEye;
                    bool hidden=false;
                    foreach(var plane in planes){
                        if(V.Dot(plane.Normal,mid)+plane.Offset>=-len*.5f-.5f)continue;
                        hidden=true;break;
                    }
                    if(hidden){
                        distance+=len;
                        first=true;side=default;
                        continue;
                    }
                }
                float near=(toEye-V.Lerp(a,b,Math.Clamp(V.Dot(toEye-a,axis)/len,0,1))).Length();
                int detail=near<scale*(heavy?8:6)?3:near<scale*(heavy?18:14)?2:near<scale*(heavy?32:25)?1:0;
                float period=detail==3?pitch:detail==2?pitch*2:detail==1?pitch*4:1;
                int count=detail==3?3:detail>0?2:1;
                int section=(int)MathF.Floor(distance/period);
                float offset=0;
                for(int k=section*count;;k++)
                {
                    int phase=k%count;
                    float next=(k/count+(count==3?steps[phase]/.01454f:(float)phase/count))*period-distance;
                    if(detail==0)next=len;
                    if(first){next=0;k--;}
                    else if(next<=offset+.00002f)continue;
                    offset=Math.Min(next,len);
                    var center=a+axis*offset;
                    var tangent=axis;
                    if(offset>=len && chunk+1==chunks && i+1<route.Path.Count)
                    {
                        var avg=axis+V.Normalize(route.Path[i+1]-b);
                        if(avg.LengthSquared() > 0.0001f)tangent=V.Normalize(avg);
                    }
                    side-=tangent*V.Dot(side,tangent);
                    if(side.LengthSquared()<1e-6f)side=V.Cross(tangent,Math.Abs(tangent.Y) < 0.92f?V.UnitY:V.UnitX);
                    side=V.Normalize(side);
                    var radial=V.Cross(tangent,side);
                    float radius=scale*(detail==0?.047f:phase==0?.042f:.051f);
                    if(distance+offset < 0.024f*scale || route.Length-distance-offset < 0.024f*scale)radius=.041f*scale;
                    if(heavy)radius*=2;
                    for(int j=0;j<facets;j++)
                    {
                        var point=(center-toEye)+radius*(side*rim[j].cos+radial*rim[j].sin);
                        current[j]=new Vector3(point.X,point.Y,point.Z);
                    }
                    if(!first && (distance+offset<detailBegin+.012f || distance+offset>detailEnd-.012f))
                    for(int j=0;j<facets;j++)
                    {
                        int n=(j+1)%facets;
                        var normal=side*normals[j].cos+radial*normals[j].sin;
                        // UI geometry has no self-depth buffer. Cull the far wall.
                        if(V.Dot(normal,toEye-center)<-radius)continue;
                        float light=.82f+.23f*normal.Y+.12f*normal.X;
                        float rubber=(radius>priorRadius?.175f:radius<priorRadius?.052f:.125f)*light;
                        ui.DrawQuad(previous[j],uv,previous[n],uv,current[n],uv,current[j],uv,rubberColors[(int)(rubber*4096+.5f)]);
                    }
                    priorRadius=radius;
                    current.CopyTo(previous);
                    first=false;
                    if(offset>=len)break;
                }
                distance+=len;
            }
        }
    }

    internal static V Local(Vector3D value)=>new((float)value.X,(float)value.Y,(float)value.Z);
}
