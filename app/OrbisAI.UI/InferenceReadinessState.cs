using System.Threading;

namespace OrbisAI.UI
{
    // A lock-free snapshot of whether a fully validated model is available.
    // UI status reads must never wait for the native inference lock, which is
    // held for the duration of generation.
    internal sealed class InferenceReadinessState
    {
        private int _ready;

        public bool IsReady
        {
            get { return Interlocked.CompareExchange(ref _ready, 0, 0) != 0; }
        }

        public void Set(bool ready)
        {
            Interlocked.Exchange(ref _ready, ready ? 1 : 0);
        }
    }
}
