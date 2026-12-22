namespace SentryHose;

internal enum HosePhase { Stowed, Carrying, Backpack, Dropped, Retracting, Connecting, Connected, Releasing }

// Only the adapter knows about world entities, replication and inventory graphs.
internal sealed class Hose
{
    internal int Length { get; private set; } = 10;
    internal HosePhase Phase { get; private set; }

    internal void Select(int metres)
    {
        if (Phase == HosePhase.Stowed && metres is 5 or 10 or 20 or 25 or 150) Length = metres;
    }

    internal bool InReach(double span) => span >= 0 && span <= Length;

    // A moving outlet changes the bend at both ends of a taut run.
    // Account for that extra arc without pulling a slack line straight
    // or making a sudden correction across a wrapped obstacle.
    internal double DropReach(float arc,float chord)
    {
        double bend=Math.Max(0,arc-chord);
        return Length-.004-Math.Min(bend,Math.Max(0,Length-chord)+.025);
    }

    internal void Grab()
    {
        if (Phase == HosePhase.Stowed) Phase = HosePhase.Carrying;
    }

    internal bool Wear(double span, bool powered, bool clear, bool heavy=false)
    {
        if (heavy || Phase != HosePhase.Carrying || !powered || !clear || !InReach(span)) return false;
        Phase = HosePhase.Backpack;
        return true;
    }

    internal void Unclip()
    {
        if (Phase == HosePhase.Backpack) Phase = HosePhase.Carrying;
    }

    internal void Leave()
    {
        if (Phase == HosePhase.Carrying) Phase = HosePhase.Dropped;
    }

    internal void Recover()
    {
        if (Phase == HosePhase.Dropped) Phase = HosePhase.Carrying;
    }

    internal void Retract() => Phase = HosePhase.Retracting;

    internal static double Rewind(double fraction)
    {
        double t = Math.Clamp(fraction, 0, 1);
        return t * t * (3 - 2 * t);
    }

    // Finish pulling the wrapped line before indexing the wide flange.
    // The last phase is pure translation along the machined guide.
    internal static (double travel,double align,double fold) HeavyReturn(double ms,double duration)
    {
        double approach=duration-390;
        double index=Math.Min(970,approach*.65);
        return (Rewind(ms/(approach-index)),Rewind((ms-approach+index)/index),
            Rewind((ms-approach)/390));
    }

    internal static double SupportLift(double into,double facing,double fraction)
        =>facing < 0.55 || into<=0 ? 0 : (into*(1-Math.Clamp(fraction,0,1))+.002)/facing;

    internal bool CanAttach(double span, bool compatible, bool separate, bool available) =>
        Phase == HosePhase.Carrying && InReach(span) && compatible && separate && available;

    internal void RequestLink()
    {
        if (Phase == HosePhase.Carrying) Phase = HosePhase.Connecting;
    }

    internal void ConfirmLink()
    {
        if (Phase == HosePhase.Connecting) Phase = HosePhase.Connected;
    }

    internal void Release() => Phase = HosePhase.Releasing;
    internal void Reset() => Phase = HosePhase.Stowed;

    // Ease out both hanging depth and transverse waves as the drum empties.
    // Measure against the taut route so slack never counts against itself.
    internal int Taper => Length<=25 ? 5 : 30;
    internal const int LockCompleteMs=362+152;
    // Up points out of the socket toward the viewer. Negative roll is clockwise.
    internal const double LockAngle=-.52;
    internal static double UnlockRotation(double applied,double ms) => -applied*Rewind(ms/115);
    internal static double SeatProgress(double ms) => Rewind((ms-240)/148);
    internal static double LockRotation(double ms) => LockAngle*Rewind((ms-362)/152);

    internal double Freedom(double remaining) => Rewind(remaining/Taper);
    internal double Sag(double span)
    {
        if(!InReach(span))return 0;
        double depth=Math.Min(.14*span,Length <= 25 ? .57 : 1.65);
        return Math.Min(depth*Freedom(Length-span),Math.Sqrt(Length*Length-span*span)*.24);
    }

    internal static double Bend(double t) => 4 * t * (1 - t);
    internal static double Slope(double t) => 4 * (1 - 2 * t);
}
