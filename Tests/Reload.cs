namespace SentryHose;
public sealed partial class HoseSystem{
    int frames;
    void Sample(){
        if(++frames%120!=0)return;
        var links=lines.Where(l=>l.display?.Linked==true && l.simulation?.Linked==true).ToList();
        Log($"Reload links={links.Count} visible={links.Count(l=>l.deployed!=null)} manual={manual.Count} routes={links.Count(l=>l.simulation.Reaches(l.simulation.A,l.simulation.B) && l.simulation.Reaches(l.simulation.B,l.simulation.A))}");
    }
}
