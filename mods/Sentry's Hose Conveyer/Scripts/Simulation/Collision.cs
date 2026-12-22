using V=System.Numerics.Vector3;
using Keen.VRage.Core;
using Keen.VRage.Core.Game.Data;
using Keen.VRage.Core.Game.GameSystems.Queries;
using Keen.VRage.Physics;
using Keen.VRage.Physics.Colliders;
using Keen.VRage.Physics.Queries;
using Keen.VRage.Library.Mathematics;
using Keen.VRage.Library.Memory;

namespace SentryHose;
public sealed partial class HoseSystem
{
    private static Vector3D World(V v)=>new(v.X,v.Y,v.Z);
    private Keen.Game2.Simulation.WorldObjects.Characters.CharacterComponent? localBody;
    private float SweepSphere(IPhysics physics,IPhysicsCollider ball,Vector3D from,Vector3D delta)
    {
        if(delta.Length() < 0.0001)return 1;
        using var args=new ColliderCastArgs(new WorldTransform(from,Quaternion.Identity),(Vector3)delta,ball)
            {EntityFilter=new EntityLayerFilter()};
        using Buffer<SweepQueryHit,Inline1<SweepQueryHit>> hits=new();
        physics.CastCollider(hits,in args,CollisionPreset.Closest);
        if(hits.Count==0)return 1;
        if(hits[0].Body!=localBody?.DEntity)return Math.Clamp((float)hits[0].Fraction,0,1);
        return WorldHit(physics,in args,out _);
    }

    // Collider casts can still return the character in IgnoredEntities.
    // Keep every other body, including a wall behind the character collider.
    private float WorldHit(IPhysics physics,in ColliderCastArgs args,out Vector3D correction)
    {
        using Buffer<SweepQueryHit,Inline16<SweepQueryHit>> hits=new();
        physics.CastCollider(hits,in args,CollisionPreset.Default);
        correction=default;
        double fraction=1;
        for(int i=0;i<hits.Count;i++)
        {
            var hit=hits[i];
            if(hit.Body==localBody?.DEntity || hit.Fraction>=fraction)continue;
            fraction=hit.Fraction;
            if(fraction<=0)correction=(Vector3D)hit.Normal*(.012-fraction);
        }
        return (float)Math.Max(0,fraction);
    }

    private Frame GuardHand(IPhysics physics,Vector3D eye,Frame desired)
    {
        // Sweep the strain relief as well as the handle. If the eye is
        // already inside that reserve, keep the smaller rigid grip guard.
        bool heavy=source?.Heavy==true;
        var reach=desired.Origin-eye;
        using var sleeve=physics.AllocateCollider(new SphereColliderArgs((float)(heavy?.73:desired.Size*(Frame.Tail+.15)+.14)));
        using var full=new ColliderCastArgs(new WorldTransform(eye,Quaternion.Identity),(Vector3)reach,sleeve)
            {EntityFilter=new EntityLayerFilter()};
        var room=WorldHit(physics,in full,out _);
        if(room>=1)return desired;
        // The large sphere also covers empty space beside the boot.
        // On a near miss, sweep the rigid housing and test the actual
        // direction of the outgoing sleeve before shortening the reach.
        if(room>0 && reach.Length() > 0.0001){
            double reserve=Math.Max(0,room-.012/reach.Length());
            // Only recover room lost in the near-camera zone. Keep the
            // wider clearance for sweeping around the far side of a block.
            const double nearReach=.62;
            if(reserve>=nearReach)return desired with {Origin=eye+reach*reserve};
            double grip=Math.Min(nearReach,Sweep(physics,eye,reach,heavy?.70:desired.Size*.204+.012));
            var boot=desired.Up*(desired.Size*(Frame.Tail+.15));
            if(grip>reserve){
                bool Clear(double t)=>Sweep(physics,eye+reach*t,boot,heavy?.16:.084)>=1;
                if(Clear(grip))return desired with {Origin=eye+reach*grip};
                for(int step=0;step<5;step++){
                    double mid=(reserve+grip)*.5;
                    if(Clear(mid))reserve=mid;else grip=mid;
                }
            }
            return desired with {Origin=eye+reach*reserve};
        }
        using var shape=physics.AllocateCollider(new SphereColliderArgs((float)(heavy?.70:desired.Size*.204+.012)));
        for(int attempt=0;attempt<3;attempt++)
        {
            var offset=desired.Origin-eye;
            if(offset.Length() < 0.0001)break;
            using var args=new ColliderCastArgs(new WorldTransform(eye,Quaternion.Identity),(Vector3)offset,shape)
                {EntityFilter=new EntityLayerFilter()};
            var f=WorldHit(physics,in args,out var correction);
            if(f>=1)return desired;
            if(f>0)return desired with {Origin=eye+offset*Math.Max(0,f-.012/offset.Length())};
            // At point-blank range even the initial envelope can overlap.
            eye+=correction;
        }
        return desired with {Origin=eye};
    }

    private readonly Route carryGuide=new();
    private readonly SweepCache sweeps=new();

    // A convex empty sphere contains the entire swept tube if both endpoints
    // are inside its eroded radius. Never share results across scene passes.
    private readonly Dictionary<V,bool> emptyCells=new(128);
    private bool OpenSpan(IPhysics scene,IPhysicsCollider cell,Vector3D origin,V a,V b)
    {
        var mid=(a+b)*.125f;
        var center=new V(MathF.Round(mid.X),MathF.Round(mid.Y),MathF.Round(mid.Z))*4;
        if(V.DistanceSquared(a,center)>16 || V.DistanceSquared(b,center)>16)return false;
        if(emptyCells.TryGetValue(center,out var free))return free;
        using var args=new ColliderQueryArgs(new WorldTransform(origin+World(center),Quaternion.Identity),cell,.002f)
            {EntityFilter=new EntityLayerFilter()};
        using Buffer<NearestQueryHit,Inline1<NearestQueryHit>> hits=new();
        scene.QueryCollider(hits,in args,CollisionPreset.Default);
        return emptyCells[center]=hits.Count==0;
    }
    private readonly Line preview=new();
    private static Frame Seat(Port port,Frame socket,double seat) =>
        new(socket.Origin+socket.Out*(Frame.HoseSize*.119+.125*(1-seat)-(port.Face!=null?.004:socket.Size>1?.01914036:.022)),
            socket.Right,socket.Out,-socket.Up,Frame.HoseSize);

    // Check the seated position before either inventory graph is changed.
    // The preview has its own contact pins and never moves the player's grip.
    private bool CanSeat(Port reelPort,Port receiver,bool force=false)
    {
        return CanRouteTo(reelPort,Seat(receiver,Frame.Socket(receiver),1),force);
    }

    private bool CanRouteTo(Port reelPort,Frame target,bool force,bool backpack=false)
    {
        var face=Frame.Socket(reelPort);
        preview.lastOrigin=current.lastOrigin;
        preview.shoulder=default;
        preview.start=face.Outlet;
        preview.nozzle=target;
        preview.end=preview.nozzle.Point(0,Frame.Tail,0);
        preview.hose.Select(hose.Length);
        if(force)preview.nextProbe=0;
        RouteHose(reelPort,face,preview,backpack);
        return preview.obstructed==0 && preview.route.Length>0 && hose.InReach(preview.route.Length);
    }

    private void RouteHose(Port port,Frame face,Line? probe=null,bool backpack=false)
    {
        var current=probe??this.current;
        var start=current.start;
        var hose=current.hose;
        ref var nozzle=ref current.nozzle;
        ref var end=ref current.end;
        var path=current.route;
        path.HeavyHead=carryGuide.HeavyHead=current.eased.HeavyHead=face.Heavy;
        var now=Environment.TickCount64;
        float size=(float)Frame.HoseSize;
        var startPoint=start;
        V a=HoseView.Local(face.Out*(Math.Max(.14,Vector3D.Dot(face.Origin-startPoint,face.Out)+(face.Heavy?.17:.09))));
        V tip=HoseView.Local(end-start);
        bool worn=backpack || hose.Phase==HosePhase.Backpack &&
            (!current.backpackTransition || now-current.transitionStart>=ShoulderExtraMs+258);
        V b=tip+HoseView.Local(nozzle.Up*(worn?.30:size*(face.Heavy?.103:.062)));
        V movement=HoseView.Local(current.lastOrigin-start);
        if(!current.shoulder.Turning && now<current.nextProbe && movement.LengthSquared()<1e-8f && path.Path.Count>0 &&
            V.DistanceSquared(tip,path.Path[^1])<1e-8f && V.DistanceSquared(a,current.lead)<1e-8f && V.DistanceSquared(b,current.tail)<1e-8f)return;
        current.lastOrigin=start;
        current.lead=a;
        current.tail=b;
        current.nextProbe=now+((camera.Position-start).Length()>24?230:65);
        var physics=PhysicsField?.GetValue(port.Socket) as IPhysics;
        float radius=(face.Heavy?.108f:.057f)*size;
        using var sphere=physics?.AllocateCollider(new SphereColliderArgs(radius));
        // The socket collider includes the empty guide. Only exempt
        // travel along its axis, inside the recessed part of the bore.
        var bore=HoseView.Local(face.Out);
        float inset=(float)Vector3D.Dot(face.Origin-startPoint,face.Out);
        sweeps.Begin();
        using var cell=tip.LengthSquared()>256?physics?.AllocateCollider(new SphereColliderArgs(4.2f)):null;
        emptyCells.Clear();
        Route.Cast query=Query;
        float Cast(V p,V q)=>sweeps.Cast(p,q,query);
        float Query(V p,V q){
            if(sphere==null)return 1;
            if(Route.InsideGuide(p,q,bore,inset,radius))return 1;
            if(cell!=null && OpenSpan(physics!,cell,startPoint,p,q))return 1;
            return SweepSphere(physics!,sphere,startPoint+World(p),World(q-p));
        }
        bool guiding=hose.Phase==HosePhase.Retracting ||
            hose.Phase==HosePhase.Carrying && current.fromCradle && now-transitionStart<260;
        if(guiding && tip.Length() < 0.75f){
            var axis=HoseView.Local(face.Out);
            var extension=V.Dot(axis,tip);
            var free=tip-axis*extension;
            if(extension>0 && free.Length() < 0.38f && (extension<a.Length() || Cast(a,tip)>=1)){
                path.Guide(axis,tip,HoseView.Local(nozzle.Up));
                current.obstructed=0;
                return;
            }
        }
        float tailRoom=Cast(tip,b);
        if(tailRoom<1)b=V.Lerp(tip,b,Math.Max(0,tailRoom-.03f));
        var headGravity=GravityAt(nozzle.Origin);
        var down=headGravity/Math.Max(.001,headGravity.Length());
        V Gravity(V p)=>HoseView.Local(GravityAt(startPoint+World(p)));
        float sag=(float)hose.Sag(tip.Length());
        float fall=hose.Phase==HosePhase.Dropped?.5f*MathF.Pow(Math.Clamp((now-current.motionTime)*.001f,0,2),2):0;
        var bow=HoseView.Local(-face.Up);
        if(Math.Abs(V.Dot(tip,bow)) > 0.96f*tip.Length())bow=HoseView.Local(face.Right);
        // A swivelling outlet does not spin the entire suspended span.
        // Transport its transverse direction with the chord in zero gravity.
        if(probe==null && headGravity.Length() < 0.01 && tip.LengthSquared()>1 &&
            hose.Phase is HosePhase.Dropped or HosePhase.Connected){
            var axis=V.Normalize(tip);
            var heldBow=current.freeBow-axis*V.Dot(axis,current.freeBow);
            if(heldBow.LengthSquared() > 0.01f)bow=V.Normalize(heldBow);
            current.freeBow=bow;
        }else current.freeBow=default;
        if(hose.Phase==HosePhase.Retracting)sag*=.25f;
        bool freeHead=hose.Phase==HosePhase.Backpack || probe!=null || current.Locked || !guiding && (hose.Phase==HosePhase.Dropped || hose.Phase==HosePhase.Carrying && now-transitionStart>455);
        bool ClearHead()=>!freeHead || path.ClearsHead(tip,HoseView.Local(current.nozzle.Up));
        // Keep supported spans in place between full contact searches.
        // Never reuse across a moving outlet, an impulse or a failed sweep.
        if(probe==null && hose.Phase==HosePhase.Dropped && now<current.nextDrape &&
            movement.LengthSquared()<1e-8f && now-current.lastBump>65 && current.obstructed==0 &&
            path.MoveTail(current.lastClear,tip,HoseView.Local(nozzle.Up),Cast,hose.Length))return;
        // Open falls need fewer full searches once the last contact is
        // far above the tip. Intermediate ticks still sweep the moving end.
        current.nextDrape=hose.Phase==HosePhase.Dropped ? now+(tip.Length()>16?100:50) : 0;
        bool dropped=probe==null && hose.Phase==HosePhase.Dropped;
        bool clear=dropped && movement.LengthSquared()<1e-8f &&
            path.TryWrap(a,b,tip,HoseView.Local(down),radius,hose.Length,sag,Cast,Gravity,bow,hose,fall) && ClearHead();
        if(!clear)clear=path.Solve(a,b,tip,HoseView.Local(down),movement,radius,hose.Length,sag,Cast,Gravity,bow:bow,reel:hose,fall:fall) && ClearHead();
        path.RememberWrap(dropped && clear && path.Length<=hose.Length);

        if(hose.Phase==HosePhase.Carrying && !guiding && !current.backpackTransition && localBody!=null)
        {
            var suit=Frame.At(localBody.Entity.Data.GetWorldTransform(),1);
            var torso=HoseView.Local(suit.Origin+suit.Up*(localBody.EyeHeight-.4)-start);
            if(V.Dot(torso-a,HoseView.Local(suit.Out)) > 0.55f &&
               (!clear || path.PassesNear(torso,.53f)))
            {
                var guide=torso+HoseView.Local(-suit.Right*.62-suit.Out*.38);
                if(Cast(b,tip)>=1 && carryGuide.SolveBoot(a,guide,b,tip,radius,hose.Length,Cast,sag,Gravity,bow,hose,0)
                    && carryGuide.ClearsHead(tip,HoseView.Local(nozzle.Up)))
                {
                    path.Prefix(carryGuide.Path,float.MaxValue);
                    clear=true;
                }
            }
        }
        if(worn && localBody!=null)
        {
            var tail=HoseView.Local(nozzle.Up);
            var up=HoseView.Local(Frame.At(localBody.Entity.Data.GetWorldTransform(),1).Up);
            if(Math.Abs(V.Dot(tail,up)) > 0.98f)up=-HoseView.Local(nozzle.Out);
            current.packUp=up;
            bool direct=clear && path.ClearsWearer(tip,tail,up);
            bool alreadyWrapped=current.shoulder.Wrapped;
            var offset=current.shoulder.Update(a-tip,tail,up,(now-current.cableTime)*.001f,!direct);
            if(current.shoulder.Wrapped){
                bool Wrap(V v,float forward=.91f)=>path.AroundBackpack(a,tip,tail,v,radius,Cast,sag,Gravity,bow,hose,forward)
                    && path.ClearsWearer(tip,tail,up);
                // Adjust the approach on this shoulder first. Once seated
                // the other side is reachable only by going around the suit.
                clear=Wrap(offset) || Wrap(offset*1.12f,1.14f) || Wrap(offset*.91f,.72f);
                if(!clear && !alreadyWrapped && !current.shoulder.Turning && Wrap(-offset)){
                    current.shoulder.OtherSide();
                    clear=true;
                }
                if(!clear && direct)
                    clear=path.Solve(a,b,tip,HoseView.Local(down),movement,radius,hose.Length,sag,Cast,Gravity,bow:bow,reel:hose)
                        && ClearHead() && path.ClearsWearer(tip,tail,up);
            }
        }
        else {current.packUp=default;current.shoulder=default;}
        // Before trying other relief angles, see if the supported route
        // can simply follow the new terminal pose.
        if(!clear && dropped && face.Heavy && movement.LengthSquared()<1e-8f && current.lastClear.Count>2)
            clear=path.MoveTail(current.lastClear,tip,HoseView.Local(nozzle.Up),Cast,hose.Length);
        if(!clear && hose.Phase==HosePhase.Dropped)
        {
            // Use a short tangent above the ground, leaving room for the first
            // two bellows to turn away from the contact plane.
            var axis=HoseView.Local(nozzle.Up);
            var lift=HoseView.Local(down);
            // A supported bellows follows an arc down onto the contact
            // plane. Let the inlet tangent turn through that arc rather
            // than flattening the ferrule against the deck.
            float pitch=Math.Clamp(V.Dot(axis,lift),0,1);
            var flat=axis-lift*pitch;
            if(pitch > 0.04f && flat.LengthSquared() > 0.001f){
                flat=V.Normalize(flat);
                float turn=.14f*pitch/(1+MathF.Sqrt(1-pitch*pitch));
                var knee=tip+axis*turn;
                var foot=knee+flat*.21f;
                if(Cast(tip,knee)>=1 && Cast(knee,foot)>=1 && Cast(a,foot)>=1){
                    path.Clear();
                    clear=path.SolveBoot(a,foot,knee,tip,radius,hose.Length,Cast,sag,Gravity,bow,hose,fall) && ClearHead();
                }
            }
            // When the disc tips on impact, most relief candidates intersect
            // it. Validate the bend first, then load the winning route once.
            foreach(float scale in new[]{1.55f,1.12f,.8f}){
                if(clear)break;
                var lead=axis-lift*Math.Max(0,V.Dot(axis,lift));
                if(lead.LengthSquared() < 0.01f)break;
                var relief=tip+V.Normalize(lead)*(radius*scale);
                if(Cast(tip,relief)<1)continue;
                path.Clear();
                if(!path.Solve(a,relief,tip,default,default,radius,hose.Length,face.Heavy?0:sag,
                    Cast,Gravity,bow:bow,reel:hose,fall:fall) || !ClearHead())continue;
                if(face.Heavy)path.Settle(fall,hose.Length,Cast,Gravity,hose);
                if(ClearHead()){clear=true;break;}
            }
        }
        // A hanging span must not arrest the rotation of the coupling
        // when the loaded curve would brush its own barrel.
        if(!clear && hose.Phase==HosePhase.Dropped && tailRoom > 0.1f){
            clear=path.Solve(a,b,tip,HoseView.Local(down),movement,radius,hose.Length,0,Cast) && ClearHead();
            if(clear)path.Settle(fall,hose.Length,Cast,Gravity,hose);
        }
        if(!clear && hose.Phase==HosePhase.Dropped && current.lastClear.Count>2)
        {
            // lastClear already carries the gravity load. Applying the full
            // accumulated drop again each tick feeds a loop below the head.
            clear=path.MoveTail(current.lastClear,tip,HoseView.Local(nozzle.Up),Cast,hose.Length);
        }
        if(!clear && tip.Length() < 0.94f && tip.Length() > 0.001f){
            var axis=HoseView.Local(face.Out);
            var tail=HoseView.Local(nozzle.Up);
            float run=tip.Length();
            foreach(float scale in new[]{.38f,.26f,.16f}){
                var first=axis*(run*scale);
                var last=tip+tail*(run*scale);
                if(Cast(tip,last)<1 && V.Dot(axis,tip)>a.Length())continue;
                path.Clear();
                if(path.Solve(first,last,tip,default,default,radius,hose.Length,0,Cast) && ClearHead()){clear=true;break;}
            }
            if(!clear && (hose.Phase==HosePhase.Retracting ||
                hose.Phase==HosePhase.Carrying && current.fromCradle && now-transitionStart<185)
                && V.Dot(tip,axis)>0 && (tip-axis*V.Dot(tip,axis)).Length()<radius*1.35f
                && (V.Dot(tip,axis)<=a.Length() || Cast(a,tip)>=1)){
                path.Clear();
                clear=path.Solve(tip*.3f,tip*.7f,tip,default,default,radius,hose.Length,0,(_,_)=>1);
            }
        }
        // Find more clearance beyond the two fittings before giving up on a
        // rounded turn. Keep a collision-free straight tangent at both ends.
        if(!clear && tip.Length() > 0.2f && hose.Phase!=HosePhase.Retracting)
        {
            var axis=HoseView.Local(face.Out);
            var tail=HoseView.Local(nozzle.Up);
            foreach(float extra in new[]{radius*1.6f,radius*3.4f})
            {
                var extended=a+axis*extra;
                var relief=b+tail*extra;
                if(Cast(a,extended)<1 || Cast(b,relief)<1)continue;
                path.Clear();
                if(path.Solve(extended,relief,tip,HoseView.Local(down),default,radius,hose.Length,sag,Cast,Gravity,bow:bow,reel:hose,fall:fall) && ClearHead())
                {clear=true;break;}
            }
        }
        if(!clear && hose.Phase==HosePhase.Carrying && !current.fromCradle &&
            now-transitionStart<(current.unseating?460:175) && current.lastClear.Count>1){
            path.Clear();
            return;
        }
        if(!clear && hose.Phase==HosePhase.Carrying)
        {
            // The hand can approach a corner from either side. Pull back
            // along the swept reach and retry with a shorter strain relief.
            var reach=nozzle.Origin-camera.Position;
            var grip=nozzle;
            for(int i=0;i<8 && !clear;i++)
            {
                nozzle=grip with {Origin=grip.Origin-reach*((i/2)*.18)};
                // Let the wrist follow hose tension before backing the hand away.
                var toward=start+World(a)-nozzle.Origin;
                if(i%2==1 && toward.Length() > 0.24)
                    nozzle=nozzle.Along(toward,Vector3D.Cross(grip.Right,toward));
                end=nozzle.Point(0,Frame.Tail,0);
                tip=HoseView.Local(end-start);
                path.Clear();
                var relief=tip+HoseView.Local(nozzle.Up)*(radius*1.6f);
                clear=Cast(tip,relief)>=1 && path.Solve(a,relief,tip,default,default,radius,hose.Length,(float)hose.Sag(tip.Length()),Cast,Gravity,bow:bow,reel:hose,fall:fall) && ClearHead();
            }
            if(!clear)
            {
                nozzle=grip;
                end=nozzle.Point(0,Frame.Tail,0);
                current.obstructed=now;
                return;
            }
            current.obstructed=0;
            return;
        }
        if(clear && worn && current.packUp!=default)
            clear=path.ClearsWearer(tip,HoseView.Local(nozzle.Up),current.packUp);
        if(!clear)
        {
            if(current.obstructed==0)current.obstructed=now;
            if(probe==null && now-current.obstructed>450 && hose.Phase!=HosePhase.Retracting)
            {
                if(Auto(port)) StartRewind(); else Drop("Hose path blocked");
            }
        }
        else current.obstructed=0;
    }
}
