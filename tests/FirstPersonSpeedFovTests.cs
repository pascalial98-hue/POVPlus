using System.Numerics;
using PovPlus;

internal static partial class Program
{
    private static void TestFirstPersonSpeedFov()
    {
        const float baseFov = 0.75f, nativeExtra = 0.02f;

        foreach (var fps in new[] { 30, 60, 144 })
        {
            var effect = new FirstPersonSpeedFov();
            var eye = Vector3.Zero;
            var actual = nativeExtra;
            var dt = 1f / fps;

            float Travel(float speed, bool riding = false, bool boosted = false, float limit = 20)
            {
                for (var frame = 0; frame < fps * 3; frame++)
                {
                    eye.Z += speed * dt;
                    effect.Update(eye, dt, riding, boosted, limit);
                    effect.Apply(ref actual, baseFov);
                }
                return actual - nativeExtra;
            }

            Check(Travel(0, boosted: true) == 0 && Travel(2.4f, boosted: true) == 0 && Travel(6, boosted: true) == 0 && Travel(6.6f) == 0,
                "Idle, walking, ordinary running and unbuffed travel add no FOV");
            var faster = Travel(6.6f, boosted: true);
            var sprint = Travel(7.8f, boosted: true);
            Check(faster > 0.045f && sprint > faster && MathF.Abs(sprint - MathF.PI / 9) < 0.001f,
                "FOV grows from the first speed boost up to the configured cap without accumulating");
            Check(Travel(6) == 0 && Travel(0) == 0 && Travel(9.5f, true) == 0 && Travel(18, true) > 0.34f,
                "Lens returns to baseline at normal pace while mounted and on foot");
            var external = 0.05f;
            actual = external;
            effect.Apply(ref actual, baseFov);
            effect.Restore(ref actual);
            Check(actual == external, "Leaving first person restores the latest external lens contribution");
            actual = nativeExtra;
            Check(Travel(8, boosted: true, limit: 0) == 0, "Zero slider disables speed widening");
            Check(Travel(8, boosted: true) > 0.34f, "Speed effect can restart after reset");
            effect.Apply(ref actual, 169f * MathF.PI / 180);
            Check(actual == nativeExtra, "Boost cannot push an already wide base lens beyond its limit");
        }
    }
}
