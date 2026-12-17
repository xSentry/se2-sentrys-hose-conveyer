using System.Numerics;
using SentryHose;

static void Require(bool condition, string rule)
{
    if (!condition) throw new InvalidOperationException(rule);
}

Require(Hose.SeatProgress(240)==0 && Hose.SeatProgress(388)==1, "axial seating interval");
Require(Hose.LockRotation(362)==0 && Hose.LockRotation(438)==-.26 &&
    Hose.LockRotation(Hose.LockCompleteMs)==-.52 && Hose.LockRotation(1000)==-.52, "clockwise coupling twist and hold");
foreach(int ms in new[]{0,240,362,395,438,514,900})
{
    double turn=Hose.LockRotation(ms);
    Require(Hose.UnlockRotation(turn,0)==0 && Hose.UnlockRotation(turn,57)>=0 &&
        Hose.UnlockRotation(turn,115)==-turn,"unlock reverses only the applied turn");
}
var hose = new Hose();
foreach (int length in new[] { 10, 20, 5, 25, 150 })
{
    hose.Select(length);
    Require(hose.Length == length, "length selection");
    Require(!hose.CanAttach(2,true,true,true), "grab first");
    hose.Grab();
    hose.Select(length == 5 ? 10 : 5);
    Require(!hose.Wear(length+1,true,true) && !hose.Wear(2,false,true) && !hose.Wear(2,true,false), "backpack needs reach, power and clearance");
    Require(hose.Wear(length,true,true), "clip to backpack");
    hose.Leave();
    Require(hose.Phase==HosePhase.Backpack && !hose.CanAttach(2,true,true,true), "wearing frees hands");
    hose.Unclip();
    Require(hose.Phase==HosePhase.Carrying, "unclip into hand");
    hose.Leave();
    Require(hose.Phase == HosePhase.Dropped && !hose.CanAttach(2,true,true,true), "drop");
    hose.Recover();
    Require(hose.Phase == HosePhase.Carrying, "pick up again");
    Require(hose.Length == length, "lock reel while held");
    Require(!hose.CanAttach(2,false,true,true), "wrong size");
    Require(!hose.CanAttach(2,true,false,true), "same grid");
    Require(!hose.CanAttach(2,true,true,false), "port in use");
    Require(!hose.InReach(double.NaN) && !hose.InReach(length+.001), "overextension");
    Require(hose.CanAttach(length,true,true,true), "full reach");
    hose.RequestLink();
    Require(hose.Phase == HosePhase.Connecting, "pending server");
    hose.ConfirmLink();
    Require(hose.Phase == HosePhase.Connected, "linked");
    hose.Release();
    hose.ConfirmLink();
    Require(hose.Phase == HosePhase.Releasing, "ignore stale confirmation");
    hose.Reset();
    for (int step=0; step<=100; step++)
    {
        double span = length*step/100.0;
        double arc = 0;
        for (int i=1; i<=100; i++)
        {
            double dy = hose.Sag(span)*(Hose.Bend(i/100.0)-Hose.Bend((i-1)/100.0));
            arc += Math.Sqrt(dy*dy + span*span/10000);
        }
        Require(arc <= length+1e-8 && arc >= span-1e-8, "arc length");
    }
    hose.Grab();
    hose.Retract();
    Require(!hose.CanAttach(1,true,true,true), "cannot attach while rewinding");
    Require(Hose.Rewind(-1)==0 && Hose.Rewind(.5)==.5 && Hose.Rewind(2)==1, "rewind curve");
    hose.Reset();
}
foreach(int metres in new[]{25,150})
{
    var wearable=new Hose();
    wearable.Select(metres);
    wearable.Grab();
    var packRoute=new Route();
    var tip=Vector3.UnitZ*4;
    foreach(var field in new[]{Vector3.Zero,-Vector3.UnitY*9.81f})
    {
        Require(packRoute.AroundBackpack(Vector3.UnitZ*.4f,tip,Vector3.UnitZ,Vector3.UnitX,.081f,
            (_,_)=>1,.5f,_=>field,-Vector3.UnitY,wearable),"backpack reverse bend");
        var drawn=new Route();
        var movedTip=tip+new Vector3(.06f,.04f,.16f);
        Require(drawn.Follow(packRoute.Path,movedTip,0) && drawn.Path[^1]==movedTip &&
            drawn.Path[0]==Vector3.Zero && packRoute.Path[^1]==tip,"render tracks the backpack independently");
        Require(!packRoute.PassesNear(tip-Vector3.UnitZ*.72f,.41f),"clear the torso");
    }
    Require(wearable.Wear(packRoute.Length,true,true),"wear routed hose");
    wearable.Retract();
    wearable.Unclip();
    Require(wearable.Phase==HosePhase.Retracting,"rewind ends backpack access");
}
Console.WriteLine("Backpack reach, release and shoulder routing passed.");
var vertices = new Vector3[Tube.Capacity];
foreach (var direction in new[] { Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ })
{
    foreach (var gravity in new[] { -Vector3.UnitY, direction, Vector3.Zero })
    {
        var end = direction * 8;
        int segments = Tube.Build(hose, end, gravity, vertices);
        Require(segments > 0, "valid mesh");
        for (int ring = 0; ring <= segments; ring++)
        {
            var center = Vector3.Zero;
            for (int j = 0; j < Tube.Facets; j++)
                center += vertices[ring * Tube.Facets + j] / Tube.Facets;
            Require(float.IsFinite(center.Length()), "finite mesh");
            if (ring == 0) Require(center.Length() < .0001f, "first socket");
            if (ring == segments) Require((center-end).Length() < .0001f, "last socket");
        }
    }
}
Require(Tube.Build(hose, Vector3.Zero, Vector3.UnitY, vertices) == 0, "coincident sockets");
Console.WriteLine("Reel, attachment, release, curve and mesh checks passed.");
foreach(var length in new[]{5,10,20,25,150})
{
    hose.Select(length);
    for(int i=1;i<=200;i++)
    {
        float span=length*i/200f;
        int n=Tube.Build(hose,new Vector3(span,0,0),-Vector3.UnitY,vertices,1,.6f,.25f,new Vector3(1,5,0));
        float distance=0;
        var last=Vector3.Zero;
        for(int ring=0;ring<=n;ring++)
        {
            var c=Vector3.Zero;
            for(int j=0;j<Tube.Facets;j++)c+=vertices[ring*Tube.Facets+j]/Tube.Facets;
            distance+=(c-last).Length();
            last=c;
        }
        Require(Math.Abs(last.X-span)<.001f && distance<=length+.001f,"obstacle path length");
    }
}
Console.WriteLine("1000 deflected cable paths passed.");
var route=new Route();
foreach(float size in new[]{.5f,1.5f})
{
    float radius=.054f*size;
    float Box(Vector3 a,Vector3 b)
    {
        float lo=0,hi=1;
        var center=new Vector3(1.5f,0,.2f);
        var half=new Vector3(.35f,.48f,.42f)+new Vector3(radius);
        for(int i=0;i<3;i++)
        {
            float d=b[i]-a[i],s=a[i]-center[i];
            if(Math.Abs(d)<1e-6f){if(Math.Abs(s)>half[i])return 1;continue;}
            float p=(-half[i]-s)/d,q=(half[i]-s)/d;
            lo=Math.Max(lo,Math.Min(p,q));hi=Math.Min(hi,Math.Max(p,q));
            if(lo>hi)return 1;
        }
        return lo;
    }
    // A lateral pull is about to cross a low block. Raise only the
    // threatened part of the span and leave both fittings registered.
    var carried=new Route();
    var free=new Route();
    var beside=new Route();
    for(int i=0;i<=80;i++){
        float t=i/80f;
        var point=new Vector3(3*t,0,-t);
        carried.Add(point);free.Add(point);
        beside.Add(point+Vector3.UnitZ*(.07f*t));
    }
    carried.Ease(beside,1f/60,25,Box,Vector3.UnitY,true);
    free.Ease(beside,1f/60,25,Box,Vector3.UnitY);
    Require(carried.At(carried.Length*.5f).Y>.06f && free.At(free.Length*.5f).Y==0,"only anticipate a carried crossing");
    for(int tick=0;tick<45;tick++){
        Require(carried.Path[0]==Vector3.Zero && carried.Path[^1]==beside.Path[^1],"keep both collars seated");
        for(int j=1;j<carried.Path.Count;j++)Require(Box(carried.Path[j-1],carried.Path[j])==1,"clear moving span");
        carried.Ease(beside,1f/60,25,Box,Vector3.UnitY,true);
    }
    Require(carried.Path.Max(v=>v.Y)<.001f,"stop lifting when lateral travel stops");
    var lead=Vector3.UnitZ*.2f;
    for(int k=0;k<60;k++)
    {
        var tip=new Vector3(3,.1f*MathF.Sin(k*.05f),0);
        Require(route.Solve(lead,tip+lead,tip,-Vector3.UnitY,default,radius,5,.3f,Box),"blocked route");
        var fresh=new Route();
        Require(fresh.Solve(lead,tip+lead,tip,-Vector3.UnitY,default,radius,5,.3f,Box) &&
            fresh.Path.SequenceEqual(route.Path),"previous poses cannot influence a detour");
        Require(route.Contacts>0 && route.Length>3 && route.Length<5,"wrap and payout");
        for(int j=1;j<route.Path.Count;j++)Require(Box(route.Path[j-1],route.Path[j])==1,"swept width");
    }
    var clearTip=Vector3.UnitX*3;
    Require(route.Solve(lead,clearTip+lead,clearTip,-Vector3.UnitY,default,radius,5,.3f,(_,_)=>1)
        && route.Contacts==0,"removing obstacle releases contacts with stationary hand");
    Require(route.Solve(lead,lead+Vector3.UnitX,Vector3.UnitX,-Vector3.UnitY,default,radius,5,.08f,Box) && route.Contacts==0,"unwrap");
    route.Clear();
}
Console.WriteLine("120 moving wrap paths and both unwraps passed.");
foreach(float span in new[]{.8f,1.3f,3,48,248}){
    route.Clear();
    var tip=Vector3.UnitX*span;
    var lead=Vector3.UnitZ*.32f;
    Require(route.Solve(lead,tip+lead,tip,-Vector3.UnitY,default,.081f,250,.12f,(_,_)=>1),"bend solve");
    for(int j=2;j<route.Path.Count;j++){
        var a=Vector3.Normalize(route.Path[j-1]-route.Path[j-2]);
        var b=Vector3.Normalize(route.Path[j]-route.Path[j-1]);
        Require(Vector3.Dot(a,b)>=MathF.Cos(.113f),$"bend tangent jump span {span} i {j} dot {Vector3.Dot(a,b)} at {route.Path[j-1]}");
    }
}
Console.WriteLine("Continuous outlet and receiver bends verified at five spans.");

route.Clear();
Require(route.Solve(Vector3.UnitZ*.32f,-Vector3.UnitZ*3.25f,-Vector3.UnitZ*3,-Vector3.UnitY,default,.081f,50,0,(_,_)=>1),"reversed outlet");
for(int j=2;j<route.Path.Count;j++){
    var a=Vector3.Normalize(route.Path[j-1]-route.Path[j-2]);
    var b=Vector3.Normalize(route.Path[j]-route.Path[j-1]);
    Require(Vector3.Dot(a,b)>=MathF.Cos(.113f),"reversed socket crease");
}
Console.WriteLine("Reversed outlet and receiver curvature passed.");
var winding=new Route();
var previousTip=route.Path[^1];
for(int sample=128;sample>=0;sample--){
    float remaining=route.Length*sample/128;
    winding.Prefix(route.Path,remaining);
    Require(Math.Abs(winding.Length-remaining)<.0002f,"rewind length");
    Require(Vector3.Distance(winding.Path[^1],route.At(remaining))<.0002f,"rewind track");
    Require(Vector3.Distance(previousTip,winding.Path[^1])<=route.Length/128+.0002f,"rewind jump");
    previousTip=winding.Path[^1];
}
Console.WriteLine("129 continuous rewind samples passed.");
for(int i=0;i<=40;i++){
    var goal=new Vector3(i*.004f,0,.32f);
    winding.Guide(Vector3.UnitZ,goal,Vector3.Normalize(new Vector3(-i*.025f,0,-1)));
    Require(Vector3.Distance(winding.Path[^1],goal)<.0001f && winding.Length>=goal.Length()-.0001f,"guide gap");
}
route.Clear();
var wrist=Vector3.UnitX*.8f;
Require(route.Solve(Vector3.UnitZ*.32f,wrist+Vector3.UnitZ*(.081f*1.6f),wrist,default,default,.081f,50,0,(_,_)=>1),"short hand relief");
Require(Vector3.Dot(Vector3.Normalize(route.Path[^1]-route.Path[^2]),-Vector3.UnitZ)>.9999f,"grip alignment");
for(int j=2;j<route.Path.Count;j++){
    var a=Vector3.Normalize(route.Path[j-1]-route.Path[j-2]);
    var b=Vector3.Normalize(route.Path[j]-route.Path[j-1]);
    Require(Vector3.Dot(a,b)>=MathF.Cos(.113f),"grip crease");
}
Console.WriteLine("Short hand relief and coupling alignment passed.");

float previousArc=.51f;
for(int i=0;i<=128;i++){
    route.Cradle(Vector3.UnitZ,Vector3.UnitY,i/128d);
    Require(route.Length<previousArc,"take-up must not pay hose out");
    previousArc=route.Length;
    float angle=(.91f+.09f*i/128f)*MathF.PI*.5f;
    var tangent=Vector3.UnitZ*MathF.Cos(angle)-Vector3.UnitY*MathF.Sin(angle);
    Require(Vector3.Dot(tangent,Vector3.Normalize(route.Path[^1]-route.Path[^2]))>.999f,"roller tangency");
    Require(route.ClearsHead(route.Path[^1],-tangent),"roller clearance");
}
Require(Vector3.Distance(route.Path[^1]-Vector3.UnitY*.20562f,new(0,-.333f,.105f))<.0001f,"parked registration");
route.Prefix(new Vector3[]{new(-1,0,-.375f),new(1,0,-.375f),Vector3.UnitZ,default},10);
Require(!route.ClearsHead(default,Vector3.UnitZ),"flange crossing inside long span");
route.Prefix(new Vector3[]{-Vector3.UnitZ,default},10);
Require(!route.ClearsHead(default,Vector3.UnitZ),"backwards adapter");
Console.WriteLine("129 rewind poses, parked registration and head clearance passed.");

var roller=new Route();
roller.Cradle(Vector3.UnitZ,Vector3.UnitY,0);
var approachPath=new Vector3[]{default,new(0,0,.4f),new(.25f,-.2f,.94f)};
for(int i=0;i<=100;i++){
    float mix=i*.01f;
    route.Prefix(approachPath,10);
    route.Approach(roller,mix);
    Require(Vector3.Distance(route.Path[^1],Vector3.Lerp(approachPath[^1],roller.Path[^1],mix))<.0001f,"guide ferrule match");
    Require(route.Path[0]==Vector3.Zero && route.Length>.48f,"continuous approach");
}
Console.WriteLine("101 payout-to-guide blends passed.");

var offsets=new Vector3[201];
var earth=new Vector3(0,-9.80665f,0);
var chord=Vector3.UnitX*140;
Route.Deflections(Vector3.Zero,chord,_=>earth,offsets);
Require(Vector3.Distance(offsets[100],-Vector3.UnitY)<.0001f,"uniform gravity midspan");
Route.Deflections(Vector3.Zero,chord,_=>Vector3.Zero,offsets);
Require(offsets.All(v=>v==Vector3.Zero),"zero g has no preferred sag axis");
Route.Deflections(Vector3.Zero,chord,p=>p.X<70?earth:default,offsets);
Require(offsets[50].Y<offsets[150].Y && Math.Abs(offsets[100].Y+.5)<.0001,"only the loaded half contributes");
Route.Deflections(Vector3.Zero,chord,p=>p.X<70?earth:-earth,offsets);
Require(offsets[50].Y<-.2 && offsets[150].Y>.2 && Math.Abs(offsets[100].Y)<.0001,"opposed fields");
Route.Deflections(Vector3.Zero,chord,p=>p.X<50?earth:Vector3.UnitZ*4,offsets);
Require(offsets[35].Y<0 && offsets[140].Z>0 && offsets[200]==default,"changing gravity direction and fixed endpoint");
route.Clear();
Require(route.Solve(Vector3.UnitX*.4f,chord-Vector3.UnitX*.4f,chord,default,default,.081f,150,15,(_,_)=>1,p=>p.X<70?earth:-earth),"mixed field solve");
Require(route.Length>140 && route.Length<=150 && route.Path.Any(p=>p.Y>2) && route.Path.Any(p=>p.Y< -2),"local hanging spans with limited payout");
Console.WriteLine("Zero, uniform, partial, opposed and rotated fields passed.");

{
    Vector3 velocity=new(6,-3,0),spin=default;
    Contact.Resolve(ref velocity,ref spin,Vector3.UnitX,new(.18f,-.08f,0),Vector3.UnitY,default,38,100,.22f,.48f);
    Require(velocity.X>4 && velocity.Y> -3 && spin.Z>0,"glancing contact slides and spins");
    var surface=new Vector3(0,4,0);
    velocity=spin=default;
    var impulse=Contact.Resolve(ref velocity,ref spin,Vector3.UnitX,default,Vector3.UnitY,surface,38,100,0,0,1);
    Require(velocity.Y==2 && (surface-impulse).Y==2,"moving equal masses conserve linear momentum");
    var guide=new Route();
    guide.Prefix(new[]{Vector3.Zero,Vector3.UnitX*5},5);
    var chain=new Cable();
    const float h=1f/120;
    chain.Fit(guide,default,h);
    int middle=chain.Count/2;
    chain.Hit(middle,chain.Center(middle),Vector3.UnitY,surface,0);
    float far=0,near=0,first=0;
    for(int tick=0;tick<480;tick++){
        chain.Fit(guide,default,h);
        chain.Step(h);
        if(tick==5){
            var small=new Hose();small.Select(25);
            float Wave(float left){
                chain.DrawPath(guide,25,freedom:(float)small.Freedom(left));
                return chain.Shape.Path.Select(p=>MathF.Abs(p.Y)).DefaultIfEmpty().Max();
            }
            float full=Wave(20);
            Require(full>.001f && Wave(21)==full && MathF.Abs(Wave(2.5f)-full*.5f)<.00001f && Wave(0)==0,
                "transverse impact fades only in the compact reserve");
        }
        chain.DrawPath(guide,5.25f,(_,q)=>q.Y>.004f?0:1);
        Require(chain.Shape.Path.All(p=>p.Y<=.004f),"rendered wave stays behind wall");
        chain.DrawPath(guide,5.25f);
        if(tick==0)first=chain.Center(middle+3).Y;
        near=Math.Max(near,chain.Peak);
        far=Math.Max(far,chain.Center(middle+3).Y);
        if(chain.Shape.Length>0)Require(chain.Shape.Length<=5.25f && chain.Shape.Path[0]==default &&
             Vector3.Distance(chain.Shape.Path[^1],guide.Path[^1])<.0001f,"flex stays pinned within payout");
    }
    Console.WriteLine($"Impact peak {near:F5} m, 3 links away {first:F5} to {far:F5} m, settled {chain.Peak:F5} m.");
    Require(near>.01f && far>first+.001f && chain.Peak<.001f,"wave travels then damps out");
}

{
    var guide=new Route();
    var chain=new Cable();
    var clock=System.Diagnostics.Stopwatch.StartNew();
    const float h=1f/120;
    for(int tick=0;tick<600;tick++){
        float len=tick<320?149.8f:Math.Max(.5f,149.8f-(tick-320)*.6f);
        guide.Prefix(new[]{Vector3.Zero,new Vector3(len,0,0)},len);
        chain.Fit(guide,default,h);
        if(tick%17==0){
            int k=chain.Count/2;
            chain.Hit(k,chain.Center(k),Vector3.UnitY,Vector3.UnitY*8,.012f);
        }
        chain.Step(h);
        chain.DrawPath(guide,150);
        Require(float.IsFinite(chain.Peak) && chain.Peak<=.451 && chain.Shape.Length<=150,"continuous impacts and changing payout");
        if(chain.Shape.Length>0)Require(Vector3.Distance(chain.Shape.Path[^1],guide.Path[^1])<.001,"retained tail");
    }
    chain.Reset();
    Require(chain.Shape.Length==0 && chain.Count==0 && chain.Peak==0,"reset clears flex");
    Console.WriteLine($"600 long-line impact and reel-in steps passed in {clock.ElapsedMilliseconds} ms (solver only).");
}
{
    var routed=new Route();
    var before=new Vector3[]{default,new(.5f,-.2f,0),new(1,-.4f,0),new(1.5f,-.2f,0),new(2,0,0)};
    routed.Prefix(before.Select(x=>new Vector3(x.X,-x.Y,0)).ToArray(),4);
    Require(routed.Follow(before,before[^1],.025f),"opposite-side wrap limited");
    Require(routed.Path[2].Y<-.37f && routed.Path[^1]==before[^1],"contact remains on original side");
    routed.Clear();
    var lifted=before[^1]+Vector3.UnitY*.12f;
    Require(routed.Follow(before,lifted,.025f) && routed.Path[0]==default && routed.Path[^1]==lifted,"pickup from obstructed span");
    Console.WriteLine("Continuous contact changes and pickup passed.");
}
{
    var curve=new Vector3[201];
    foreach(float rise in new[]{-3f,0f,3f}){
        var run=new Vector3(8,rise,0);
        Route.Catenary(run,-9.81f*Vector3.UnitY,9,curve);
        float arc=0;
        for(int i=1;i<curve.Length;i++)arc+=(run/200+curve[i]-curve[i-1]).Length();
        Require(Math.Abs(arc-9)<.001f && curve[100].Y<0 && curve[0]==default && curve[^1]==default,"hanging payout and end supports");
    }
    float Floor(Vector3 a,Vector3 b)=>b.Y>=-.35f?1:Math.Clamp((a.Y+.35f)/(a.Y-b.Y),0,1);
    var line=new Route();
    Require(line.Solve(new(.3f,0,0),new(7.7f,0,0),new(8,0,0),-Vector3.UnitY,default,.081f,10,1,Floor),"draped support");
    float lowest=line.Path.Min(p=>p.Y);
    Console.WriteLine($"Catenary payout and slopes passed. Deck clearance {lowest+.35f:F4} m.");
    Require(lowest>=-.35001f && lowest<-.341f,"floor contact along a slack span");
}
{
    var guide=new Route();
    guide.Prefix(new Vector3[]{default,new(2,0,0),new(2,.5f,0),new(1,.5f,.06f),new(1,-.5f,.06f)},6);
    var chain=new Cable();
    chain.Fit(guide,default,1f/120);
    float gap(){
        float closest=10;
        for(int i=0;i<chain.Count;i++)for(int j=i+5;j<chain.Count;j++)
            closest=Math.Min(closest,Vector3.Distance(chain.Center(i),chain.Center(j)));
        return closest;
    }
    float before=gap();
    for(int tick=0;tick<48;tick++)chain.Step(1f/120);
    Console.WriteLine($"Crossing centre separation {before:F3} to {gap():F3} m");
    Require(gap()>before+.02f,"remote hose sections repel on contact");
}


foreach(int capacity in new[]{25,150}){
    var reel=new Hose();
    reel.Select(capacity);
    foreach(var field in new[]{-9.80665f*Vector3.UnitY,Vector3.Zero}){
        float prior=float.MaxValue;
        for(float remaining=reel.Taper;remaining>=0;remaining-=.5f){
            float run=capacity-remaining;
            var endPoint=Vector3.UnitX*run;
            var line=new Route();
            Require(line.Solve(Vector3.UnitX*.4f,endPoint-Vector3.UnitX*.225f,endPoint,default,default,
                .081f,capacity,(float)reel.Sag(run),(_,_)=>1,_=>field,bow:-Vector3.UnitY,reel:reel),"reserve path");
            float depth=-line.Path.Min(p=>p.Y);
            Require(depth<=prior+.002f && line.Length<=capacity+.0001f,$"smooth tension {capacity} remaining {remaining} depth {depth} prior {prior} length {line.Length}");
            if(remaining==reel.Taper)Require(depth>.24f,"visible reserve bend");
            if(remaining==reel.Taper*.5f)Require(depth>.12f,"half reserve bend");
            if(remaining==0)Require(depth<.001f,"fully extended");
            prior=depth;
        }
    }
    Console.WriteLine($"{capacity} m reel gravity and zero-g taper passed.");
}
foreach(int capacity in new[]{25,150}){
    var paid=new Hose();paid.Select(capacity);
    Require(paid.Taper==(capacity==25?5:30) && paid.Freedom(paid.Taper+1)==1 &&
        paid.Freedom(paid.Taper*.5)==.5 && paid.Freedom(0)==0,"reel specific warning");
    var vertical=new Route();
    var y=Vector3.UnitY;
    Require(vertical.Solve(y*.4f,y*11.8f,y*12,-y,default,.081f,capacity,(float)paid.Sag(12),
        (_,_)=>1,p=>p.Y<6?earth:default,bow:Vector3.UnitZ,reel:paid) &&
        vertical.Path.Max(p=>p.Z)>.15f,"vertical pull across field boundary");
    // Height limits include the radius of the bellows.
    float FloorRail(Vector3 a,Vector3 b){
        float f=1;
        if(b.Y< -1.3f)f=(-1.3f-a.Y)/(b.Y-a.Y);
        float lo=0,hi=1;
        for(int j=0;j<2;j++){
            float d=b[j]-a[j],low=j==0?5.8f:-4f,high=j==0?6.2f:-.55f;
            if(Math.Abs(d)<1e-6f){if(a[j]<low||a[j]>high)return f;continue;}
            float p=(low-a[j])/d,q=(high-a[j])/d;
            lo=Math.Max(lo,Math.Min(p,q));hi=Math.Min(hi,Math.Max(p,q));
            if(lo>hi)return f;
        }
        return Math.Min(lo,f);
    }
    // A lower deck is visible through a 30 cm slot. One ray reaching
    // the lower deck must not produce a two-metre hairpin.
    var slot=new Route();
    float Slot(Vector3 a,Vector3 b){
        for(int j=0;j<=32;j++){
            var point=Vector3.Lerp(a,b,j/32f);
            if(point.Y<(Math.Abs(point.X-2)<.15f?-2.4f:-.5f))return j/32f;
        }
        return 1;
    }
    for(int i=0;i<=80;i++)slot.Add(Vector3.UnitX*(i*.05f));
    slot.Settle(2,capacity,Slot,_=>earth,paid);
    Require(slot.Path.Min(p=>p.Y)>-.95f && slot.Path.Min(p=>p.Y)<-.40f,"bridge the slot while touching the deck");
    var ramp=new Route();
    float Ramp(Vector3 a,Vector3 b){
        float Gap(Vector3 p)=>p.Y+Math.Clamp(2.6f-.36f*p.X,.45f,2.1f);
        float lo=0,hi=1;
        if(Gap(b)>=0 && Gap(a)>=0){
            float lip=(6f-a.X)/(b.X-a.X);
            if(!(lip>0 && lip<1) || Gap(Vector3.Lerp(a,b,lip))>=0)return 1;
            hi=lip;
        }
        for(int i=0;i<14;i++){
            float mid=(lo+hi)*.5f;
            if(Gap(Vector3.Lerp(a,b,mid))>=0)lo=mid;else hi=mid;
        }
        return lo;
    }
    var along=Vector3.UnitX;
    Require(ramp.Solve(.4f*along,11.8f*along,12*along,-y,default,.081f,capacity,
        (float)paid.Sag(12),Ramp,_=>earth,bow:-y,reel:paid,fall:2),"ramp solve");
    int touches=0;
    for(int j=1;j<ramp.Path.Count;j++)Require(Ramp(ramp.Path[j-1],ramp.Path[j])>=1,"ramp clearance");
    for(int j=1;j<100;j++){
        var p=ramp.At(ramp.Length*j/100);
        if(Ramp(p,p-y*.05f)<1)touches++;
    }
    Console.WriteLine($"Ramp contact {touches}/99");
    Require(touches>55,"follows ramp");
    // The outlet starts 28 cm inside the reel. The stock solid
    // includes the hollow guide, unlike an isolated ramp fixture.
    var guide=Vector3.UnitX;
    Require(Route.InsideGuide(guide*.1f,guide*.2f,guide,.28f,.081f),"guide centre");
    Require(!Route.InsideGuide(guide*.1f,guide*.2f-y*.05f,guide,.28f,.081f) &&
        !Route.InsideGuide(guide*.4f,guide*.5f,guide,.28f,.081f),"guide side and outside remain solid");
    float Recessed(Vector3 a,Vector3 b){
        if(Route.InsideGuide(a,b,guide,.28f,.081f))return 1;
        if(a.X<.36f)return 0;
        return FloorRail(a,b);
    }
    var released=new Route();
    foreach(var p in new[]{Vector3.Zero,.53f*guide,4*guide+1.1f*y,8*guide+1.1f*y,
        11.6f*guide-1.1f*y,12*guide-1.1f*y})released.Add(p);
    released.Settle(2,capacity,Recessed,_=>earth,paid);
    int nearDeck=0;
    for(int j=1;j<100;j++){
        var p=released.At(released.Length*j/100);
        if(p.Y< -1.24f)nearDeck++;
    }
    Console.WriteLine($"Recessed outlet {capacity} contact {nearDeck}/99");
    Require(nearDeck>50 && released.ClearsHead(released.Path[^1],-guide),"recessed outlet and supported head");
    var deck=new Route();
    var x=Vector3.UnitX;
    Require(deck.Solve(.5f*x,11.8f*x,x*12,-Vector3.UnitY,default,.081f,capacity,(float)paid.Sag(12),
        FloorRail,_=>earth,bow:-Vector3.UnitY,reel:paid,fall:2),"dropped rail");
    int supported=0;
    for(int j=1;j<deck.Path.Count;j++)Require(FloorRail(deck.Path[j-1],deck.Path[j])>=1,"rail intersection");
    for(int j=1;j<100;j++)if(deck.At(deck.Length*j/100).Y< -1.25f)supported++;
    Console.WriteLine($"Deck {capacity} contact {supported}/99 lateral {deck.Path.Max(p=>Math.Abs(p.Z)):F3}");
    Require(supported>45 && deck.Path.Max(p=>Math.Abs(p.Z))>.08f,"rests on deck on both sides of raised rail");
}
{
    var shown=new Route();
    var next=new Route();
    for(int i=0;i<=100;i++){
        var p=Vector3.UnitX*(i*.1f);
        shown.Add(p);
        next.Add(p-Vector3.UnitY*MathF.Pow(MathF.Sin(i*MathF.PI/100),2));
    }
    float before=0;
    for(int i=0;i<60;i++){
        shown.Ease(next,1f/60,25,(_,_)=>1,Vector3.UnitY);
        float depth=-shown.At(shown.Length*.5f).Y;
        Require(depth>=before-.001f && depth-before<.14f,"gradual transition");
        Require(shown.Path[^1]==next.Path[^1],"tip remains registered");
        before=depth;
    }
    Require(before>.99f,"settled shape reached");
    Console.WriteLine("Continuous free-span transition passed.");
    var lip=new Route();
    var settled=new Route();
    for(int i=0;i<=100;i++){
        float f=i*.01f;
        lip.Add(new Vector3(3*f,MathF.Sin(MathF.PI*f)*.65f,0));
        settled.Add(new Vector3(3*f,-MathF.Sin(MathF.PI*f)*.65f,0));
    }
    float Edge(Vector3 a,Vector3 b)=>a.Y*b.Y<0 && Math.Abs(a.X-1.5f)<.2f ? .5f:1;
    for(int i=0;i<180;i++){
        float last=lip.Length;
        lip.Ease(settled,1f/60,25,Edge,Vector3.UnitY);
        Require(lip.Length<=Math.Max(last,settled.Length+.18f)+.001f,"no incremental payout at a lip");
    }
    Require(lip.Length<=settled.Length+.181f && lip.Path[^1]==settled.Path[^1],"dropped line stays registered");
    Console.WriteLine("Dropped line payout stayed bounded over 180 frames.");
}
{
    var folded=new Route();
    for(int i=0;i<=30;i++)folded.Add(new Vector3(i*.025f,0,0));
    for(int i=1;i<=20;i++)folded.Add(new Vector3(.75f,i*.025f,0));
    var end=folded.Path[^1];
    float before=folded.Length;
    folded.RelaxDrop((a,b)=>Math.Min(a.Y,b.Y)<0?0:1,-Vector3.UnitY);
    Require(folded.Path[0]==Vector3.Zero && folded.Path[^1]==end,"preserve drop endpoints");
    Require(folded.Length<before && folded.ClearsHead(end,-Vector3.UnitY),"bend without stretching or cutting through coupling");
    Require(folded.Path.All(p=>p.Y>=0) && folded.At(.75f).Y>.025f,"spread sharp bend above support");
    for(int tick=0;tick<120;tick++){
        float paid=folded.Length;
        folded.RelaxDrop((a,b)=>Math.Min(a.Y,b.Y)<0?0:1,-Vector3.UnitY);
        Require(folded.Length<=paid+.0001f && folded.Path[^1]==end,"resting bend cannot pay out or lose registration");
        Require(folded.Path.All(p=>float.IsFinite(p.X+p.Y+p.Z)) && folded.ClearsHead(end,-Vector3.UnitY),"resting bend remains valid");
    }
    var hairpin=new Route();
    for(int i=0;i<=30;i++)hairpin.Add(Vector3.UnitX*(i*.025f));
    for(int i=1;i<=16;i++)hairpin.Add(new Vector3(.75f,.025f*i,0));
    for(int i=1;i<=16;i++)hairpin.Add(new Vector3(.75f+.006f*i,.4f-.025f*i,0));
    for(int i=1;i<=30;i++)hairpin.Add(new Vector3(.846f+.025f*i,0,0));
    hairpin.RelaxDrop((_,_)=>1,-Vector3.UnitX);
    Require(hairpin.Length<1.90f && hairpin.Path.Max(v=>v.Y)<.15f,"release unsupported hairpin");
    Console.WriteLine("Free head bend and deck clearance passed.");
}
{
    var curve=new Route();
    var rest=new RestPose();
    curve.Add(default);curve.Add(Vector3.UnitX);curve.Add(Vector3.UnitX-Vector3.UnitY);
    Require(!rest.Hold(curve,1,true) && rest.Hold(curve,600,true),"settle after stable interval");
    curve.Path.Insert(1,Vector3.UnitX*.4f);
    Require(rest.Hold(curve,615,true),"resampling a static span keeps resting cable still");
    curve.Path.RemoveAt(1);
    curve.Path[1]+=Vector3.UnitY*.0001f;
    Require(rest.Hold(curve,620,true),"ignore sub-mm contact noise");
    curve.Path[1]+=Vector3.UnitY*.015f;
    Require(!rest.Hold(curve,630,true) && !rest.Hold(curve,640,true) && rest.Hold(curve,1200,true),"support change wakes resting cable");
    Require(!rest.Hold(curve,1210,false) && !rest.Hold(curve,1220,true),"wake on pickup or impact");
    var line=new Bellows();
    for(int i=0;i<80;i++){
        curve.Clear();
        curve.Add(default);curve.Add(Vector3.UnitX*(.5f+i*.00041f));
        curve.Add(curve.Path[^1]+Vector3.UnitY);
        curve.Add(curve.Path[^1]+Vector3.UnitZ*10);
        line.Fit(curve,.3f);
        Require(line.Begin==0 && line.End>=4.79f,"rib detail extent");
        for(int j=1;j<line.Parts.Count;j++){
            var a=line.Parts[j-1];var b=line.Parts[j];
            float dot=Vector3.Dot(a.Axis,b.Axis);
            Require(dot>.9815f && float.IsFinite(dot),"bellows rotation limit");
            float separation=Vector3.Distance(a.Center,b.Center)+.0615f*(a.Axis-b.Axis).Length();
            Require(separation<.03981f,"liner overlaps through bend");
        }
    }
    Console.WriteLine("Rest, wake-up and 80 bellows bend alignments passed.");
}
