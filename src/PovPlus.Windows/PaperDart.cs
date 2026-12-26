using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace PovPlus.Windows;

// Dimensions are the same in the external and optical views, even in close-up.
// Origin is the subject's camera anchor, not the nose or the centre of its screen bounds.
internal static class PaperDart
{
    internal const float HalfSpan = 1.18f, Length = 2.4f;
    internal static Vector3 Tip(Vector3 center, Quaternion rotation, int side)
        => center + Vector3.Transform(new Vector3(side * HalfSpan, .165f, .32f * Length), rotation);

    // Compact, orthographic navigation icons use this same mesh.
    internal static void Draw(ImDrawListPtr draw, Vector2 center, Vector2 span, Vector2 length,
        Vector2 lift, float alpha)
    {
        var cam = new PreviewCamera(center, span / HalfSpan, lift / HalfSpan, -length / Length);
        Draw(draw, cam, Vector3.Zero, Vector3.UnitX, -Vector3.UnitZ, Vector3.UnitY, alpha);
    }

    internal static void Draw(ImDrawListPtr draw, PreviewCamera camera, Vector3 center,
        Vector3 right, Vector3 forward, Vector3 up, float alpha = 1f)
    {
        var nose = center + forward * (.68f * Length);
        var keel = center - forward * (.29f * Length) - up * .325f;
        var spine = center - forward * (.25f * Length) + up * .072f;
        var toward = camera.Near == 0 ? -camera.Forward : camera.Eye - center;
        int first = Vector3.Dot(right, toward) > 0 ? -1 : 1;
        bool above = Vector3.Dot(up,toward) >= 0;
        uint Tint(uint color) => (color & 0xffffffu) | (uint)((color >> 24)*alpha) << 24;
        // A bent sheet has two half wings and a V-shaped keel. Draw the half
        // away from the eye first, then the facing folds, from either side.
        for (int pass=0; pass<2; ++pass)
        {
            int sign = pass == 0 ? first : -first;
            var edge = center + sign * right * HalfSpan - forward * (.32f * Length) + up * .165f;
            var root = center + sign * right * .172f - forward * (.105f * Length) + up * .018f;
            var lip = center + sign * right * .080f - forward * (.243f * Length) - up * .045f;
            var crease = Vector3.Lerp(root, edge, .34f);
            bool light = (sign < 0) == above;
            for (int layer=0; layer<2; ++layer)
            {
                if (above == (layer == 0))
                {
                    camera.Triangle(draw, nose, keel, lip, Tint(light ? 0xffae8562 : 0xff765334));
                    camera.Triangle(draw, nose, lip, root, Tint(light ? 0xffdbb993 : 0xffa37449));
                    camera.Triangle(draw, lip, keel, spine, Tint(light ? 0xff95704b : 0xff624529));
                    if (above)
                    {
                        camera.Triangle(draw, nose, lip, spine, Tint(light ? 0xffeed2b3 : 0xff986940));
                        camera.Line(draw, nose, spine, Tint(0xc0fffffc));
                    }
                }
                else
                {
                    camera.Triangle(draw, nose, root, edge, Tint(light ? 0xfffdfcf5 : 0xfff9ead6));
                    camera.Triangle(draw, nose, crease, edge, Tint(light ? 0xfff5e9da : 0xffdeb993));
                    camera.Triangle(draw, Vector3.Lerp(nose, edge, .81f), edge,
                        Vector3.Lerp(root, edge, .8f), Tint(0xffdfae4a));
                    camera.Line(draw, Vector3.Lerp(nose, edge, .765f), Vector3.Lerp(root, edge, .755f),
                        Tint(0xfffdf9f0), 1.2f);
                    camera.Line(draw, nose, edge, Tint(0xe7ffffff), 1.15f);
                    camera.Line(draw, edge, root, Tint(0xdbfff6ec), 1.15f);
                }
            }
        }
    }
}
