using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace PovPlus.Windows;

internal static partial class LensPreview
{
    // The game's blur samples the backbuffer. Here the source consists entirely of
    // ImGui geometry, so sample the projected triangles along the same radial paths.
    // Draw the HUD and the composition handles afterwards, outside this pass.
    private static void EdgeSamples(ImDrawListPtr dl, PreviewCamera camera, float amount,
        int firstVertex, int firstIndex, int baseIndex)
    {
        if (!(amount >= .01f && amount <= 1)) return;
        int vertices = dl.VtxBuffer.Size - firstVertex;
        int indices = dl.IdxBuffer.Size - firstIndex;
        const int taps = 4;
        // Only use a contiguous, single-texture batch with no VtxOffset rollover.
        if (vertices <= 0 || indices <= 0 || dl.VtxCurrentIdx != baseIndex + vertices ||
            dl.VtxCurrentIdx + taps*vertices >= ushort.MaxValue) return;
        var half = camera.Size * .5f;
        float strength = .8f * MathF.Sqrt(amount);
        var center = camera.Center;
        dl.PrimReserve(indices*taps, vertices*taps);
        for (int tap=taps; tap>0; --tap)
        {
            var start = (int)dl.VtxCurrentIdx;
            var scale = 1 / (1 - .016f * amount * tap / taps);
            for (int i=0; i<indices; ++i)
                dl.PrimWriteIdx((ushort)(start + dl.IdxBuffer[firstIndex+i] - baseIndex));
            for (int i=0; i<vertices; ++i)
            {
                var vert = dl.VtxBuffer[firstVertex+i];
                var p = vert.Pos - center;
                var uv = Vector2.Abs(p / half);
                float r = Math.Max(uv.X,uv.Y);
                float x = Math.Min(uv.X,uv.Y)/Math.Max(r,.001f);
                float inner = .64f / MathF.Sqrt(MathF.Sqrt(1+x*x*x*x));
                float mask = CameraTravelSpeed.SmoothRamp(r,inner,1) *
                    (1 - .5f * CameraTravelSpeed.SmoothRamp(x,.48f,1));
                if (p.Y > 0) mask *= 1 - .24f * Math.Min(1,uv.Y/Math.Max(r,.001f));
                float w = strength * mask;
                uint alpha = (uint)MathF.Round((vert.Col >> 24)*w / (taps-(tap-1)*w));
                dl.PrimWriteVtx(center + p*scale,vert.Uv,(vert.Col&0xffffffu) | alpha << 24);
            }
        }
    }
}
