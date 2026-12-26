using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using static System.MathF;

namespace PovPlus.Windows;

internal static partial class LensPreview
{
    private partial struct Shot
    {
        // Elevation of a pixel ray above the world horizon. The horizon rotates with
        // camera bank and can leave the frame entirely when looking down or up.
        internal void Sky()
        {
            var vertical = new Vector2(Camera.Right.Y, -Camera.Up.Y);
            var len = vertical.Length();
            if (len < .0001f)
            {
                D.AddRectFilled(P, P + Size, Camera.Forward.Y > 0 ? 0xff331d10 : 0xff211409);
                return;
            }
            vertical /= len;
            var along = new Vector2(vertical.Y,-vertical.X) * Size.Length();
            var horizon = Center - vertical * (Camera.Forward.Y * Camera.Focal / len);
            float k = Camera.Focal / len;
            var sky = horizon + vertical * k * .59f;
            var low = horizon - vertical * k * .54f;
            var far = Max(k, Size.Length() * 2);
            Band(sky + vertical * far, sky, along, 0xff231405, 0xff3e2416);
            Band(sky, horizon, along, 0xff3e2416, 0xffc1b087);
            Band(horizon, low, along, 0xff674731, 0xff27190d);
            Band(low, low - vertical * far, along, 0xff27190d, 0xff130b06);
        }

        private void Band(Vector2 a, Vector2 b, Vector2 side, uint top, uint bottom)
        {
            var uv = ImGui.GetFontTexUvWhitePixel();
            D.PrimReserve(6,4);
            int i = (int)D.VtxCurrentIdx;
            D.PrimWriteIdx((ushort)i); D.PrimWriteIdx((ushort)(i+1)); D.PrimWriteIdx((ushort)(i+2));
            D.PrimWriteIdx((ushort)i); D.PrimWriteIdx((ushort)(i+2)); D.PrimWriteIdx((ushort)(i+3));
            D.PrimWriteVtx(a-side,uv,top); D.PrimWriteVtx(a+side,uv,top);
            D.PrimWriteVtx(b+side,uv,bottom); D.PrimWriteVtx(b-side,uv,bottom);
        }

        private void Ridge(int layer, float floor)
        {
            float radius = layer == 0 ? 720 : layer == 1 ? 495 : 325;
            uint tint = layer == 0 ? 0xff917253u : layer == 1 ? 0xff705038u : 0xff503421u;
            var prev = Vector3.Zero;
            var basePoint = Vector3.Zero;
            for (int i = 0; i <= 208; ++i)
            {
                float a = i * Tau / 208;
                var (s,c) = SinCos(a);
                var h = .035f + .071f * Abs(Sin(5*a+layer*2)) + .041f * Abs(Cos(11*a+layer))
                    + .019f * Abs(Sin(37*a+layer)) + .009f * Cos(83*a);
                var point = new Vector3(s * radius, (h - layer * .041f) * radius, -c * radius - 55) - Frame.Travel;
                var foot = point with { Y = floor };
                if (i != 0)
                {
                    Camera.Triangle(D, prev, point, foot, tint);
                    Camera.Triangle(D, prev, foot, basePoint, tint);
                }
                prev = point;
                basePoint = foot;
            }
        }

        internal void World()
        {
            var flight = Scene is "film" or "bank" or "glide";
            float floor = flight ? -19 - Frame.Travel.Y : 0;
            var flags = D.Flags;
            try
            {
                D.Flags &= ~ImDrawListFlags.AntiAliasedFill;
                for (int i=0; i<3; ++i) Ridge(i,floor);
            }
            finally { D.Flags = flags; }
            // The floor is fixed to the route. Grid spacing is in metres and the
            // actual travelling distance moves it beneath both cameras.
            float spacing = flight ? 6 : Scene == "third" ? 2 : 1;
            float originX = -Frame.Travel.X % spacing;
            float originZ = -Frame.Travel.Z % spacing;
            const int count = 19;
            var far = count * spacing;
            for (int i=-count; i<=count; ++i)
            {
                float x = originX + i * spacing, z = originZ + i * spacing;
                uint ink = flight ? 0x12f3db9au : 0x25f3db9au;
                Camera.Line(D, new Vector3(x,floor,-far), new Vector3(x,floor,far),ink);
                Camera.Line(D, new Vector3(-far,floor,z), new Vector3(far,floor,z),ink);
            }
            if (!flight) return;
            // Stationary beacons, two metres high. Their spacing and parallax
            // let the player distinguish a change in FoV from a change in distance.
            for (int i=-6; i<=6; ++i)
            for (int j=-6; j<=6; ++j)
            {
                var a = new Vector3(i*12 - Frame.Travel.X%12, floor, j*12 - Frame.Travel.Z%12);
                var b = a + Vector3.UnitY * 2;
                if (!Camera.Visible(b)) continue;
                var w = Math.Clamp(.12f * Camera.Scale(b), .5f, 2);
                Camera.Line(D,a,b,0x54e3c89c,w);
                D.AddCircleFilled(Camera.Project(b),w,0xb5fff2bb,8);
            }
        }
    }
}
