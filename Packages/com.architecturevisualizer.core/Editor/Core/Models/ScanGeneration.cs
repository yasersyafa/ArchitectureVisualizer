using System;
using System.Threading;

namespace ArchitectureVisualizer.Core.Models
{
    // Accessed by the scan owner on its main thread. The worker only receives the token.
    public sealed class ScanGeneration
    {
        private CancellationTokenSource _current;

        public bool IsRunning => _current != null;

        // The caller owns and disposes the returned source after its worker settles.
        public CancellationTokenSource Begin()
        {
            Cancel();
            _current = new CancellationTokenSource();
            return _current;
        }

        public bool IsCurrent(CancellationTokenSource attempt) =>
            attempt != null && ReferenceEquals(_current, attempt) && !attempt.IsCancellationRequested;

        public bool Finish(CancellationTokenSource attempt)
        {
            if (!IsCurrent(attempt))
                return false;
            _current = null;
            return true;
        }

        public bool Cancel()
        {
            var attempt = _current;
            _current = null;
            attempt?.Cancel();
            return attempt != null;
        }
    }
}
