using System;
namespace Dreamy.Tutorial
{
    // Capture before starting an action; report only after gameplay confirms success.
    public sealed class TutorialSignalHandle : IDisposable
    {
        private readonly ITutorialService service;
        private readonly Guid token;
        private readonly string key;
        private bool submitted, disposed;
        public Guid StepToken => token;
        public bool IsCurrent => !disposed && !submitted && token != Guid.Empty && service.GetState().StepToken == token;
        public TutorialSignalHandle(ITutorialService service, string key)
        {
            this.service = service ?? throw new ArgumentNullException(nameof(service));
            if (string.IsNullOrWhiteSpace(key)) throw new ArgumentException("Signal key is required.", nameof(key));
            var state = service.GetState();
            if (state.Step == null || state.Step.CompletionMode != TutorialCompletionMode.HostSignal || state.Step.SignalKey != key)
                throw new InvalidOperationException("Capture a signal handle for the current HostSignal step.");
            token = state.StepToken; this.key = key;
        }
        public TutorialResult ReportSuccess()
        {
            if (disposed || submitted) return TutorialResult.NotActive;
            var result = service.ReportSignal(key, token);
            if (result == TutorialResult.SaveFailed || result == TutorialResult.Advanced || result == TutorialResult.Completed)
                submitted = true; // Persistence retry belongs to the model, not this gameplay action.
            return result;
        }
        public void Dispose() => disposed = true;
    }
}
