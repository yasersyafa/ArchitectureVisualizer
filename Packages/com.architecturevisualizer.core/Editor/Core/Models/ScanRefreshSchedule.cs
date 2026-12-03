namespace ArchitectureVisualizer.Core.Models
{
    public sealed class ScanRefreshSchedule
    {
        private const double DebounceSeconds = 0.75;
        private double _due = double.PositiveInfinity;
        public bool IsPending => !double.IsPositiveInfinity(_due);

        public void Queue(double now) => _due = now + DebounceSeconds;

        public void Clear() => _due = double.PositiveInfinity;

        public bool TryTake(double now, bool blocked)
        {
            if (blocked || now < _due)
                return false;
            Clear();
            return true;
        }
    }
}
