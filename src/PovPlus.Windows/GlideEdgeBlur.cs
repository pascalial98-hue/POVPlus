using System;
using System.Numerics;
using System.Threading.Tasks;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Textures.TextureWraps;

namespace PovPlus.Windows;

// Sample one live viewport texture before Dalamud draws its windows. The GPU
// blends flight-aligned samples over the original image. No backbuffer readback or history.
internal sealed class GlideEdgeBlur
{
    private Task<IDalamudTextureWrap>? capture;
    private uint viewportId;
    private long lastDraw;
    private bool failed;

    internal void ReleaseIfIdle(float amount)
    {
        // Draw callbacks can stop while the game's UI is hidden.
        if (capture != null && (amount < .01f || Environment.TickCount64 - lastDraw > 500)) Release();
    }

    internal void Release()
    {
        if (capture is not { } task) return;
        capture = null;
        if (task.IsCompleted) Finish(task);
        else _ = task.ContinueWith(Finish, TaskScheduler.Default);

        static void Finish(Task<IDalamudTextureWrap> pending)
        {
            if (pending.IsCompletedSuccessfully) pending.Result.Dispose();
            else _ = pending.Exception;
        }
    }

    internal void Draw(float amount, Vector3 projection)
    {
        if (!(amount >= .01f && amount <= 1) || failed) { Release(); return; }
        try
        {
            var viewport = ImGui.GetMainViewport();
            var size = viewport.Size;
            if (size.X < 32 || size.Y < 32) { Release(); return; }
            lastDraw = Environment.TickCount64;
            if (viewportId != viewport.ID) Release();
            viewportId = viewport.ID;
            capture ??= Service.TextureProvider.CreateFromImGuiViewportAsync(new ImGuiViewportTextureArgs
            {
                ViewportId = viewportId, TakeBeforeImGuiRender = true, AutoUpdate = true
            }, "POV+ glide edges");
            if (!capture.IsCompleted) return;
            var source = capture.GetAwaiter().GetResult();
            if (source.Width < 32 || source.Height < 32) return;
            DrawEdges(ImGui.GetBackgroundDrawList(viewport), source.Handle, viewport.Pos, size, amount, projection);
        }
        catch (Exception ex)
        {
            Release();
            failed = true;
            Service.Log.Warning(ex, "POV+ glide blur unavailable. Other camera effects remain active.");
        }
    }

    private const int Sectors = 40, Rings = 8;
    private readonly record struct Point(Vector2 Offset, float Mask);
    private static readonly Point[] Points = MakeEdges();
    private static readonly ushort[] Indices = MakeIndices();

    private static Point[] MakeEdges()
    {
        var points = new Point[Rings * Sectors];
        // Extra vertices at the outer rim localize clipping to the incoming edge.
        ReadOnlySpan<float> side = [-1, -.96f, -.75f, -.5f, -.25f, 0, .25f, .5f, .75f, .96f];
        for (int i = 0; i < Sectors; i++)
        {
            var x = side[i % side.Length];
            var edge = (i / side.Length) switch
            {
                0 => new Vector2(x, -1), 1 => new Vector2(1, x),
                2 => new Vector2(-x, 1), _ => new Vector2(-1, -x)
            };
            var inner = GlideBlurFlow.Inner(x);
            for (int ring = 0; ring < Rings; ring++)
            {
                var radius = ring == Rings - 1 ? 1 : float.Lerp(inner, .96f, ring / (float)(Rings - 2));
                var p = edge * radius;
                points[ring * Sectors + i] = new(p, GlideBlurFlow.Mask(p));
            }
        }
        return points;
    }

    private static ushort[] MakeIndices()
    {
        var indices = new ushort[(Rings - 1) * Sectors * 6];
        int j = 0;
        for (int ring = 0; ring < Rings - 1; ring++)
        for (int i = 0; i < Sectors; i++)
        {
            int a = ring * Sectors + i;
            int b = ring * Sectors + (i + 1) % Sectors;
            indices[j++] = (ushort)a;
            indices[j++] = (ushort)(a + Sectors);
            indices[j++] = (ushort)(b + Sectors);
            indices[j++] = (ushort)a;
            indices[j++] = (ushort)(b + Sectors);
            indices[j++] = (ushort)b;
        }
        return indices;
    }

    // Short strokes in the inner rings need fewer samples. Interleave three
    // sets of layers: all reach the rim, two reach the middle and one reaches
    // the clear boundary. The shared transition ring fades in the extra taps.
    private const int InnerEnd = 2, MiddleEnd = 4;
    private static int FirstRing(int tap) => (tap % 3) switch { 1 => 0, 2 => InnerEnd, _ => MiddleEnd };

    private static unsafe void DrawEdges(ImDrawListPtr draw, ImTextureID texture, Vector2 origin, Vector2 size,
        float amount, Vector3 projection)
    {
        var half = size * .5f;
        var center = origin + half;
        var flow = new GlideBlurFlow(projection, size, amount);
        int rings = 0;
        for (int tap = 1; tap <= flow.Samples; ++tap) rings += Rings - FirstRing(tap);
        int vertices = rings * Sectors;
        if (draw.VtxCurrentIdx + vertices >= ushort.MaxValue &&
            (draw.Flags & ImDrawListFlags.AllowVtxOffset) == 0) return;
        Span<Vector2> strokes = stackalloc Vector2[Points.Length];
        for (int i = 0; i < Points.Length; ++i)
        {
            var p = Points[i];
            strokes[i] = GlideBlurFlow.ClipStroke(p.Offset, flow.Stroke(p.Offset, p.Mask));
        }

        draw.PushTextureID(texture);
        try
        {
            draw.PrimReserve((rings - flow.Samples) * Sectors * 6, vertices);
            for (int tap = flow.Samples; tap > 0; --tap)
            {
                int firstRing = FirstRing(tap);
                var outer = GlideBlurFlow.Sample(tap, flow.Samples);
                var skip = new GlideBlurFlow.Layer(outer.Time, 0, 0);
                var middle = firstRing < MiddleEnd ? GlideBlurFlow.Sample(tap - tap / 3,
                    flow.Samples - flow.Samples / 3) : skip;
                var inner = firstRing == 0 ? GlideBlurFlow.Sample((tap + 2) / 3,
                    (flow.Samples + 2) / 3) : skip;
                // PrimReserve may have started a new VtxOffset. Reuse the same
                // topology for each layer without an interop call per index.
                int first = (int)draw.VtxCurrentIdx;
                var indices = new Span<ushort>(draw.IdxWritePtr, (Rings - 1 - firstRing) * Sectors * 6);
                for (int j = 0; j < indices.Length; ++j) indices[j] = (ushort)(first + Indices[j]);
                draw.IdxWritePtr += indices.Length;
                for (int i = firstRing * Sectors; i < Points.Length; ++i)
                {
                    var layer = i < (InnerEnd + 1) * Sectors ? inner
                        : i < (MiddleEnd + 1) * Sectors ? middle : outer;
                    var point = Points[i];
                    var alpha = (uint)MathF.Round(255 * layer.Alpha(flow.Opacity * point.Mask));
                    var uv = new Vector2(.5f) + .5f * (point.Offset - layer.Time * strokes[i]);
                    draw.PrimWriteVtx(center + point.Offset * half, uv, 0xffffffu | (alpha << 24));
                }
            }
        }
        finally { draw.PopTextureID(); }
    }
}
