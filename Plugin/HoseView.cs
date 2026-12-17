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

    internal void Draw(UI3DSessionComponent ui,Vector3D origin,Route route,double size,float detailBegin,float detailEnd)
    {
        if(route.Path.Count<2)return;
        float scale=(float)size;
        if(detailBegin==0 && detailEnd>=route.Length)return;
        var eye=ui.CameraTransform;
        var toEye=Local(eye-origin);
        float pitch=scale*.189f/13;
        const int facets=12;
        Span<Vector3D> rings=stackalloc Vector3D[2*facets];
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
            if(span<.00005f)continue;
            var axis=delta/span;
            int chunks=(int)Math.Ceiling(span/1.5f);
            float len=span/chunks;
            for(int chunk=0;chunk<chunks;chunk++)
            {
                V a=start+axis*(len*chunk), b=a+axis*len;
                float near=(toEye-V.Lerp(a,b,Math.Clamp(V.Dot(toEye-a,axis)/len,0,1))).Length();
                int detail=near<scale*6?3:near<scale*14?2:near<scale*25?1:0;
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
                        if(avg.LengthSquared()>.0001f)tangent=V.Normalize(avg);
                    }
                    side-=tangent*V.Dot(side,tangent);
                    if(side.LengthSquared()<1e-6f)side=V.Cross(tangent,Math.Abs(tangent.Y)<.92f?V.UnitY:V.UnitX);
                    side=V.Normalize(side);
                    var radial=V.Cross(tangent,side);
                    float radius=scale*(detail==0?.047f:phase==0?.042f:.051f);
                    if(distance+offset<.024f*scale || route.Length-distance-offset<.024f*scale)radius=.041f*scale;
                    for(int j=0;j<facets;j++)
                    {
                        float angle=MathF.Tau*j/facets;
                        var point=center+radius*(side*MathF.Cos(angle)+radial*MathF.Sin(angle));
                        current[j]=origin+new Vector3D(point.X,point.Y,point.Z);
                    }
                    if(!first && (distance+offset<detailBegin+.012f || distance+offset>detailEnd-.012f))
                    for(int j=0;j<facets;j++)
                    {
                        int n=(j+1)%facets;
                        float angle=MathF.Tau*(j+.5f)/facets;
                        var normal=side*MathF.Cos(angle)+radial*MathF.Sin(angle);
                        // UI geometry has no self-depth buffer. Cull the far wall.
                        if(V.Dot(normal,toEye-center)<-radius)continue;
                        float light=.82f+.23f*normal.Y+.12f*normal.X;
                        float rubber=(radius>priorRadius?.175f:radius<priorRadius?.052f:.125f)*light;
                        Solid(ui,previous[j],previous[n],current[n],current[j],new ColorSRGB(rubber,rubber*1.03f,rubber*1.07f,1));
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
