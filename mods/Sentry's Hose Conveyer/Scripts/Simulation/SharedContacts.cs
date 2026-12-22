using V=System.Numerics.Vector3;
using Keen.VRage.Library.Mathematics;
using Keen.VRage.Physics;
using Keen.VRage.Physics.Colliders;

namespace SentryHose;

public sealed partial class HoseSystem
{
    private readonly List<Line> activeHoses=[];
    private Vector3D contactOrigin;

    // Projection is shared by the close-up meshes and the strip renderer.
    // Keep it separate from the per-reel routing cache so contact corrections
    // don't become permanent bends when the other hose leaves.
    private void Crossings()
    {
        activeHoses.Clear();
        foreach(var l in lines){
            if(l.visible && l.Routed.Path.Count>1 && l.hose.Phase is not (HosePhase.Stowed or HosePhase.Releasing))
                activeHoses.Add(l);
            else l.contacts?.Reset();
        }
        if(activeHoses.Count<2){foreach(var l in activeHoses)l.contacts?.Reset();return;}
        if((activeHoses[0].start-contactOrigin).LengthSquared()>1000000){
            contactOrigin=activeHoses[0].start;
            foreach(var l in activeHoses)l.contacts?.Reset();
        }
        foreach(var l in activeHoses){
            l.contacts??=new HoseContacts();
            l.contacts.Begin(l.Routed,HoseView.Local(l.start-contactOrigin),l.face.Heavy?.153f:.0765f,l.hose.Length,
                l.hose.Phase==HosePhase.Retracting,HoseView.Local(GravityAt((l.start+l.end)*.5)));
        }
        for(int pass=0;pass<5;pass++){
            bool changed=false;
            for(int i=0;i<activeHoses.Count;i++){
                var a=activeHoses[i];
                for(int j=i+1;j<activeHoses.Count;j++){
                    var b=activeHoses[j];
                    changed|=a.contacts!.Separate(b.contacts!);
                    changed|=b.contacts!.AvoidHead(HoseView.Local(MassCenter(a.nozzle)-b.start),HoseView.Local(a.nozzle.Up),a.face.Heavy);
                    changed|=a.contacts.AvoidHead(HoseView.Local(MassCenter(b.nozzle)-a.start),HoseView.Local(b.nozzle.Up),b.face.Heavy);
                }
            }
            if(!changed)break;
        }
        foreach(var l in activeHoses){
            var contacts=l.contacts!;
            if(!contacts.Changed){contacts.Remember(l.Routed);continue;}
            if((l.held??l.display?.A) is {} port && PhysicsField?.GetValue(port.Socket) is IPhysics sim){
                using var shell=sim.AllocateCollider(new SphereColliderArgs(l.face.Heavy?.157f:.081f));
                using var cell=l.Routed.Length>8?sim.AllocateCollider(new SphereColliderArgs(4.2f)):null;
                emptyCells.Clear();
                contacts.Finish((a,b)=>cell!=null && OpenSpan(sim,cell,l.start,a,b)?1:
                    SweepSphere(sim,shell,l.start+World(a),World(b-a)));
            }else contacts.Finish();
            l.touching=contacts.Shape.Length>0;
        }
    }

    // Test the flange on its two face normals and the common radial axes.
    // Resolve approaching relative velocity once, transferring equal and
    // opposite linear momentum when both couplings are free.
    private void HeadContact(Frame next,ref Vector3D motion)
    {
        foreach(var other in lines){
            if(other==current || !other.visible || other.hose.Phase==HosePhase.Stowed)continue;
            var a=next.Up;var b=other.nozzle.Up;
            var d=MassCenter(next)+motion-MassCenter(other.nozzle);
            if(d.LengthSquared()>2)continue;
            double penetration=double.MaxValue;
            Vector3D normal=default;
            static double Extent(Vector3D axis,Vector3D n,bool heavy){
                double c=Math.Abs(Vector3D.Dot(axis,n));
                return (heavy?.162:.18)*c+(heavy?.664:.212)*Math.Sqrt(Math.Max(0,1-c*c));
            }
            void Test(Vector3D axis){
                if(axis.LengthSquared()<1e-10)return;
                var n=axis/axis.Length();
                double p=Vector3D.Dot(n,d);
                double depth=Extent(a,n,current.face.Heavy)+Extent(b,n,other.face.Heavy)-Math.Abs(p);
                if(depth<penetration){penetration=depth;normal=p<0?-n:n;}
            }
            Test(a);Test(b);Test(Vector3D.Cross(a,b));Test(d);
            Test(d-a*Vector3D.Dot(a,d));Test(d-b*Vector3D.Dot(b,d));
            if(penetration<=0)continue;
            bool free=other.hose.Phase==HosePhase.Dropped;
            double approach=Vector3D.Dot(current.velocity-other.velocity,normal);
            if(approach<0){
                var impulse=normal*(-1.16*approach*(free?.5:1));
                current.velocity+=impulse;
                if(free){other.velocity-=impulse;other.quiet=0;}
            }
            motion+=normal*Math.Min(.16,penetration+.001);
        }
    }
}
