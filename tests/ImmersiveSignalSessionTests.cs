using PovPlus;

internal static partial class Program
{
    private sealed class FakeActionSource : IImmersiveSignalSource
    {
        internal int Polls, Pauses, Releases;
        internal bool Fault;
        public BlmSignalSnapshot Update()
        {
            Polls++;
            if (Fault) throw new InvalidOperationException("sample unavailable");
            return default(BlmSignalSnapshot) with { ActorId = 123, Frame = (uint)Polls };
        }
        public void Pause() => Pauses++;
        public void Dispose() => Releases++;
    }

    private static void TestImmersiveSignals()
    {
        foreach (var flags in Enumerable.Range(0, 32))
        {
            bool On(int bit) => (flags & bit) != 0;
            var mode = On(16) ? ImmersiveAlgorithmMode.BasePlusBlm : ImmersiveAlgorithmMode.BaseOnly;
            var expected = On(1) && On(16) && (On(8) || (On(2) && !On(4)));
            Check(ImmersiveSignalSession.Requested(On(1), On(2), On(4), On(8), mode) == expected,
                "Only usable views with combat feedback request the observer");
        }

        var source = new FakeActionSource();
        int created = 0, faults = 0;
        using var session = new ImmersiveSignalSession(() => { created++; return source; }, _ => faults++);
        session.Update(false, true);
        session.Update(true, false);
        Check(created == 0, "Never attach for disabled or suspended view");
        session.Update(true, true);
        Check(created == 1 && session.Current.ActorId == 123 && source.Polls == 1, "Sample on first active tick");
        session.Update(true, false);
        session.Update(true, false);
        Check(source.Pauses == 1 && source.Releases == 0 && session.Current.ActorId == 0, "Pause clears snapshot without hook churn");
        session.Update(true, true);
        Check(created == 1 && session.Current.Frame == 2, "Reuse after transient view change");
        source.Fault = true;
        session.Update(true, true);
        session.Update(true, true);
        Check(faults == 1 && session.Failed && source.Releases == 1 && source.Polls == 3 && session.Current.ActorId == 0,
            "Failed sampling clears stale events and never retries per frame");
        source.Fault = false;
        session.Update(false, true);
        session.Update(true, true);
        Check(!session.Failed && created == 2 && session.Current.Frame == 4, "Explicit reactivation retries");
        session.Update(false, true);
        session.Update(false, false);
        Check(source.Releases == 2 && session.Current.ActorId == 0, "Switching off unhooks exactly once");
        using var failed = new ImmersiveSignalSession(() => throw new InvalidOperationException(), _ => faults++);
        failed.Update(true, true);
        failed.Update(true, true);
        Check(failed.Failed && faults == 2 && failed.Current.ActorId == 0, "Hook factory failure is isolated");
    }
}
