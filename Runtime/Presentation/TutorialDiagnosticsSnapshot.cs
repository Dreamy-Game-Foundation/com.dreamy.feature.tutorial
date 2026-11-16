using System.Collections.Generic;
namespace Dreamy.Tutorial
{
    public sealed class TutorialDiagnosticsSnapshot
    {
        public TutorialState State { get; }
        public IReadOnlyList<string> UnavailableTargetIds { get; }
        public IReadOnlyList<TutorialTargetIssue> UnavailableTargets { get; }
        public double WaitingSeconds { get; }
        public bool TimedOut { get; }
        public TutorialDiagnosticsSnapshot(TutorialState state, IEnumerable<string> unavailableTargetIds,
            double waitingSeconds, bool timedOut)
            : this(state, unavailableTargetIds, waitingSeconds, timedOut, System.Array.Empty<TutorialTargetIssue>()) { }
        public TutorialDiagnosticsSnapshot(TutorialState state, IEnumerable<string> unavailableTargetIds,
            double waitingSeconds, bool timedOut, IEnumerable<TutorialTargetIssue> unavailableTargets)
        { State = state; UnavailableTargetIds = new List<string>(unavailableTargetIds).AsReadOnly();
          UnavailableTargets = new List<TutorialTargetIssue>(unavailableTargets).AsReadOnly();
          WaitingSeconds = waitingSeconds; TimedOut = timedOut; }
    }
}
