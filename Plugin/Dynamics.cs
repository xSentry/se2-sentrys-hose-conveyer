using Keen.VRage.DCS.Scenes;
using Keen.VRage.Core.Game.Systems;
using Keen.Game2.Simulation.RuntimeSystems.CoreScenes;
using Keen.Game2.Game.SessionComponents;
using V=System.Numerics.Vector3;
using Keen.Game2.Simulation;
using Keen.Game2.Simulation.WorldObjects.Characters;
using Keen.VRage.Core;
using Keen.VRage.Core.Game.Data;
using Keen.VRage.Core.Game.GameSystems.Queries;
using Keen.VRage.DCS.Accessors;
using Keen.VRage.DCS.Components;
using Keen.VRage.DCS.CoreData;
using Keen.VRage.Physics;
using Keen.VRage.Physics.Colliders;
using Keen.VRage.Physics.Components;
using Keen.VRage.Physics.Data;
using Keen.VRage.Physics.Queries;
using Keen.VRage.Library.Mathematics;
using Keen.VRage.Library.Memory;
using static SentryHose.HoseView;

namespace SentryHose;
public sealed partial class HosePlugin
{
    // Frame.Up points back toward the hose. Integrate the mass centre,
    // keeping the model pivot for rendering and hose attachment only.
    private const double HeadBias=.094;
    private static Vector3D MassCenter(Frame head)=>head.Origin-head.Up*HeadBias;
    private IPhysics? contactWorld;
    private Vector3D previousPlayer,playerVelocity;
    private long playerTime;
    private void TrackPlayer(Vector3D pos)
    {
        long now=Environment.TickCount64;
        double dt=(now-playerTime)*.001;
        if(dt<=0)return;
        var v=(pos-previousPlayer)/dt;
        if(dt>.2 || v.Length()>250)playerVelocity=default;
        else playerVelocity+=(v-playerVelocity)*(1-Math.Exp(-dt*30));
        previousPlayer=pos;playerTime=now;
    }

    private void TrackGrip(Frame target,long now)
    {
        if(current.handTime==now)return;
        var last=current.lastGrip;
        double dt=(now-current.handTime)*.001;
        if(current.handTime>0 && dt>0 && dt<.2){
            var v=(MassCenter(target)-MassCenter(last))/dt;
            var w=(Vector3D.Cross(last.Right,target.Right)+Vector3D.Cross(last.Up,target.Up)
                +Vector3D.Cross(last.Out,target.Out))*(.5/dt);
            double alpha=1-Math.Exp(-dt*38);
            if(v.Length()<250)current.handVelocity+=(v-current.handVelocity)*alpha;
            current.handSpin+=(w/Math.Max(1,w.Length()/12)-current.handSpin)*alpha;
        }else current.handSpin=current.handVelocity=default;
        current.lastGrip=target;current.handTime=now;
    }

    private void AdvanceHead(Port port,Vector3D motion,double dt)
    {
        var f=nozzle;
        double rate=current.spin.Length();
        if(rate>1e-6){
            var axis=current.spin/rate;
            double c=Math.Cos(rate*dt),s=Math.Sin(rate*dt);
            Vector3D Turn(Vector3D v)=>v*c+Vector3D.Cross(axis,v)*s+axis*(Vector3D.Dot(axis,v)*(1-c));
            f=f.Along(Turn(f.Up),Turn(f.Out));
        }
        motion+=(f.Up-nozzle.Up)*HeadBias;
        // Low speed contacts need all supporting points at once. The server
        // manifold handles them without freezing rotation at the first hit.
        // A rolling tail has opposed translation and rotation. Adding
        // their magnitudes can repeatedly stop the entire pose at a
        // zero-time impact even while the flange has room to pivot.
        if(Math.Max(motion.Length(),rate*dt*.25)>.019 && PhysicsField?.GetValue(port.Socket) is IPhysics physics){
            // Continuous sweep for fast releases between server overlap queries.
            var lip=f.Origin-f.Up*.172;
            var radial=motion-f.Up*Vector3D.Dot(motion,f.Up);
            if(radial.Length()>.00001)radial/=radial.Length();
            double fraction=1;
            Vector3D point=default,normal=default;
            void Cast(Vector3D center,float radius){
                var old=nozzle;
                var delta=center-old.Origin;
                var from=old.Origin+old.Up*Vector3D.Dot(delta,f.Up)+old.Right*Vector3D.Dot(delta,f.Right)+old.Out*Vector3D.Dot(delta,f.Out);
                var travel=center+motion-from;
                if(travel.Length()<.000001)return;
                using var ball=physics.AllocateCollider(new SphereColliderArgs(radius));
                using var args=new ColliderCastArgs(new WorldTransform(from,Quaternion.Identity),(Vector3)travel,ball){EntityFilter=new EntityLayerFilter()};
                using Buffer<SweepQueryHit,Inline16<SweepQueryHit>> hits=new();
                physics.CastCollider(hits,in args,CollisionPreset.Default);
                for(int i=0;i<hits.Count;i++){
                    var hit=hits[i];var n=(Vector3D)hit.Normal;
                    if(hit.Body==localBody?.DEntity || hit.Fraction>=fraction || Vector3D.Dot(travel,n)>=0)continue;
                    fraction=Math.Max(0,hit.Fraction);
                    point=from+travel*fraction-n*radius;normal=n;
                }
            }
            Cast(lip+radial*.162,.026f);
            Cast(f.Origin-f.Up*.208+radial*.084,.026f);
            Cast(f.Origin+f.Up*.055,.116f);
            Cast(f.Origin+f.Up*(Frame.HoseSize*Frame.Tail),.084f);
            Cast(f.Origin+f.Right*.174,.031f);
            if(fraction<1){
                f=Frame.Blend(nozzle,f,fraction);
                motion*=fraction;
                Impact(point-motion,Local(normal),default,0);
                current.spin*=Math.Exp(-dt*4);
            }
        }
        // Keep the strain relief outside the routing probe. Otherwise the
        // route rejects a valid floor contact before the rigid body can roll.
        if(PhysicsField?.GetValue(port.Socket) is IPhysics scene){
            // The first bellows also support the head. Project a minimum
            // radius tangent onto the local floor before the route loses
            // room to turn. A tail-first landing then pitches the rim down.
            var gravity=GravityAt(MassCenter(nozzle));
            if(gravity.Length()>.001){
                var down=gravity/gravity.Length();
                double pitch=Vector3D.Dot(f.Up,down);
                if(pitch>.04){
                    double run=.14*pitch/(1+Math.Sqrt(Math.Max(0,1-pitch*pitch)));
                    var support=f.Point(0,Frame.Tail,0)+f.Up*run+motion;
                    using var boot=scene.AllocateCollider(new SphereColliderArgs(.087f));
                    using var query=new ColliderQueryArgs(new WorldTransform(support,Quaternion.Identity),boot,.002f){EntityFilter=new EntityLayerFilter()};
                    using Buffer<NearestQueryHit,Inline16<NearestQueryHit>> contacts=new();
                    scene.QueryCollider(contacts,in query,CollisionPreset.Default);
                    for(int i=0;i<contacts.Count;i++){
                        var hit=contacts[i];
                        if(hit.Body==localBody?.DEntity)continue;
                        var n=(Vector3D)hit.SeparatingNormal;
                        if(Vector3D.Dot(n,down)>-.65)continue;
                        Impact(support-n*.087,Local(n),default,0);
                        motion+=n*Math.Clamp(-hit.SeparatingDistance,0,.03);
                        break;
                    }
                }
            }
            var tail=nozzle.Point(0,Frame.Tail,0);
            var travel=f.Point(0,Frame.Tail,0)+motion-tail;
            if(travel.Length()>.000001){
                using var relief=scene.AllocateCollider(new SphereColliderArgs(.087f));
                using var cast=new ColliderCastArgs(new WorldTransform(tail,Quaternion.Identity),(Vector3)travel,relief){EntityFilter=new EntityLayerFilter()};
                using Buffer<SweepQueryHit,Inline16<SweepQueryHit>> hits=new();
                scene.CastCollider(hits,in cast,CollisionPreset.Default);
                for(int i=0;i<hits.Count;i++){
                    var hit=hits[i];
                    if(hit.Body==localBody?.DEntity)continue;
                    var n=(Vector3D)hit.Normal;
                    double into=-Vector3D.Dot(n,f.Point(0,Frame.Tail,0)+motion-tail);
                    if(into<=0)continue;
                    Impact(tail-n*.087,Local(n),default,0);
                    motion+=n*(into*(1-Math.Clamp(hit.Fraction,0,1))+.0002);
                }
            }
        }
        nozzle=f with {Origin=f.Origin+motion};
    }

    private bool PivotClear(IPhysics physics,Frame from,Frame to)
    {
        var before=from.Origin-from.Up*.165;
        var after=to.Origin-to.Up*.165;
        using var bead=physics.AllocateCollider(new SphereColliderArgs(.044f));
        for(int i=0;i<12;i++){
            double a=i*Math.PI/6;
            var p=before+(from.Out*Math.Cos(a)+from.Right*Math.Sin(a))*.144;
            var q=after+(to.Out*Math.Cos(a)+to.Right*Math.Sin(a))*.144;
            if(SweepSphere(physics,bead,p,q-p)<1)return false;
        }
        return Sweep(physics,from.Origin,to.Origin-from.Origin,.111)>=1;
    }

    private V Impact(Vector3D point,V normal,V surface,float ratio)
    {
        var v=Local(current.velocity);var w=Local(current.spin);
        var push=Contact.Resolve(ref v,ref w,Local(nozzle.Up),Contact.Limit(Local(point-MassCenter(nozzle)),.37f),
            normal,surface,38,100,.22f,.48f,ratio);
        current.velocity=World(v);current.spin=World(Contact.Limit(w,35));
        return push;
    }

    // Only the simulation scene owns impulses. Query it even when the hose
    // is completely still, so a moving body can initiate the collision.
    private void Bump(Session world)
    {
        if(hose.Phase is HosePhase.Stowed or HosePhase.Retracting)return;
        if(contactWorld==null && Ports(world).FirstOrDefault(p=>p.Reel) is {} port)
            contactWorld=PhysicsField?.GetValue(port.Socket) as IPhysics;
        if(contactWorld is not {} physics)return;
        var cable=current.cable;
        bool supported=false,wake=false,rimSupported=false;
        var gravity=hose.Phase==HosePhase.Dropped?GravityAt(MassCenter(nozzle)):default;
        void Probe(IPhysicsCollider shape,Vector3D center,int link=-1,bool rim=false){
            using var args=new ColliderQueryArgs(new WorldTransform(center,Quaternion.Identity),shape,link<0?.009f:.003f){EntityFilter=new EntityLayerFilter()};
            using Buffer<NearestQueryHit,Inline16<NearestQueryHit>> hits=new();
            physics.QueryCollider(hits,in args,CollisionPreset.Default);
            for(int j=0;j<hits.Count;j++){
                var h=hits[j];
                var body=new DEntityContext(world.Scene,h.Body);
                if(!body.TryGet<InstanceBind<Entity>>(out var bind) || bind.Instance is not {} entity)continue;
                bool player=entity.TryGet<CharacterComponent>()!=null;
                if(player && (hose.Phase is HosePhase.Backpack or HosePhase.Carrying || Environment.TickCount64-motionTime<180))continue;
                var n=Local((Vector3D)h.SeparatingNormal);
                if(n.LengthSquared()<.5f)continue;
                n=V.Normalize(n);
                float kg=link<0?5:.25f,ratio=0;
                V surface=default;
                if(body.TryGet<RigidBodyData>(out var rb)){
                    surface=Local((Vector3D)rb.LinearVelocity);
                    if(body.TryGet<RigidBodyMassProperties>(out var mass)){
                        surface=Local((Vector3D)rb.GetLinearVelocityAtPoint(mass,body.GetWorldTransform(),h.Position));
                        if(!player && mass.InvMass>0 && entity.TryGet<RigidBodyComponent>()?.CurrentMotionType==BodyArgs.Motion.Dynamic)
                            ratio=kg*mass.InvMass;
                    }
                }
                if(player && surface.LengthSquared()<.0001f)surface=Local(playerVelocity);
                float depth=(float)Math.Max(0,-h.SeparatingDistance);
                V push;
                if(link<0){
                    push=Impact(h.Position,n,surface,ratio);
                    bool floor=surface.LengthSquared()<.0001f && !player && gravity.Length()>.001 &&
                        Vector3D.Dot(gravity,World(n))<-.93*gravity.Length();
                    supported|=floor;
                    rimSupported|=floor && rim && h.SeparatingDistance<=.005;
                    wake|=player || surface.LengthSquared()>.0001f || depth>.008;
                    var normal=World(n);
                    double residual=Math.Min(.035,depth)-Vector3D.Dot(current.separation,normal);
                    if(residual>0)current.separation+=normal*residual;
                }else{
                    if(player || surface.LengthSquared()>.01f)current.lastBump=Environment.TickCount64;
                    push=cable.Hit(link,Local(h.Position-start),n,surface,depth,ratio);
                    if(link>=cable.Count-3 && hose.Phase==HosePhase.Dropped){
                        // Share the impulse at the strain relief without multiplying it.
                        if(push.LengthSquared()>.04f)current.quiet=0;
                        var share=push*.4f;
                        cable.Share(link,share);
                        current.velocity+=World(share)*(.25/5);
                        current.spin+=Vector3D.Cross(end-MassCenter(nozzle),World(share))*(38*.25/5);
                    }
                }
#if HOSE_SMOKE
                if(shot.StartsWith("floatbump") && push.Length()>.1 && surface.Length()>.1)
                    Log($"Grid impact link={link} ratio={ratio:F4} v={surface.Length():F2} push={push.Length():F2}");
#endif
                if(ratio>0 && push.LengthSquared()>.00001f)
                    RigidBodyDataFunctions.TryApplyImpulse((Vector3)World(-push*kg),h.Position,entity);
            }
        }
        using var sphere=physics.AllocateCollider(new SphereColliderArgs(.077f));
        if(hose.Phase==HosePhase.Dropped){
            using var barrel=physics.AllocateCollider(new SphereColliderArgs(.108f));
            using var bead=physics.AllocateCollider(new SphereColliderArgs(.044f));
            Probe(barrel,nozzle.Origin+nozzle.Up*.055);
            Probe(barrel,nozzle.Origin-nozzle.Up*.072);
            Probe(sphere,end);
            Probe(bead,nozzle.Origin+nozzle.Right*.165);
            Probe(sphere,nozzle.Origin-nozzle.Up*.157,rim:true);
            for(int i=0;i<12;i++){
                double a=i*Math.PI/6;
                Probe(bead,nozzle.Origin-nozzle.Up*.165+(nozzle.Out*Math.Cos(a)+nozzle.Right*Math.Sin(a))*.144,rim:true);
            }
            if(supported){
                // Rolling resistance, only in contact. Leave free flight undamped.
                current.spin*=.96;
            }
            // Static friction without a tiny rolling drift from discrete
            // contacts. Keep testing support while asleep so a moving deck,
            // a new gravity field or a passing body can wake the coupling.
            if(rimSupported && !wake && current.velocity.Length()<.19 && current.spin.Length()<1.25){
                if(current.quiet<12 && ++current.quiet==12)current.restingGravity=gravity;
                if(current.quiet>=12)current.velocity=current.spin=current.separation=default;
            }else current.quiet=0;
        }
        int stride=1+cable.Count/96;
        current.group=(current.group+1)%stride;
        for(int i=1;i<cable.Count-1;i++){
            var center=start+World(cable.Center(i));
            bool close=(center-camera.Position).Length()<5;
            if(i%stride==current.group || close){
                Probe(sphere,center,i);
                // Cover the narrow gap between adjacent centre probes
                // where a corner can catch the outer bellows.
                if(close)Probe(sphere,start+World(cable.Joint(i)),i);
            }
        }
    }

    private void UpdateCable()
    {
        long now=Environment.TickCount64;
        var c=current.cable;
        float dt=(now-current.cableTime)*.001f;
        if(hose.Phase==HosePhase.Retracting || hose.Phase==HosePhase.Carrying && now-transitionStart<260){
            current.restingLine.Wake();c.Reset();current.eased.Clear();current.cableTime=0;return;
        }
        if(dt<=0)return;
        c.Fit(current.route,Local(start-current.cableOrigin),dt);
        current.cableOrigin=start;current.cableTime=now;
        dt=Math.Min(.05f,dt);
        int steps=(int)Math.Ceiling(dt*120);
        for(int j=0;j<steps;j++)c.Step(dt/steps);
        float freedom=(float)hose.Freedom(hose.Length-current.route.Length);
        bool ease=hose.Phase is HosePhase.Carrying or HosePhase.Dropped;
        if(!ease)current.eased.Clear();
        bool still=now-current.lastBump>850 && (current.Locked ||
            hose.Phase==HosePhase.Dropped && current.eased.Length>0 && now-current.motionTime>1000 &&
            (current.quiet>=12 || current.velocity.Length()<.025 && current.spin.Length()<.12));
        if(current.restingLine.Hold(current.route,now,still))return;
        if((ease || c.Peak>.0004f) &&
            source is {} reelPort && PhysicsField?.GetValue(reelPort.Socket) is IPhysics sim){
            using var shell=sim.AllocateCollider(new SphereColliderArgs(.078f));
            var axis=Local(current.face.Out);
            float inset=(float)Vector3D.Dot(current.face.Origin-start,current.face.Out);
            float Cast(V p,V q)=>Route.InsideGuide(p,q,axis,inset,.078f)?1:
                SweepSphere(sim,shell,start+World(p),World(q-p));
            c.DrawPath(current.route,hose.Length,Cast,freedom);
            if(ease){
                var g=Local(GravityAt(end));
                var up=g.LengthSquared()>.01f?-V.Normalize(g):Local(current.face.Up);
                current.eased.Ease(c.Shape.Length>0?c.Shape:current.route,dt,hose.Length,Cast,up,hose.Phase==HosePhase.Carrying);
                if(hose.Phase==HosePhase.Dropped)current.eased.RelaxDrop(Cast,Local(nozzle.Up));
            }
        }else c.DrawPath(current.route,hose.Length,freedom:freedom);
    }
}

