using System.Collections.Immutable;
using Keen.VRage.Library.Utils;
using Keen.VRage.Render.Contracts;
using Keen.VRage.Render.Data;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks.Models;
using Keen.Game2.Client.GameSystems.UI3D;
using Keen.VRage.Core;
using Keen.VRage.Core.Game.Data;
using Keen.VRage.Library.Mathematics;

namespace SentryHose;

internal readonly record struct Frame(Vector3D Origin, Vector3D Right, Vector3D Up, Vector3D Out, double Size)
{
    internal static Frame At(WorldTransform transform, double size)
    {
        var origin = transform.Position;
        Vector3D Axis(double x, double y, double z) =>
            WorldTransform.Transform(new Vector3D(x,y,z),transform) - origin;
        return new Frame(origin, Axis(-1,0,0), Axis(0,1,0), Axis(0,0,-1), size);
    }

    // Preserve the local pose while the cradle translates or rotates.
    internal Frame Follow(Frame old,Frame next)
    {
        Vector3D Turn(Vector3D v)=>next.Right*Vector3D.Dot(v,old.Right)+
            next.Up*Vector3D.Dot(v,old.Up)+next.Out*Vector3D.Dot(v,old.Out);
        return this with {Origin=next.Origin+Turn(Origin-old.Origin),Right=Turn(Right),Up=Turn(Up),Out=Turn(Out)};
    }

    internal Frame Roll(double angle)
    {
        double c=Math.Cos(angle),s=Math.Sin(angle);
        return this with {Right=Right*c-Out*s,Out=Out*c+Right*s};
    }
    internal Frame Along(Vector3D axis,Vector3D reference)
    {
        var up=axis/axis.Length();
        var right=Vector3D.Cross(up,reference);
        if(right.Length()<.001)right=Vector3D.Cross(up,Math.Abs(up.Y)<.95?Vector3D.Up:Vector3D.Right);
        right/=right.Length();
        return this with {Right=right,Up=up,Out=Vector3D.Cross(right,up)};
    }
    internal bool Heavy { get; init; }
    internal const double HoseSize=1.5;
    internal const double Tail=.13708; // collision and parking reference inside the hose
    internal static Frame Socket(Port port) => port.Face is {} d ?
        At(d.Transform.Transform*port.Entity.Data.GetWorldTransform(),Math.Max(d.Scale.X,d.Scale.Y)<=.51f?.5:1.5) :
        At(port.Socket.WorldSpacePivotTransform, port.Socket.Pivot.Translation.Z < -.25 ? 1.5 : .5) with {Heavy=port.Heavy};

    internal static Frame Blend(Frame a, Frame b, double t)
    {
        if (t >= 1) return b;
        if (t <= 0) return a;
        System.Numerics.Vector3 V(Vector3D v) => new((float)v.X,(float)v.Y,(float)v.Z);
        System.Numerics.Quaternion Rotation(Frame f)
        {
            var x=V(f.Right); var y=V(f.Up); var z=V(f.Out);
            return System.Numerics.Quaternion.CreateFromRotationMatrix(new System.Numerics.Matrix4x4(
                x.X,x.Y,x.Z,0,y.X,y.Y,y.Z,0,z.X,z.Y,z.Z,0,0,0,0,1));
        }
        var q = System.Numerics.Quaternion.Slerp(Rotation(a),Rotation(b),(float)t);
        Vector3D Axis(System.Numerics.Vector3 axis)
        {
            var v = System.Numerics.Vector3.Transform(axis,q);
            return new(v.X,v.Y,v.Z);
        }
        return new(a.Origin+(b.Origin-a.Origin)*t,Axis(System.Numerics.Vector3.UnitX),
            Axis(System.Numerics.Vector3.UnitY),Axis(System.Numerics.Vector3.UnitZ),a.Size+(b.Size-a.Size)*t);
    }

    internal Vector3D Point(double x, double y, double z) =>
        Origin + (Right*x + Up*y + Out*z)*Size;
    // Points in the Blender model are measured inwards from the front plane.
    private double Offset => Size < 1 ? .0438804 : .01276024;
    internal Vector3D Front(double x,double y,double depth) => Point(x,y,-depth-Offset);
    internal float AxisX => Heavy ? 0 : Size<1 ? -.078f : -.084f;
    internal float SeatY => Heavy ? 0 : Size<1 ? 0f : -.059f;
    internal float SeatZ => Heavy ? .393f : Size<1 ? .406f : .104f;
    internal Vector3D Outlet => Heavy ? Front(-.366,.366,.24138) : Front(AxisX,Size<1?0:.163,Size<1?.38:.174);
    internal Vector3D Cradle => Front(AxisX,SeatY,SeatZ);
    internal Frame Parked => Heavy ? (this with {Origin=Cradle,Up=Out,Out=-Up}).Roll(Math.PI/4) : Size<1 ? this with {Origin=Cradle,Up=-Out,Out=Up} : this with {Origin=Cradle};
    internal Vector3D Button => Front(.396,Heavy?.386:.101,Heavy?.085:.001);
}

internal sealed class Reel
{
    private static readonly ImmutableArray<StringId> CouplingParts =
        [StringId.Get("Stowed_SentryFinish")];
    private RootEntity root,drum;
    private ModelEntity disc;
    private static readonly ImmutableArray<StringId> DrumParts=[StringId.Get("Spool_Chrome")];
    private ModelEntity endModel;
    private IDisposable? glow;
    internal void Glow(RenderContracts contracts)
    {
        if(endModel.IsValid && glow==null)
            glow=contracts.GetMeshEffectSystem().CreateHighlight(endModel,HosePlugin.ConveyorGlow,StringId.Get("Stowed"));
    }
    internal void ClearGlow(){glow?.Dispose();glow=null;}

    // Pool close-up rubber sections. The two far spans keep the inexpensive
    // continuous strip renderer. Only the part near the camera needs full PBR.
    private static readonly ImmutableArray<StringId> RibParts=[StringId.Get("Stowed_Rubber")];
    private readonly List<(RootEntity root, ModelEntity mesh)> sleeves=[];
    internal float DetailBegin,DetailEnd;
#if HOSE_SMOKE
    internal int Changed,Frames,MaxRibs;
    internal double MaxTurn;
    internal string TakeMetrics(){
        string stats=$"frames={Frames} ribs={MaxRibs} updates={Changed} turn={MaxTurn:F2}";
        Frames=Changed=MaxRibs=0;MaxTurn=0;
        return stats;
    }
#endif
    private readonly List<WorldTransform> poses=[];
    private readonly Bellows bellows=new();

    private void Trim(int count)
    {
        while(sleeves.Count>count)
        {
            var part=sleeves[^1];
            if(part.mesh.IsValid)part.mesh.Dispose();
            if(part.root.IsValid)part.root.Dispose();
            sleeves.RemoveAt(sleeves.Count-1);
            poses.RemoveAt(poses.Count-1);
        }
    }
    private static WorldTransform AxialPose(Frame frame,Frame face)
    {
        if(face.Heavy)
        {
            // The handle assembly parks at 45 degrees between the corner guides.
            var aligned=frame.Roll(-Math.PI/4);
            return Pose(aligned with {Up=-aligned.Out,Out=aligned.Up});
        }
        return Pose(face.Size<1 ? frame with {Up=frame.Out,Out=-frame.Up} : frame);
    }
    internal readonly Route Surface=new();
    internal void Rubber(RenderContracts contracts,BlockModelComponent model,Frame face,Route guide,Vector3D start,Vector3D eye,Vector3D tail)
    {
        DetailBegin=DetailEnd=0;
        var route=Surface;
        // Depth from the parked feed to the bearing lip in the model.
        float bore=face.Heavy?.30507f:face.Size<1?.085f:.0195f;
        route.FlexEnds(guide,HoseView.Local(face.Out),bore,HoseView.Local(tail),face.Heavy,
            face.Heavy?HoseView.Local((face.Right-face.Up)*.70710678):default);
        float length=route.Length;
        var view=HoseView.Local(eye-start);
        float best=36,nearest=0,arc=0;
        for(int i=1;i<route.Path.Count;i++)
        {
            var p=route.Path[i-1];var v=route.Path[i]-p;
            float t=Math.Clamp(System.Numerics.Vector3.Dot(view-p,v)/v.LengthSquared(),0,1);
            float d=(view-p-v*t).LengthSquared();
            if(d<best){best=d;nearest=arc+t*v.Length();}
            arc+=v.Length();
        }
        if(best>=36 || length<.06f){Trim(0);return;}
        bellows.Fit(route,nearest,face.Heavy,HoseView.Local(tail));
        // Creating hundreds of render entities in one frame stalls the
        // render thread. The continuous strip covers the unbuilt suffix.
        int count=Math.Min(bellows.Parts.Count,sleeves.Count+24);
        Trim(count);
        float s=(float)face.Size;
        float front=s<1?-.125f:-.375f;
        var local=new RelativeTransform(new Vector3(-.125f+face.AxisX*s,-.125f-face.SeatY*s,-front-face.SeatZ*s));
        Vector3D up=face.Up;
#if HOSE_SMOKE
        Frames++;MaxRibs=Math.Max(MaxRibs,count);
        Vector3D prevAxis=default;
#endif
        for(int i=0;i<count;i++)
        {
            var part=bellows.Parts[i];
            var p=World(part.Center);
            var axis=World(part.Axis);
            axis/=axis.Length();
#if HOSE_SMOKE
            if(i>0)MaxTurn=Math.Max(MaxTurn,Math.Acos(Math.Clamp(Vector3D.Dot(axis,prevAxis),-1,1))*180/Math.PI);
            prevAxis=axis;
#endif
            up-=axis*Vector3D.Dot(up,axis);
            if(up.Length()<.001)up=Vector3D.Cross(axis,Math.Abs(axis.Y)<.95?Vector3D.Up:Vector3D.Right);
            up/=up.Length();
            // Orthogonalize before undoing the parked roll on a curved heavy span.
            var rib=face with {Origin=start+p-axis*.216525,Up=axis,Out=up,Right=Vector3D.Cross(axis,up)};
            var pose=AxialPose(rib,face);
            if(i==sleeves.Count)
            {
                var parent=contracts.CreateRootEntity("Sentry bellows",in pose,autoActivate:false);
                var mesh=contracts.CreateModelEntity("Rubber",model.Model,local,parent,RenderFlags.Visible);
                mesh.SetVisibleParts(RibParts);
                sleeves.Add((parent,mesh));
                poses.Add(pose);
                parent.Activate();
            }
            else if(!poses[i].Equals(pose))
            {
#if HOSE_SMOKE
                Changed++;
#endif
                sleeves[i].root.UpdateTransform(in pose);
                poses[i]=pose;
            }
        }
        DetailBegin=bellows.Begin;DetailEnd=bellows.VisibleEnd(count);
        static Vector3D World(System.Numerics.Vector3 p)=>new(p.X,p.Y,p.Z);
    }
    internal void Reset()
    {
        Trim(0);
        if(disc.IsValid) disc.Dispose();
        if(drum.IsValid) drum.Dispose();
        ClearGlow();
        if(endModel.IsValid) endModel.Dispose();
        if(root.IsValid) root.Dispose();
        Forget();
    }

    // The client teardown hook disposes live handles before a scene change.
    internal void Forget() { Surface.Clear();glow=null;sleeves.Clear();poses.Clear();DetailBegin=DetailEnd=0;endModel=disc=default; root=drum=default; }

    internal static WorldTransform Pose(Frame frame)
    {
        var rotation=Quaternion.CreateFromRotationMatrix(Matrix.CreateWorld(Vector3.Zero,(Vector3)frame.Out,(Vector3)frame.Up));
        return new WorldTransform(frame.Origin,rotation);
    }

    internal void Move(RenderContracts contracts,Frame frame,BlockModelComponent model,Frame face,double span)
    {
        var pose=AxialPose(frame,face);
        double spin=span/(face.Size*.21);
        var drumPose=Pose(face with {
            Origin=face.Front(face.AxisX,0,.06),
            Up=face.Up*Math.Cos(spin)+face.Right*Math.Sin(spin)});
        if (!root.IsValid)
        {
            root=contracts.CreateRootEntity("Sentry hose coupling",in pose,autoActivate:false);
            float s=(float)face.Size;
            float front=s<1 ? -.125f : -.375f;
            // Offset the compiled model origin to the center of the bayonet.
            var local=new RelativeTransform(new Vector3(-.125f+face.AxisX*s,-.125f-face.SeatY*s,-front-face.SeatZ*s));
            endModel=contracts.CreateModelEntity("Sentry hose coupling", model.Model,local,root,RenderFlags.Visible);
            endModel.SetVisibleParts(CouplingParts);
            if(face.Size>1){root.Activate();return;}
            drum=contracts.CreateRootEntity("Sentry take-up drum",in drumPose,autoActivate:false);
            var hub=new RelativeTransform(new Vector3(-.125f+face.AxisX*s,-.125f,-front-.06f*s));
            disc=contracts.CreateModelEntity("Drum",model.Model,hub,drum,RenderFlags.Visible);
            disc.SetVisibleParts(DrumParts);
            drum.Activate();
            root.Activate();
        }
        else {root.UpdateTransform(in pose);if(drum.IsValid)drum.UpdateTransform(in drumPose);}
    }

    internal void Panel(UI3DSessionComponent ui, Frame frame, bool parked, double remaining)
    {
        if (parked) return;
        int count = frame.Size < 1 ? 6 : 10;
        var active = remaining < .1 ? new ColorSRGB(1f,.15f,.05f,1f) :
            remaining < .25 ? new ColorSRGB(1f,.6f,.06f,1f) : new ColorSRGB(.1f,.95f,1f,1f);
        for (int i=0; i<count; i++)
        {
            double x=frame.Heavy?.085+.042*(i-4.5):.396;
            double y=frame.Heavy?.468:-.238+.214*(i+.5)/count;
            double depth=frame.Heavy?.032:.006;
            double w=frame.Heavy?.0135:frame.Size<1?.020:.018;
            double h=frame.Heavy?.0115:(frame.Size<1?.125:.107)/(2*count);
            var color = i < remaining*count ? active : new ColorSRGB(.09f,.14f,.16f,1f);
            HoseView.Solid(ui,frame.Front(x-w,y-h,depth),frame.Front(x+w,y-h,depth),
                frame.Front(x+w,y+h,depth),frame.Front(x-w,y+h,depth),color);
        }
    }
}

