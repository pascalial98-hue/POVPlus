using System;
using System.Numerics;
using System.Threading.Tasks;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Textures.TextureWraps;

namespace PovPlus.Windows;

// Sample one live viewport texture before Dalamud draws its windows. The GPU
// blends inward samples over the original image. No backbuffer readback or history.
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

    internal void Draw(float amount)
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
            DrawEdges(ImGui.GetBackgroundDrawList(viewport), source.Handle, viewport.Pos, size, amount);
        }
        catch (Exception ex)
        {
            Release();
            failed = true;
            Service.Log.Warning(ex, "POV+ glide blur unavailable. Other camera effects remain active.");
        }
    }

    private const int Sectors = 32, Rings = 5;
    private readonly record struct Point(Vector2 Offset, float Mask);
    private static readonly Point[] Points = MakeEdges();

    private static Point[] MakeEdges()
    {
        var points = new Point[Rings * Sectors];
        for (int i = 0; i < Sectors; i++)
        {
            var x = i % 8 * .25f - 1;
            var edge = (i / 8) switch
            {
                0 => new Vector2(x, -1), 1 => new Vector2(1, x),
                2 => new Vector2(-x, 1), _ => new Vector2(-1, -x)
            };
            // A rounded inner boundary leaves the center completely untouched.
            // Ease back near the corners where the game often puts HUD text.
            var inner = .64f / MathF.Sqrt(MathF.Sqrt(1 + x * x * x * x));
            var gain = 1 - .5f * CameraTravelSpeed.SmoothRamp(MathF.Abs(x), .48f, 1);
            if (edge.Y > 0) gain *= 1 - .24f * edge.Y;
            for (int ring = 0; ring < Rings; ring++)
            {
                var t = ring / (float)(Rings - 1);
                points[ring * Sectors + i] = new(edge * float.Lerp(inner, 1, t), gain * t * t * (3 - 2 * t));
            }
        }
        return points;
    }

    internal static void DrawEdges(ImDrawListPtr draw, ImTextureID texture, Vector2 origin, Vector2 size, float amount)
    {
        var half = size * .5f;
        var center = origin + half;
        var reach = .016f * amount;
        var opacity = .8f * MathF.Sqrt(amount);
        var taps = Math.Clamp((int)MathF.Ceiling(Math.Max(half.X, half.Y) * reach / 1.5f), 4, 12);
        draw.PushTextureID(texture);
        draw.PrimReserve(taps * (Rings - 1) * Sectors * 6, taps * Points.Length);
        for (int tap = taps; tap > 0; tap--)
        {
            var first = (int)draw.VtxCurrentIdx;
            var distance = reach * tap / taps;
            foreach (var point in Points)
            {
                // Correct for the alpha of later layers to keep the taps evenly weighted.
                var weight = opacity * point.Mask;
                var alpha = (uint)MathF.Round(255 * weight / (taps - (tap - 1) * weight));
                var uv = new Vector2(.5f) + point.Offset * (.5f * (1 - distance * point.Mask));
                draw.PrimWriteVtx(center + point.Offset * half, uv, 0xffffffu | (alpha << 24));
            }
            for (int ring = 0; ring < Rings - 1; ring++)
            for (int i = 0; i < Sectors; i++)
            {
                var a = first + ring * Sectors + i;
                var b = first + ring * Sectors + (i + 1) % Sectors;
                draw.PrimWriteIdx((ushort)a);
                draw.PrimWriteIdx((ushort)(a + Sectors));
                draw.PrimWriteIdx((ushort)(b + Sectors));
                draw.PrimWriteIdx((ushort)a);
                draw.PrimWriteIdx((ushort)(b + Sectors));
                draw.PrimWriteIdx((ushort)b);
            }
        }
        draw.PopTextureID();
    }
}
