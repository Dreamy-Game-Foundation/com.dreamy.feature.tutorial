using System;
namespace Dreamy.Tutorial
{
    public sealed class TutorialState
    {
        public string FlowId { get; }
        public TutorialStepDefinition Step { get; }
        public TutorialStatus Status { get; }
        public Guid StepToken { get; }
        public bool AllowSkip { get; }
        public string Error { get; }
        public TutorialPendingOperation PendingOperation { get; }
        public TutorialErrorCode ErrorCode { get; }
        public bool CanRetry => PendingOperation != null;
        public TutorialState(string flowId, TutorialStepDefinition step, TutorialStatus status,
            Guid token, bool allowSkip, string error = null)
            : this(flowId, step, status, token, allowSkip, error, null, TutorialErrorCode.None) { }
        public TutorialState(string flowId, TutorialStepDefinition step, TutorialStatus status,
            Guid token, bool allowSkip, string error, TutorialPendingOperation pendingOperation, TutorialErrorCode errorCode)
        {
            FlowId = flowId; Step = step; Status = status; StepToken = token; AllowSkip = allowSkip; Error = error;
            PendingOperation = pendingOperation; ErrorCode = errorCode;
        }
    }
}
