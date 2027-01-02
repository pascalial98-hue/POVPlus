using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using static System.MathF;

namespace PovPlus.Windows;

public partial class MainWindow
{
    private readonly PreviewSimulation previewRoute = new(), beforeRoute = new();
    private (float BaseFov, float Aspect, float Pitch, float ThirdDistance, float ThirdFov, bool Valid) optics;

    private void ReadOptics()
    {
        // Hold the projection through a drag and while comparing camera settings.
        if (optics.Valid && (guideHandle != 0 || dragAxis >= 0 || orbiting || compareDefaults)) return;
        if (plugin.Shoulder?.ReadPreviewLens() is { Valid: true } sample)
            optics = sample;
        else if (!optics.Valid)
            optics = (.78f, 16f / 9, -.20943951f, 5, .78f, false);
    }

    private PreviewFrame PreviewAt(string scene, float seconds)
    {
        var cfg = compareDefaults ? PreviewBaseline : Config;
        var sim = compareDefaults ? beforeRoute : previewRoute;
        return sim.At(cfg, scene, seconds, scene == "third" && optics.ThirdFov > 0
                ? optics.ThirdFov : optics.BaseFov, optics.Aspect, optics.Pitch,
            scene == "third" && optics.ThirdDistance > 0 ? optics.ThirdDistance : 5);
    }
}

internal static partial class LensPreview
{
    internal static Vector2 Fit(Vector2 canvas, float aspect)
    {
        var h = Min(canvas.Y, canvas.X / aspect);
        return new Vector2(h * aspect, h);
    }

    // The viewfinder is a crop of a real perspective frustum. Padding belongs to the
    // surrounding UI, never to the projection or the percentage-based composition.
    internal static void Draw(ImDrawListPtr dl, PreviewCamera camera, Configuration config,
        string scene, float seconds, PreviewFrame frame, PreviewSimulation route, float baseFov,
        float pitch, bool guides, FirstPersonPreview? person)
    {
        if (camera.Size.X < 8 || camera.Size.Y < 8) return;
        var shot = new Shot
        {
            D = dl, Camera = camera, Frame = frame, Time = seconds,
            Flight = scene is "mounted" or "rideMotion" or "film" or "glide" or "bank",
            Scene = scene
        };
        shot.Sky();
        var v0=dl.VtxBuffer.Size;
        var i0=dl.IdxBuffer.Size;
        var baseIndex=(int)dl.VtxCurrentIdx;
        shot.World();
        if (shot.Flight)
        {
            shot.Fly(config, route, baseFov, pitch);
            EdgeSamples(dl,camera,frame.Blur,frame.BlurFlow,v0,i0,baseIndex);
            shot.Reticle();
        }
        else shot.Walker(config, person);
        if (guides) shot.Guides();
    }

    private partial struct Shot
    {
        internal ImDrawListPtr D;
        internal PreviewCamera Camera;
        internal PreviewFrame Frame;
        internal float Time;
        internal bool Flight;
        internal string Scene;
        private Vector2 Center => Camera.Center;
        private Vector2 Size => Camera.Size;
        private float H => Size.Y;
        private Vector2 P => Center - Size * .5f;

        internal void Guides()
        {
            for (int i = 1; i <= 2; i++)
            {
                var a = P + Size * (i / 3f);
                D.AddLine(new(a.X, P.Y), new(a.X, P.Y + H), 0x27fffaf1);
                D.AddLine(new(P.X, a.Y), new(P.X + Size.X, a.Y), 0x27fffaf1);
            }
            for (int i = 0; i < 4; ++i)
            {
                Vector2 s = new((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1);
                var q = Center + s * Size * .45f;
                D.AddLine(q, q - new Vector2(.033f * H * s.X, 0), 0x99ffffff, 1.5f);
                D.AddLine(q, q - new Vector2(0, .033f * H * s.Y), 0x99ffffff, 1.5f);
            }
        }
    }
}
