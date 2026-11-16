namespace Dreamy.Tutorial
{
    public interface ITutorialProgress
    {
        bool TryGetProgress(string flowId, out TutorialProgressSnapshot progress);
    }
    public sealed class TutorialProgressSnapshot
    {
        public string FlowId { get; }
        public TutorialStatus Status { get; }
        public string NextStepId { get; }
        public int SavedRevision { get; }
        public TutorialProgressSnapshot(string flowId, TutorialStatus status, string nextStepId, int savedRevision)
        { FlowId = flowId; Status = status; NextStepId = nextStepId; SavedRevision = savedRevision; }
    }
}
