using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace PovPlus.Windows;

internal static partial class LensPreview
{
    // The game's blur samples the backbuffer. Here the source consists entirely of
    // ImGui geometry, so sample the projected triangles along the same radial paths.
    // Draw the HUD and the composition handles afterwards, outside this pass.
    private static void EdgeSamples(ImDrawListPtr dl, PreviewCamera camera, float amount, Vector3 projection,
        int firstVertex, int firstIndex, int baseIndex)
    {
        if (!(amount >= .01f && amount <= 1)) return;
        int vertices = dl.VtxBuffer.Size - firstVertex;
        int indices = dl.IdxBuffer.Size - firstIndex;
        var flow = new GlideBlurFlow(projection, camera.Size, amount);
        // Only use a contiguous, single-texture batch with no VtxOffset rollover.
        if (vertices <= 0 || indices <= 0 || dl.VtxCurrentIdx != baseIndex + vertices) return;
        // Leave room for the guides and handles on dense previews.
        int budget = (ushort.MaxValue - 1024 - (int)dl.VtxCurrentIdx) / vertices;
        int taps = Math.Min(budget, Math.Min(9, flow.Samples));
        if (taps < 2) return;
        var half = camera.Size * .5f;
        var center = camera.Center;
        dl.PrimReserve(indices*taps, vertices*taps);
        for (int tap=taps; tap>0; --tap)
        {
            var start = (int)dl.VtxCurrentIdx;
            var layer = GlideBlurFlow.Sample(tap, taps);
            for (int i=0; i<indices; ++i)
                dl.PrimWriteIdx((ushort)(start + dl.IdxBuffer[firstIndex+i] - baseIndex));
            for (int i=0; i<vertices; ++i)
            {
                var vert = dl.VtxBuffer[firstVertex+i];
                var p = (vert.Pos - center) / half;
                var mask = GlideBlurFlow.Mask(p);
                // Push source geometry forward, the inverse of gathering
                // the live texture backwards along the same screen flow.
                var destination = p + layer.Time * flow.Stroke(p, mask);
                destination = p + layer.Time * flow.Stroke(destination, GlideBlurFlow.Mask(destination));
                uint alpha = (uint)MathF.Round((vert.Col >> 24) * layer.Alpha(flow.Opacity * mask));
                dl.PrimWriteVtx(center + destination * half,vert.Uv,(vert.Col&0xffffffu) | alpha << 24);
            }
        }
    }
}
