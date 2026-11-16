using System;
using System.Diagnostics;
namespace Dreamy.Tutorial
{
    public interface ITutorialEvents { event Action<TutorialEvent> EventRaised; }
    public enum TutorialEventKind
    {
        FlowStarted, StepEntered, WaitingStarted, WaitingEnded, CompletionReceived,
        StepCompleted, FlowCompleted, FlowSkipped, Suspended, Resumed, SaveFailed, SaveRetried
    }
    public enum TutorialErrorCode { None, PersistenceFailed, MigrationRequired }
    public sealed class TutorialEvent
    {
        public TutorialEventKind Kind { get; }
        public string CatalogId { get; }
        public int Revision { get; }
        public Guid SessionId { get; }
        public Guid OperationId { get; }
        public string FlowId { get; }
        public string StepId { get; }
        public double TimestampSeconds { get; }
        public TutorialEvent(TutorialEventKind kind, string catalogId, int revision, Guid sessionId,
            Guid operationId, string flowId, string stepId, double timestampSeconds)
        { Kind = kind; CatalogId = catalogId; Revision = revision; SessionId = sessionId;
          OperationId = operationId; FlowId = flowId; StepId = stepId; TimestampSeconds = timestampSeconds; }
    }
    public sealed class TutorialModelOptions
    {
        public Func<double> Clock { get; set; } = () => (double)Stopwatch.GetTimestamp() / Stopwatch.Frequency;
        // Technical diagnostics only. Failures in this callback are isolated as well.
        public Action<Exception> ObserverFailed { get; set; }
    }
}
