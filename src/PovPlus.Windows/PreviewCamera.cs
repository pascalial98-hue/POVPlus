using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace PovPlus.Windows;

// The lens and the technical orbit view draw the same geometry in metres.
// Clipping happens in camera space, before perspective division.
internal readonly struct PreviewCamera
{
    internal readonly Vector3 Eye, Right, Up, Forward;
    internal readonly Vector2 Center, Size;
    internal readonly float Near;
    internal float Focal { get; }
    private readonly Vector2 tan;
    private readonly bool parallel;

    internal PreviewCamera(PreviewFrame frame, Vector2 min, Vector2 size, float near)
    {
        Center = min + size * .5f;
        Size = size;
        Near = Math.Max(.001f, near);
        Eye = frame.Eye;
        Forward = Vector3.Normalize(frame.Target - Eye);
        Right = Vector3.Normalize(Vector3.Cross(Forward, frame.Up));
        Up = Vector3.Cross(Right, Forward);
        Focal = size.Y / (2 * MathF.Tan(frame.Fov * .5f));
        tan = size / (2 * Focal);
    }

    // Exact orthographic basis for the draggable external diagram and the small tab icons.
    internal PreviewCamera(Vector2 origin, Vector2 x, Vector2 y, Vector2 z)
    {
        Center = origin;
        Right = new(x.X,y.X,z.X);
        Up = new(-x.Y,-y.Y,-z.Y);
        Forward = Vector3.Cross(Up, Right);
        if (Forward.LengthSquared() > .00001f) Forward = Vector3.Normalize(Forward);
        parallel = true;
        Focal = 1;
    }

    private Vector3 View(Vector3 world)
    {
        var p = world - Eye;
        return new(Vector3.Dot(p,Right), Vector3.Dot(p,Up), Vector3.Dot(p,Forward));
    }

    internal float Depth(Vector3 world) => Vector3.Dot(world - Eye, Forward);
    internal float Scale(Vector3 world) => parallel ? 1 : Focal / Math.Max(Near, Depth(world));
    private Vector2 Screen(Vector3 q) => Center + new Vector2(q.X,-q.Y) *
        (parallel ? 1 : Focal / Math.Max(Near, q.Z));
    internal Vector2 Project(Vector3 world) => Screen(View(world));

    internal bool Visible(Vector3 world)
    {
        var p = View(world);
        return parallel || (p.Z >= Near && Math.Abs(p.X) <= p.Z * tan.X + .00001f &&
            Math.Abs(p.Y) <= p.Z * tan.Y + .00001f);
    }

    // Intersection with the plane through anchor. This is also the inverse mapping
    // for the shoulder handle, including at nonzero pitch and ultrawide aspect.
    internal Vector3 Ray(Vector2 pixel)
    {
        var p = (pixel - Center) / Focal;
        return Forward + p.X * Right - p.Y * Up;
    }

    private float Margin(Vector3 q, int side) => side switch
    {
        0 => q.Z - Near,
        1 => q.Z * tan.X + q.X,
        2 => q.Z * tan.X - q.X,
        3 => q.Z * tan.Y + q.Y,
        _ => q.Z * tan.Y - q.Y
    };

    internal void Line(ImDrawListPtr draw, Vector3 from, Vector3 to, uint color, float width = 1)
    {
        var a = View(from);
        var b = View(to);
        if (!parallel)
            for (int i = 0; i < 5; ++i)
            {
                var m = Margin(a, i);
                var n = Margin(b, i);
                if (m < 0 && n < 0) return;
                if (m < 0) a = Vector3.Lerp(a, b, m / (m - n));
                else if (n < 0) b = Vector3.Lerp(a, b, m / (m - n));
            }
        draw.AddLine(Screen(a), Screen(b), color, width);
    }

    internal void Triangle(ImDrawListPtr draw, Vector3 a, Vector3 b, Vector3 c, uint color)
    {
        a = View(a); b = View(b); c = View(c);
        if (parallel) { draw.AddTriangleFilled(Screen(a),Screen(b),Screen(c),color); return; }
        int mask = 0;
        for (int i=0; i<5; ++i)
        {
            var x = Margin(a,i); var y = Margin(b,i); var z = Margin(c,i);
            if (x < 0 && y < 0 && z < 0) return;
            if (x < 0 || y < 0 || z < 0) mask |= 1 << i;
        }
        if (mask == 0) { draw.AddTriangleFilled(Screen(a), Screen(b), Screen(c), color); return; }
        Span<Vector3> hull = stackalloc Vector3[10];
        Span<Vector3> clipped = stackalloc Vector3[10];
        hull[0] = a; hull[1] = b; hull[2] = c;
        int count = 3;
        for (int i=0; i<5; ++i)
        {
            if ((mask & (1 << i)) == 0) continue;
            int next = 0;
            var prev = hull[count-1];
            var d = Margin(prev,i);
            for (int k=0; k<count; ++k)
            {
                var p = hull[k];
                float e = Margin(p,i);
                if ((d < 0) != (e < 0)) clipped[next++] = Vector3.Lerp(prev,p,d/(d-e));
                if (e >= 0) clipped[next++] = p;
                prev = p;
                d = e;
            }
            if (next < 3) return;
            count = next;
            clipped[..count].CopyTo(hull);
        }
        var root = Screen(hull[0]);
        for (int i=2; i<count; ++i) draw.AddTriangleFilled(root,Screen(hull[i-1]),Screen(hull[i]),color);
    }
}
