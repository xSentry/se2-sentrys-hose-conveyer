#if HOSE_SMOKE
using Keen.VRage.Core.Game.Components;
using Keen.Game2.Client.GameSystems.Interaction;
using Keen.VRage.Core.Model;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.Game2.Client.UI.HUD.Toolbar.ToolbarState;
using Keen.Game2.Simulation.GameSystems.Toolbars;
using Keen.Game2.Simulation.WorldObjects.Characters;
using Keen.VRage.Core.Game.Systems;
using Keen.VRage.DCS.Components;
using Keen.VRage.Library.Reflection.DependencyInjections;

namespace SentryHose;
public sealed partial class HosePlugin
{
    private string uxCommand="";
    private string uxPrevious="";
    private int uxFrame;
    private UseTerminalAction? uxTerminal;
    private IDisposable? uxLease;
    private void Ux(Session world,Entity? character,ref (Port? Port,bool Button,bool Nozzle,bool Grip) aim,
        ref bool active,ref bool use)
    {
        if(++uxFrame<55)return;
        var bar=world.Get<PlayerToolbarStateSessionComponent>();
        if(uxFrame==55)Log("Slots "+string.Join(",",bar.Tiles[0].Select(t=>t?.GetType().Name)));
        if(uxFrame%6==0)
        {
            uxCommand=File.ReadAllText(Path.Combine(Root,"Ux")).Trim();
            if(uxCommand=="cycle")uxCommand=uxFrame switch {
                <135=>"reel large equip", <166=>"reel large F", <245=>"wrong large", <340=>"socket large",
                <375=>"away large F", <416=>"loose large", <440=>"loose large F",
                <485=>"socket large F", <545=>"button large", <720=>"button large F",
                <760=>"reel small", <805=>"reel small F", <880=>"socket small",
                <925=>"socket small F", <990=>"button small", _=>"button small F" };
        }
        if(uxCommand.Length==0)return;
        var a=cached.Where(p=>p.Reel && p.Registered && Frame.Socket(p).Size==(uxCommand.Contains("small")?.5:1.5)).MinBy(p=>(p.Position-camera.Position).Length());
        var b=cached.Where(p=>!p.Reel && p.Registered && a!=null && p.Socket.IsAllowedCounterpart(a.Socket)).MinBy(p=>(p.Position-camera.Position).Length());
        if(a==null || b==null)return;
        if(uxFrame==65)
        {
            foreach(var p in new[]{a,b})foreach(var surface in Port.Faces(p.Entity))
                Log($"Surface reel={p.Reel} name={surface.Face?.Name} size={Frame.Socket(surface).Size} node={surface.Node} free={surface.Free}");
        }
        if(a.Capacity==150 && uxCommand.StartsWith("socket"))
            b=Port.Faces(b.Entity).FirstOrDefault(p=>p.Face?.Name=="SmallConveyor_Top_01")??b;
        var focus=lines.Find(l=>l.Busy(a.Socket.Entity))??lines.Find(l=>l.hose.Phase==HosePhase.Stowed);
        if(focus==null)lines.Add(focus=new());
        current=focus;
        var face=Frame.Socket(a);
        if(uxFrame==65 && PhysicsField?.GetValue(a.Socket) is Keen.VRage.Physics.IPhysics physics)
        {
            var eye=face.Point(0,0,.4);
            var proposed=face with {Origin=face.Point(0,0,-.25),Size=Frame.HoseSize};
            var guarded=GuardHand(physics,eye,proposed);
            Log($"Close approach travel={(eye-guarded.Origin).Length()} requested={(eye-proposed.Origin).Length()}");
            var near=GuardHand(physics,face.Point(0,0,.06),proposed);
            Log($"Point blank outward distance={Keen.VRage.Library.Mathematics.Vector3D.Dot(near.Origin-face.Origin,face.Out)}");
            var o=face.Point(0,-.85,-.32);
            var tip=HoseView.Local(face.Point(0,.85,-.32)-o);
            var lead=HoseView.Local(face.Out*(.05*face.Size));
            float radius=(float)(.054*face.Size);
            using var shape=physics.AllocateCollider(new Keen.VRage.Physics.Colliders.SphereColliderArgs(radius));
            float Cast(System.Numerics.Vector3 p,System.Numerics.Vector3 q)=>SweepSphere(physics,shape,o+World(p),World(q-p));
            var r=new Route();
            bool ok=r.Solve(lead,tip+lead,tip,default,default,radius,10,0,Cast);
            bool clear=ok && r.Path.Zip(r.Path.Skip(1),Cast).All(f=>f>=1);
            Log($"Obstruction direct={Cast(lead,tip+lead)} ok={ok} contacts={r.Contacts} arc={r.Length} clear={clear}");
        }
        var target=uxCommand.Split(' ')[0];
        var point=target switch{"socket"=>b.Position,"button"=>face.Button,"loose"=>nozzle.Origin,"away"=>camera.Position+face.Up,_=>face.Origin};
        if((target is not ("socket" or "wrong") || uxTerminal?.Entity!=b.Entity || uxTerminal?.ModelDummy.Name!=b.Face?.Name && b.Face!=null || b.Face==null && uxTerminal?.ModelDummy.Name?.StartsWith("SmallConveyor")==true) && uxLease!=null){uxLease.Dispose();uxLease=null;uxTerminal=null;}
        if(target is ("socket" or "wrong") && uxLease==null && character!=null)
        {
            uxTerminal=new UseConveyorAction(b.Face??b.Conveyor.Model.Definition.Dummies.First(d=>d.Name?.Contains("Conveyor_Front")==true),b.Entity,character,new UseTerminalActionDefinition());
            uxLease=uxTerminal.OnHover();
        }
        if(uxTerminal==null)aim=Scan(point);
        active=true;
        if(uxCommand!=uxPrevious)
        {
            if(uxCommand.Contains("equip"))bar.Selection=new ToolbarSelection(0,0);
            use=uxCommand.Contains(" F");
            if(uxTerminal!=null && use && aim.Port!=b){uxPrevious="";use=false;return;}

            if(uxTerminal!=null && use && carryingInput && captureUse && aim.Port==b)
            {
                uxTerminal.InteractPrimaryStart();
                use=false;
                Log($"QA terminal use queued={pendingUse} enabled={b.Entity.TryGet<PowerableBlockComponent>()?.Enabled}");
            }
            uxPrevious=uxCommand;
            Log($"UX {uxCommand} target={aim.Port?.Reel} button={aim.Button} loose={aim.Nozzle}");
        }
        if(uxFrame%60==0)Log($"UX {hose.Phase} selection={bar.Selection.TileIndex} tool={character?.TryGet<ToolsComponent>()?.CurrentTool!=null} native={borrowed!=null} title={(borrowed??prompt)?.Title} prompt={(borrowed??prompt)?.Text} suppressed={(borrowed??prompt)?.IsSuppressed} reach={(nozzle.Origin-camera.Position).Length():F2} arc={current.route.Length:F3} contacts={current.route.Contacts}");
    }
}
#endif
