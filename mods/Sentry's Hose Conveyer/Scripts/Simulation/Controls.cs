using System.Reflection;
using Keen.Game2.Client.UI.Helpers;

using Keen.Game2.Simulation.StreamedUI.Terminal.ControlPanel.BlockDetails;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks.MechanicalBlocks;
using Keen.VRage.Core.Input;
using Keen.VRage.Library.Localization;
using Keen.VRage.Library.Utils;

namespace SentryHose;

public sealed partial class HoseSystem
{
    private sealed record Settings(string Grab="F",string Retract="K",bool AutoRetract=true,string Backpack="J",
        bool PreferRaw=false);
    private Settings config=new();
    private DigitalInput useKey=KeyboardInputs.F, retractKey=KeyboardInputs.K, backpackKey=KeyboardInputs.J;
    private bool backpackDown;
    private string? backpackGlyph;
    private string BackpackGlyph => backpackGlyph ??= backpackKey.ToUIString();
    private string? useGlyph;
    private string UseGlyph => useGlyph ??= useKey.ToUIString();
    private static DigitalInput Key(string name)
    {
        if(name is {Length:1} && name[0] is >= 'A' and <= 'Z' &&
            typeof(KeyboardInputs).GetField(name)?.GetValue(null) is DigitalInput key) return key;
        throw new InvalidDataException("Expected a single capital letter");
    }
    private void InstallControls()
    {
        try
        {
                var s=config;
                if(s.Grab==s.Backpack || s.Grab==s.Retract || s.Backpack==s.Retract)throw new InvalidDataException("Duplicate binding");
                (useKey,retractKey,backpackKey)=(Key(s.Grab),Key(s.Retract),Key(s.Backpack));
            } catch(Exception e){Log(e.Message);}

    }
    private readonly Dictionary<ConnectorComponent,WeakReference<ConnectorBlockDetailModel>> status=[];
    private void Publish(Port port,bool state)
    {
        if(status.TryGetValue(port.Socket,out var reference) && reference.TryGetTarget(out var model))
            model.IsConnected=state;
    }

    private readonly Queue<(ConnectorComponent Socket,bool Connect)> orders=[];
    private void Commands()
    {
        var focus=current;
        try
        {
            while(orders.TryDequeue(out var order))
            {
                var a=cached.Find(p=>p.Reel && (p.Position-order.Socket.WorldSpacePivotTransform.Position).Length() < 0.2);
                if(a==null)continue;
                var line=lines.Find(l=>l.Busy(a.Entity));
                if(!order.Connect)
                {
                    if(line!=null){current=line;StartRewind();}
                    continue;
                }
                if(line!=null)continue;
                if(!a.Free || Busy(a.Socket.Entity)) continue;
                if(!a.Powered){Say("Hose has no power");continue;}
                int length=a.Capacity;
                var candidates=cached.Where(p=>!p.Reel && p.System!=a.System &&
                    (p.Position-a.Position).Length()<=length && !Busy(p.Entity) &&
                    p.Free && a.Fits(p) && p.Powered).Take(2).ToList();
                if(candidates.Count!=1)
                {
                    Say(candidates.Count==0?"No compatible connector in range":"Multiple connectors in range | attach by hand");
                    continue;
                }
                var face=Frame.Socket(a);
                current=new Line{held=a,nozzle=face.Parked};
                current.hose.Select(length);
                current.hose.Grab();
                lines.Add(current);
                Connect(candidates[0]);
                if(current.display==null) Drop("Connector unavailable");
            }
        }
        finally {current=focus;}
    }

    private const string text="Connect inventories across two grids without locking them together. R switches between 25 m and 150 m reels. Both fit 0.5 m conveyor ports. F to grab, F again to attach or drop. F on the yellow switch to rewind.";
    private const string HeavyBackpackNotice="Heavy hose requires a large docking connector";
    private static Dictionary<string,string> English()
    {
        var strings=new Dictionary<string,string>{{"Hose Connector","Hose Connector"},{text,text}};
        const string heavy="150 m heavy hose for large docking connectors only. F to grab, attach or drop. F on the yellow switch to rewind. Cannot connect to a backpack.";
        strings[heavy]=heavy;
        strings[HeavyBackpackNotice]=HeavyBackpackNotice;
        foreach(var notice in new[]{"Backpack already connected","Power the hose reel",
            "Backpack out of reach or hose path blocked","Backpack disconnected","Hose in hand"})
            strings[notice]=notice;
        // The HUD treats text notifications as localization keys, including
        // the configured unclip key. Only single capital letters are valid.
        for(char key='A';key<='Z';key++){
            string notice=$"Backpack connected | {key} to unclip";
            strings[notice]=notice;
        }
        strings["Heavy Hose Reel"]="Heavy Hose Reel";
        foreach(var value in new[]{"Toggle","Automatic rewind","Show","Hose status","Retract","Reel","Connect","Hose"})
            strings[value]=value;
        return strings;
    }
    static byte[] Labels(Dictionary<string,string> labels){
        return System.Text.Encoding.UTF8.GetBytes("{"+string.Join(",",labels.Select(p=>"\""+p.Key+"\":\""+p.Value+"\""))+"}");
    }
    private static void RegisterText()
    {
        try
        {
            var source=typeof(TextManager).GetField("_textSource",BindingFlags.NonPublic|BindingFlags.Instance);
            if(source?.GetValue(Singleton<TextManager>.Instance) is not LocalizationPackage package)return;
            var strings=English();
            foreach(var k in strings.Keys.ToArray()) if(package.HasText(k))strings.Remove(k);
            using var standard=new MemoryStream(Labels(strings));
            package.EarlyInitializeBase(standard);
            if(package.CurrentCulture.ToString().StartsWith("de",StringComparison.OrdinalIgnoreCase))
            {
                strings[HeavyBackpackNotice]="Der schwere Schlauch benötigt einen großen Andockverbinder.";
                strings[text]="Verbindet Inventare ohne starre Kopplung. R wechselt die Größe. F greift den Schlauch, erneutes F verbindet ihn oder legt ihn ab. F am gelben Schalter rollt ihn ein.";
            }
            using var local=new MemoryStream(Labels(strings));
            package.EarlyInitializeLocalized(local);
        }
        catch(Exception e){Log("Catalog language fallback "+e.Message);}
    }
}
