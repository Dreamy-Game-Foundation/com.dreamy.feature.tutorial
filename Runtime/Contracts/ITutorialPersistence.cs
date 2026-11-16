using System;
namespace Dreamy.Tutorial
{
    // Optional capability; existing ITutorialService implementations remain source compatible.
    public interface ITutorialPersistence
    {
        TutorialPendingOperation PendingOperation { get; }
        TutorialResult RetryPending(Guid operationId);
    }
    public enum TutorialOperationKind { Start, Advance, Skip }
    public sealed class TutorialPendingOperation
    {
        public Guid Id { get; }
        public TutorialOperationKind Kind { get; }
        public string FlowId { get; }
        public string StepId { get; }
        public string NextStepId { get; }
        public TutorialPendingOperation(Guid id, TutorialOperationKind kind, string flowId, string stepId, string nextStepId)
        { Id = id; Kind = kind; FlowId = flowId; StepId = stepId; NextStepId = nextStepId; }
    }
}
