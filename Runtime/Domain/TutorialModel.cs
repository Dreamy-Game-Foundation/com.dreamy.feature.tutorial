using System;
using System.Collections.Generic;
using System.Linq;
using Dreamy.Datasave;
using Newtonsoft.Json;

namespace Dreamy.Tutorial
{
    public sealed class TutorialModel : ITutorialService, ITutorialPersistence, ITutorialProgress, ITutorialEvents, ITutorialPresentationOwnership
    {
        private readonly TutorialCatalogConfig catalog;
        private readonly IDatasaveService datasave;
        private readonly string saveKey;
        private readonly Func<double> clock;
        private readonly Action<Exception> observerFailed;
        private TutorialSaveData save;
        private TutorialFlowDefinition flow;
        private TutorialStepDefinition step;
        private TutorialStatus status;
        private Guid token, sessionId;
        private bool busy, wasActive;
        private string error;
        private TutorialErrorCode errorCode;
        private PendingTransition pending;
        private object presentationOwner;
        public bool TryAcquirePresentation(object owner)
        {
            if (owner == null) throw new ArgumentNullException(nameof(owner));
            if (presentationOwner != null && !ReferenceEquals(presentationOwner, owner)) return false;
            presentationOwner = owner; return true;
        }
        public void ReleasePresentation(object owner)
        { if (ReferenceEquals(presentationOwner, owner)) presentationOwner = null; }
        private sealed class PendingTransition
        {
            public TutorialPendingOperation Info;
            public TutorialFlowDefinition Flow;
            public TutorialStepDefinition Next;
            public TutorialStatus SavedStatus;
            public TutorialSaveData Candidate;
        }
        public event Action StateChanged;
        public event Action<TutorialEvent> EventRaised;
        public TutorialPendingOperation PendingOperation => pending?.Info;

        public TutorialModel(TutorialCatalogConfig catalog, IDatasaveService datasave, string saveKey = "tutorials")
            : this(catalog, datasave, saveKey, new TutorialModelOptions()) { }
        public TutorialModel(TutorialCatalogConfig catalog, IDatasaveService datasave, string saveKey, TutorialModelOptions options)
        {
            if (catalog == null) throw new ArgumentNullException(nameof(catalog));
            if (options == null || options.Clock == null) throw new ArgumentNullException(nameof(options));
            clock = options.Clock; observerFailed = options.ObserverFailed;
            this.catalog = JsonConvert.DeserializeObject<TutorialCatalogConfig>(JsonConvert.SerializeObject(catalog));
            this.catalog.Initialize("tutorialCatalog");
            this.datasave = datasave ?? throw new ArgumentNullException(nameof(datasave));
            this.saveKey = string.IsNullOrWhiteSpace(saveKey) ? throw new ArgumentException("Save key is required.") : saveKey;
            save = Clone(datasave.Load<TutorialSaveData>(saveKey));
            save.Flows ??= new Dictionary<string, TutorialFlowProgress>();
        }
        public TutorialState GetState() => new(flow?.Id, step, status, token, flow?.AllowSkip ?? false,
            error, PendingOperation, errorCode);

        public bool TryGetProgress(string flowId, out TutorialProgressSnapshot progress)
        {
            progress = null;
            if (string.IsNullOrWhiteSpace(flowId) || !save.Flows.TryGetValue(flowId, out var value) || value == null) return false;
            progress = new TutorialProgressSnapshot(flowId, value.Status, value.NextStepId, save.Revision); return true;
        }
        public TutorialResult TryStart(string flowId)
        {
            if (busy) return TutorialResult.Busy;
            if (pending != null)
                return pending.Info.Kind == TutorialOperationKind.Start && pending.Info.FlowId == flowId
                    ? RetryPending(pending.Info.Id) : TutorialResult.Busy;
            if (status == TutorialStatus.ActiveStep || status == TutorialStatus.WaitingForTarget || status == TutorialStatus.Suspended)
                return flow?.Id == flowId ? TutorialResult.AlreadyActive : TutorialResult.Busy;
            var nextFlow = catalog.Flows.FirstOrDefault(f => f.Id == flowId);
            if (nextFlow == null) return TutorialResult.InvalidFlow;
            if ((!string.IsNullOrEmpty(save.CatalogId) && save.CatalogId != catalog.CatalogId) || save.Revision > catalog.Revision)
                return MigrationError("Catalog identity changed or saved revision is newer than this catalog.");
            save.Flows.TryGetValue(flowId, out var progress);
            if (save.Flows.ContainsKey(flowId) && (progress == null ||
                (progress.Status != TutorialStatus.Suspended && progress.Status != TutorialStatus.Completed && progress.Status != TutorialStatus.Skipped)))
                return MigrationError("Saved flow progress is invalid; explicit recovery is required.");
            if (progress?.Status == TutorialStatus.Completed) return TutorialResult.AlreadyCompleted;
            if (progress?.Status == TutorialStatus.Skipped) return TutorialResult.AlreadySkipped;
            string id = progress?.NextStepId ?? nextFlow.Steps[0].Id;
            var nextStep = nextFlow.Steps.FirstOrDefault(s => s.Id == id);
            if (nextStep == null && nextFlow.StepMigrations.TryGetValue(id, out string migrated))
                nextStep = nextFlow.Steps.First(s => s.Id == migrated);
            if (nextStep == null)
            {
                flow = nextFlow; step = null; token = Guid.Empty; status = TutorialStatus.Suspended;
                return MigrationError($"Checkpoint step '{id}' requires an explicit migration.");
            }
            sessionId = Guid.NewGuid();
            return Begin(TutorialOperationKind.Start, nextFlow, nextStep, TutorialStatus.Suspended);
        }
        private TutorialResult MigrationError(string message)
        {
            error = message; errorCode = TutorialErrorCode.MigrationRequired; Publish(); return TutorialResult.MigrationRequired;
        }
        public TutorialResult TryAdvance(Guid stepToken) => CompleteStep(stepToken, TutorialCompletionMode.Next, null);
        public TutorialResult ReportTargetClick(string targetId, Guid stepToken) => CompleteStep(stepToken, TutorialCompletionMode.TargetClick, targetId);
        public TutorialResult ReportSignal(string signalKey, Guid stepToken) => CompleteStep(stepToken, TutorialCompletionMode.HostSignal, signalKey);
        private TutorialResult CompleteStep(Guid stepToken, TutorialCompletionMode mode, string key)
        {
            if (busy) return TutorialResult.Busy;
            if (stepToken == Guid.Empty || stepToken != token) return TutorialResult.InvalidToken;
            if (step == null || (status != TutorialStatus.ActiveStep &&
                !(mode == TutorialCompletionMode.HostSignal && status == TutorialStatus.WaitingForTarget && wasActive)))
                return TutorialResult.NotActive;
            if (step.CompletionMode != mode || (mode == TutorialCompletionMode.TargetClick && step.TargetId != key) ||
                (mode == TutorialCompletionMode.HostSignal && step.SignalKey != key)) return TutorialResult.InvalidAction;
            // Preserve the legacy repeat-command retry path, without accepting a different operation.
            if (pending != null) return pending.Info.Kind == TutorialOperationKind.Advance
                ? RetryPending(pending.Info.Id) : TutorialResult.Busy;
            int index = flow.Steps.ToList().FindIndex(s => s.Id == step.Id);
            var next = index + 1 < flow.Steps.Count ? flow.Steps[index + 1] : null;
            return Begin(TutorialOperationKind.Advance, flow, next, next == null ? TutorialStatus.Completed : TutorialStatus.Suspended);
        }
        public TutorialResult SetTargetAvailable(Guid stepToken, bool available)
        {
            if (busy) return TutorialResult.Busy;
            if (stepToken == Guid.Empty || stepToken != token) return TutorialResult.InvalidToken;
            if (step == null || status == TutorialStatus.Suspended) return TutorialResult.NotActive;
            var nextStatus = !step.RequiresTargets || available ? TutorialStatus.ActiveStep : TutorialStatus.WaitingForTarget;
            if (nextStatus == TutorialStatus.ActiveStep) wasActive = true;
            if (status != nextStatus)
            { status = nextStatus; Emit(status == TutorialStatus.WaitingForTarget ? TutorialEventKind.WaitingStarted : TutorialEventKind.WaitingEnded); Publish(); }
            return TutorialResult.Updated;
        }
        public TutorialResult Suspend()
        {
            if (busy) return TutorialResult.Busy;
            if (status != TutorialStatus.ActiveStep && status != TutorialStatus.WaitingForTarget) return TutorialResult.NotActive;
            if (status == TutorialStatus.WaitingForTarget) Emit(TutorialEventKind.WaitingEnded);
            status = TutorialStatus.Suspended; token = Guid.Empty; Emit(TutorialEventKind.Suspended); Publish(); return TutorialResult.Suspended;
        }
        public TutorialResult Resume()
        {
            if (busy) return TutorialResult.Busy;
            if (status != TutorialStatus.Suspended) return TutorialResult.NotActive;
            if (step == null) return TutorialResult.MigrationRequired;
            Activate(step); Emit(TutorialEventKind.Resumed);
            if (status == TutorialStatus.WaitingForTarget) Emit(TutorialEventKind.WaitingStarted);
            Publish(); return TutorialResult.Resumed;
        }
        public TutorialResult TrySkip()
        {
            if (busy || pending != null) return TutorialResult.Busy;
            if (flow == null || (status != TutorialStatus.ActiveStep && status != TutorialStatus.WaitingForTarget && status != TutorialStatus.Suspended))
                return TutorialResult.NotActive;
            if (!flow.AllowSkip) return TutorialResult.SkipNotAllowed;
            return Begin(TutorialOperationKind.Skip, flow, null, TutorialStatus.Skipped);
        }
        private void Activate(TutorialStepDefinition definition)
        {
            step = definition; token = Guid.NewGuid();
            wasActive = !step.RequiresTargets;
            status = wasActive ? TutorialStatus.ActiveStep : TutorialStatus.WaitingForTarget;
        }
        private TutorialResult Begin(TutorialOperationKind kind, TutorialFlowDefinition definition,
            TutorialStepDefinition next, TutorialStatus savedStatus)
        {
            var candidate = Clone(save);
            candidate.CatalogId = catalog.CatalogId; candidate.Revision = catalog.Revision;
            candidate.Flows[definition.Id] = new TutorialFlowProgress { Status = savedStatus, NextStepId = next?.Id };
            pending = new PendingTransition { Info = new TutorialPendingOperation(Guid.NewGuid(), kind, definition.Id,
                kind == TutorialOperationKind.Start ? null : step?.Id, next?.Id), Flow = definition, Next = next,
                SavedStatus = savedStatus, Candidate = candidate };
            if (kind == TutorialOperationKind.Advance) Emit(TutorialEventKind.CompletionReceived, pending.Info);
            return Commit();
        }
        public TutorialResult RetryPending(Guid operationId)
        {
            if (busy) return TutorialResult.Busy;
            if (pending == null) return TutorialResult.NotActive;
            if (operationId == Guid.Empty || pending.Info.Id != operationId) return TutorialResult.InvalidToken;
            Emit(TutorialEventKind.SaveRetried, pending.Info); return Commit();
        }
        private TutorialResult Commit()
        {
            var operation = pending;
            busy = true;
            try
            {
                try { datasave.Save(Clone(operation.Candidate), saveKey); }
                catch (Exception exception)
                {
                    error = exception.Message; errorCode = TutorialErrorCode.PersistenceFailed;
                    Emit(TutorialEventKind.SaveFailed, operation.Info); Publish(); return TutorialResult.SaveFailed;
                }
                bool suspended = status == TutorialStatus.Suspended;
                if (status == TutorialStatus.WaitingForTarget) Emit(TutorialEventKind.WaitingEnded);
                save = operation.Candidate; pending = null; error = null; errorCode = TutorialErrorCode.None;
                flow = operation.Flow;
                if (operation.Next == null) { step = null; token = Guid.Empty; status = operation.SavedStatus; }
                else
                {
                    Activate(operation.Next);
                    if (suspended && operation.Info.Kind != TutorialOperationKind.Start)
                    { status = TutorialStatus.Suspended; token = Guid.Empty; }
                }
                if (operation.Info.Kind == TutorialOperationKind.Start) Emit(TutorialEventKind.FlowStarted, operation.Info);
                if (operation.Info.Kind == TutorialOperationKind.Advance) Emit(TutorialEventKind.StepCompleted, operation.Info);
                if (status == TutorialStatus.Completed) Emit(TutorialEventKind.FlowCompleted, operation.Info);
                else if (status == TutorialStatus.Skipped) Emit(TutorialEventKind.FlowSkipped, operation.Info);
                else
                {
                    Emit(TutorialEventKind.StepEntered);
                    if (status == TutorialStatus.WaitingForTarget) Emit(TutorialEventKind.WaitingStarted);
                }
                Publish();
                return operation.Info.Kind == TutorialOperationKind.Start ? TutorialResult.Started :
                    operation.Info.Kind == TutorialOperationKind.Skip ? TutorialResult.Skipped :
                    operation.Next == null ? TutorialResult.Completed : TutorialResult.Advanced;
            }
            finally { busy = false; }
        }
        private void Publish() => Notify(StateChanged, callback => ((Action)callback)());
        private void Emit(TutorialEventKind kind, TutorialPendingOperation operation = null)
        {
            bool previous = busy; busy = true;
            try
            {
                double timestamp = 0;
                try { timestamp = clock(); if (double.IsNaN(timestamp) || double.IsInfinity(timestamp)) timestamp = 0; }
                catch (Exception exception) { try { observerFailed?.Invoke(exception); } catch { } }
                var value = new TutorialEvent(kind, catalog.CatalogId, catalog.Revision, sessionId,
                    operation?.Id ?? Guid.Empty, operation?.FlowId ?? flow?.Id,
                    operation != null ? operation.StepId : step?.Id, timestamp);
                Notify(EventRaised, callback => ((Action<TutorialEvent>)callback)(value));
            }
            finally { busy = previous; }
        }
        // Subscribers cannot reenter commands or prevent checkpoint publication to other subscribers.
        private void Notify(Delegate subscribers, Action<Delegate> invoke)
        {
            bool previous = busy; busy = true;
            try
            {
                if (subscribers == null) return;
                foreach (var callback in subscribers.GetInvocationList())
                    try { invoke(callback); }
                    catch (Exception exception) { try { observerFailed?.Invoke(exception); } catch { /* Diagnostic sinks are non-authoritative. */ } }
            }
            finally { busy = previous; }
        }
        private static TutorialSaveData Clone(TutorialSaveData data) => data == null ? new() :
            JsonConvert.DeserializeObject<TutorialSaveData>(JsonConvert.SerializeObject(data));
    }
}
