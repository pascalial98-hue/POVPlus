using System.Numerics;
using PovPlus;

internal static partial class Program
{
    private static void TestMountStability()
    {
        foreach (int fps in new[] { 30, 60, 144 })
        foreach (float hz in new[] { .5f, 1f, 2f, 3f })
        {
            float dt = 1f / fps;
            var strengths = new[] { 0, 25, 50, 75, 100 };
            var filters = strengths.Select(_ => new ShoulderMountAnchor()).ToArray();
            var power = new double[filters.Length];
            var reference = new ShoulderMountAnchor();
            const float y = 3.2f;
            uint frame = 0;
            for (int i = 0; i < 10 * fps; ++i)
            {
                ++frame;
                float t = i * dt;
                var bob = .35f * MathF.Sin(MathF.Tau * hz * t);
                var pose = new Vector3(.5f + bob, y + .12f + bob, -.8f - bob);
                // Exact, discontinuous altitude changes stress the separation
                // of rider animation from real movement on takeoff and landing.
                var root = new Vector3(2, i % 3 == 0 ? 12 : -4, 3);
                var expected = reference.Resolve(frame, dt, 1, true, root, root + pose, root);
                for (int k = 0; k < filters.Length; ++k)
                {
                    var p = filters[k].Resolve(frame, dt, 1, true, root, root + pose, root, strengths[k]);
                    if (k == 0) Check(expected == p, "Zero stabilization retains the original pivot");
                    Check(p.X == expected.X && p.Z == expected.Z, "Horizontal motion is unchanged");
                    if (i < 4 * fps) continue;
                    double residual = p.Y - root.Y - y;
                    power[k] += residual * residual;
                }
            }
            for (int k = 1; k < filters.Length; ++k)
                Check(power[k] < power[k - 1], "More stabilization reduces rider motion at every tested cadence");
            double ratio = Math.Sqrt(power[^1] / power[0]);
            Check(ratio < (hz < 1 ? .39 : .14), "Rider motion suppressed without delaying climbs or dives");
            if (fps == 60)
                Console.WriteLine($"Rider bob {hz:F1} Hz, RMS remaining at 0/25/50/75/100%: " +
                    string.Join(", ", power.Select(v => $"{Math.Sqrt(v / power[0]) * 100:F1}%")));
        }

        TestLateralMountStability();

        var anchor = new ShoulderMountAnchor();
        Vector3 Read(uint frame, float height, float? seat, nint mount = 1, float percent = 100) =>
            anchor.Resolve(frame, 1f / 60, mount, true, new(0, height, 0),
                seat is float h ? new Vector3(0, height + h + .12f, 0) : null, new(0, height - 1, 0), percent);
        for (uint i = 0; i < 60; ++i) Read(i, 0, 2);
        var raised = Read(60, 10, 2.5f);
        Check(MathF.Abs(raised.Y - 12) < .001f && raised == Read(60, 10, 2.5f), "Same-frame query does not advance stabilization twice");
        Check(Near(Read(61, 7, null).Y, raised.Y - 3), "A briefly missing rider still follows altitude");
        for (uint i = 62; i < 390; ++i) Read(i, 7, 3);
        Check(MathF.Abs(Read(390, 7, 3).Y - 10) < .001f, "A lasting change of riding position settles at the new height");
        for (uint i = 391; i < 406; ++i) Read(i, 7, 1, 2);
        Check(Near(Read(406, 7, 1, 2).Y, 8), "A new mount gets its own saddle height without old history");
        for (uint i = 407; i < 460; ++i) Read(i, 7, null, 2);
        Check(Near(Read(460, 7, null, 2).Y, 6), "Long pose loss releases the filtered anchor");
        for (uint i = 461; i < 490; ++i) Read(i, 7, 4, 2);
        Check(Near(Read(490, 7, 4, 2).Y, 11), "Reacquired pose does not reuse the last seat");
    }

    private static void TestLateralMountStability()
    {
        foreach (int fps in new[] { 30, 60, 144 })
        {
            float dt = 1f / fps;
            var raw = new ShoulderMountAnchor();
            var stabilized = new ShoulderMountAnchor();
            var rigid = new ShoulderMountAnchor();
            var rigidFiltered = new ShoulderMountAnchor();
            double inputPower = 0, remainingPower = 0;
            for (uint i = 0; i < fps * 10; i++)
            {
                var t = i * dt;
                float yaw = MathF.IEEERemainder(t * 3.2f, MathF.Tau);
                var (sin, cos) = MathF.SinCos(yaw);
                var right = new Vector3(cos, 0, -sin);
                var forward = new Vector3(sin, 0, cos);
                var root = new Vector3(10 * cos, 8 * MathF.Sin(4 * t), 10 * sin);
                var head = root + forward * (5 + .3f * MathF.Sin(9 * t)) + right * .75f + Vector3.UnitY * 2;
                var native = root + Vector3.UnitY;
                var a = rigid.Resolve(i, dt, 1, true, root, head, native);
                var b = rigidFiltered.Resolve(i, dt, 1, true, root, head, native, 0, 100, yaw);
                Check(Vector3.Distance(a, b) < .0001f, "Fast turns and forward motion of a long saddle are not side sway");
                var swaying = head + right * (.27f * MathF.Sin(MathF.Tau * t));
                var ordinary = raw.Resolve(i, dt, 1, true, root, swaying, native);
                var filtered = stabilized.Resolve(i, dt, 1, true, root, swaying, native, 0, 100, yaw);
                Check(ordinary.Y == filtered.Y && MathF.Abs(Vector3.Dot(ordinary - filtered, forward)) < .0001f,
                    "Lateral stabilization never changes height or pulls forward during rapid yaw");
                Check(filtered == stabilized.Resolve(i, dt, 1, true, root, swaying, native, 0, 100, yaw),
                    "Duplicate mounted camera queries preserve the offset");
                if (t < 4) continue;
                inputPower += MathF.Pow(Vector3.Dot(ordinary - a, right), 2);
                remainingPower += MathF.Pow(Vector3.Dot(filtered - a, right), 2);
            }
            var ratio = Math.Sqrt(remainingPower / inputPower);
            Check(inputPower > 1 && ratio < .2, "Side sway reduced on a long turning mount");
            if (fps == 60) Console.WriteLine($"Lateral 1 Hz at full strength during turns, RMS remaining: {ratio * 100:F1}%");
            var newHead = new Vector3(0, 4, 1);
            for (uint i = 0; i < fps; ++i)
                Check(stabilized.Resolve(i, dt, 2, true, Vector3.Zero, newHead, Vector3.Zero, 100, 100, MathF.PI / 2) ==
                    raw.Resolve(i, dt, 2, true, Vector3.Zero, newHead, Vector3.Zero),
                    "New mounts never inherit the old lateral correction");
        }
    }
}
