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

    internal void Grab()
    {
        if (Phase == HosePhase.Stowed) Phase = HosePhase.Carrying;
    }

    internal bool Wear(double span, bool powered, bool clear)
    {
        if (Phase != HosePhase.Carrying || !powered || !clear || !InReach(span)) return false;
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
