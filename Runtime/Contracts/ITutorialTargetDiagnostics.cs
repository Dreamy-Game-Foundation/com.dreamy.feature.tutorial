namespace Dreamy.Tutorial
{
    // Optional machine-readable reason supplied by custom adapters; never user-facing text.
    public interface ITutorialTargetDiagnostics { string UnavailableReason { get; } }
    public sealed class TutorialTargetIssue
    {
        public string TargetId { get; }
        public string ReasonCode { get; }
        public TutorialTargetIssue(string targetId, string reasonCode) { TargetId = targetId; ReasonCode = reasonCode; }
    }
}
