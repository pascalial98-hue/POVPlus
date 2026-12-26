using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using static System.MathF;

namespace PovPlus.Windows;

internal static partial class LensPreview
{
    internal static void ExternalWalker(ImDrawListPtr draw, PreviewCamera camera, Quaternion rotation, float stride)
    {
        var model = new Shot { D = draw, Camera = camera, Frame = new PreviewFrame { Rotation = rotation, Stride = stride } };
        model.Mannequin(0,false);
    }

    private partial struct Shot
    {
        private readonly record struct Limb(Vector3 A, Vector3 B, float R0, float R1, float Sort);

        // A solid articulated mannequin in metres, with tapered limbs and rounded ends.
        // Order whole parts by eye distance and cull their back-facing shell triangles.
        internal void Mannequin(float bend, bool hide)
        {
            var actor = Frame.Rotation;
            var camera = Camera;
            var tilt = Quaternion.CreateFromAxisAngle(Vector3.UnitX,-bend);
            var step = Frame.Stride;
            var pivot = new Vector3(0,.92f,0);
            Vector3 Body(float x,float y,float z) => pivot + Vector3.Transform(new Vector3(x,y,z),actor);
            Vector3 Upper(float x,float y,float z) => pivot + Vector3.Transform(new Vector3(x,y,z),actor*tilt);

            Span<Limb> limbs = stackalloc Limb[20];
            int count = 0;
            void Add(Span<Limb> parts, Vector3 a, Vector3 b, float r0, float r1)
            {
                var d = camera.Depth((a+b)*.5f);
                int i=count++;
                while (i>0 && parts[i-1].Sort < d) { parts[i] = parts[i-1]; --i; }
                parts[i] = new(a,b,r0,r1,d);
            }
            for (int sign=-1; sign<=1; sign+=2)
            {
                float f = sign*step, lift = Max(0,-f) * .11f;
                var knee = Body(.11f*sign,-.43f+.7f*lift,.13f*f-lift);
                var heel = Body(.12f*sign,-.86f+lift,.25f*f);
                Add(limbs,Body(.09f*sign,0,.02f*f),knee,.09f,.065f);
                Add(limbs,knee,heel,.065f,.039f);
                Add(limbs,heel,heel+Vector3.Transform(new Vector3(0,-.012f,-.155f),actor),.055f,.045f);
                var shoulder = Upper(.19f*sign,.50f,-.03f*f);
                var elbow = shoulder + Vector3.Transform(new Vector3(.055f*sign,-.27f+.053f*f*f,-.15f*f),actor);
                var palm = elbow + Vector3.Transform(new Vector3(.013f*sign,-.29f+.09f*Max(f,0),-.17f*f-.06f),actor);
                Add(limbs,shoulder,elbow,.064f,.048f);
                Add(limbs,elbow,palm,.048f,.032f);
                Add(limbs,palm,palm-Vector3.UnitY*.07f,.034f,.033f);
            }
            Add(limbs,Body(-.07f,0,0),Body(.07f,0,0),.11f,.11f);
            Add(limbs,Upper(0,.085f,0),Upper(0,.38f,0),.125f,.161f);
            Add(limbs,Upper(-.115f,.445f,0),Upper(.115f,.445f,0),.107f,.107f);
            Add(limbs,Upper(0,.50f,0),Upper(0,.65f,0),.074f,.05f);
            if (!hide) Add(limbs,Upper(0,.72f,-.008f),Upper(0,.80f,0),.089f,.107f);
            var flags = D.Flags;
            try
            {
                D.Flags &= ~ImDrawListFlags.AntiAliasedFill;
                foreach (var item in limbs[..count]) Tube(item);
            }
            finally { D.Flags = flags; }
        }

        private void Tube(Limb bone)
        {
            var axis = Vector3.Normalize(bone.B - bone.A);
            var x = Vector3.Normalize(Vector3.Cross(axis,Abs(axis.Y)<.89f ? Vector3.UnitY : Vector3.UnitZ));
            var z = Vector3.Cross(axis,x);
            var light = Vector3.Normalize(new Vector3(-.48f, .84f, .4f));
            const int sides=12;
            Span<Vector3> ring = stackalloc Vector3[sides+1];
            Span<Vector3> prior = stackalloc Vector3[sides+1];
            for (int i=0; i<=sides; ++i)
            {
                var (s,c) = SinCos(Tau*i/sides);
                ring[i] = x*c + z*s;
            }
            for (int j=0;j<=7;++j)
            {
                bool upper = j>=4;
                var (s,c) = SinCos(PI/6 * (upper ? j-4 : j-3));
                float r = upper ? bone.R1 : bone.R0;
                var p = (upper ? bone.B : bone.A) + axis * (s*r);
                var last = default(Vector3);
                var prev = default(Vector3);
                for (int i=0;i<=sides;++i)
                {
                    var next = p + ring[i] * (c*r);
                    var lower = prior[i];
                    if (j!=0 && i!=0)
                    {
                        var normal = j==1 ? Vector3.Cross(next-prev,last-prev) : Vector3.Cross(lower-prev,next-prev);
                        if (Vector3.Dot(normal,Camera.Near == 0 ? -Camera.Forward : Camera.Eye-prev)>0)
                        {
                            float k = Max(.000001f,normal.Length());
                            float q = Math.Clamp(.42f+.64f*Vector3.Dot(normal,light)/k,0,1);
                            uint color = 0xff000000u | (uint)(167+87*q)<<16 | (uint)(134+109*q)<<8 | (uint)(102+130*q);
                            if (j>1) Camera.Triangle(D,prev,lower,next,color);
                            if (j<7) Camera.Triangle(D,prev,next,last,color);
                        }
                    }
                    prior[i]=next; prev=lower; last=next;
                }
            }
        }
    }
}
