using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace PovPlus.Windows;

public partial class MainWindow
{
    private readonly record struct RigBounds(float Side, float Low, float High, float Near, float Far);

    // Fit the same camera clip for the whole animation, so that only the rig
    // moves on playback. The simulation caches its fixed-step history.
    private RigBounds MeasureRig(string scene, PreviewFrame pose, float near, float far, bool mounted, Vector3 arm)
    {
        Vector3 lo, hi;
        if (scene is "walk" or "mounted")
        {
            var min = pose.Target + arm * near;
            var max = pose.Target + arm * far;
            lo = Vector3.Min(min, max);
            hi = Vector3.Max(min, max);
            lo.Y = Math.Min(lo.Y - .25f, mounted ? .62f : .95f);
            hi.Y = Math.Max(hi.Y + .25f, mounted ? 4.12f : 2.35f);
        }
        else
        {
            lo = hi = Vector3.Zero;
            for (int i = 0; i < 48; ++i)
            {
                var eye = PreviewAt(scene, .25f * i).Eye;
                lo = Vector3.Min(lo, eye);
                hi = Vector3.Max(hi, eye);
            }
            lo -= new Vector3(.18f);
            hi += new Vector3(.18f);
        }
        return new(Math.Max(mounted ? 2 : 1, Math.Max(-lo.X, hi.X) + .25f),
            lo.Y, hi.Y, lo.Z, hi.Z);
    }

    private void DrawRigTrail(ImDrawListPtr draw, FramingScene projection, string scene, float seconds,
        PreviewFrame pose, Vector2 camera, float em)
    {
        var previous = camera;
        for (int i = 1; i <= 16; ++i)
        {
            var time = seconds - i * .0625f;
            if (time < 0) break;
            var sample = PreviewAt(scene, time);
            // Historical eye coordinates are relative to the actor at that
            // instant. Translate them into the current actor's reference frame.
            var pos = projection.Project(sample.Eye + (sample.Travel - pose.Travel));
            uint color = 0x00dfcd61u | (uint)(200 - 11 * i) << 24;
            if (Vector2.DistanceSquared(previous, pos) >= .01f)
                draw.AddLine(previous, pos, color, Math.Max(1.25f, em * .09f));
            if (i % 4 == 0 && Vector2.DistanceSquared(pos, camera) > em * em)
                draw.AddCircle(pos, em * .32f, color, 18, 1.4f);
            previous = pos;
        }
    }
}
