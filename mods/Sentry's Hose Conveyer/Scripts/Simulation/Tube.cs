using System.Numerics;

namespace SentryHose;

// Vertices are relative to the source socket. Keep large world coordinates in
// the game adapter so single precision here only spans the deployed hose.
internal static class Tube
{
    internal const int Facets = 10;
    internal const int MaxSegments = 100;
    internal const int Capacity = (MaxSegments + 1) * Facets;

    internal static bool Cuff(int i, int segments) => i <= 1 || i >= segments - 1;

    internal static int Build(Hose hose, Vector3 delta, Vector3 down, Span<Vector3> vertices,float size=1,float slack=1,float detail=1,Vector3 deflection=default)
    {
        float span = delta.Length();
        if (!float.IsFinite(span) || span < .02f) return 0;
        var axis = delta / span;
        var side = Vector3.Cross(axis, down);
        if (side.LengthSquared() < .0025f)
        {
            var fallback = Math.Abs(axis.X) < .8f ? Vector3.UnitX : Vector3.UnitZ;
            side = Vector3.Cross(axis, fallback);
        }
        side = Vector3.Normalize(side);
        var bend = Vector3.Cross(side, axis);
        float sag = (float)hose.Sag(span)*Math.Clamp(slack,0,1);
        if(deflection.LengthSquared()>1e-8f)
        {
            float limit=MathF.Sqrt(Math.Max(0,hose.Length*hose.Length-span*span)*.1875f);
            var ortho=deflection-axis*Vector3.Dot(deflection,axis);
            sag=Math.Min(limit,ortho.Length());
            if(sag > 0.0001f)
            {
                bend=Vector3.Normalize(ortho);
                side=Vector3.Normalize(Vector3.Cross(axis,bend));
            }
        }
        detail=Math.Clamp(detail,.1f,1);
        int segments = Math.Clamp((int)(span * 17 * detail), 8, (int)(MaxSegments*detail));
        for (int i = 0; i <= segments; i++)
        {
            float t = (float)i / segments;
            var center = delta * t + bend * ((float)Hose.Bend(t) * sag);
            var tangent = delta + bend * ((float)Hose.Slope(t) * sag);
            var radial = Vector3.Normalize(Vector3.Cross(tangent, side));
            float radius = size * (Cuff(i, segments) ? .051f : (i % 2 == 0 ? .044f : .040f));
            for (int j = 0; j < Facets; j++)
            {
                float angle = MathF.Tau * j / Facets + .12f*i;
                var normal = side * MathF.Cos(angle) + radial * MathF.Sin(angle);
                vertices[i * Facets + j] = center + normal * radius;
            }
        }
        return segments;
    }
}
