using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
namespace Dreamy.Tutorial.Tests
{
    public sealed class TutorialPersistenceExtensionTests
    {
        private static TutorialModel Model(TutorialTestStore store) => new(TutorialModelTests.Catalog(), store);
        [Test] public void PendingOperation_SurvivesSuspendAndResume_AndRejectsStaleRetry()
        {
            var store = new TutorialTestStore(); var model = Model(store); model.TryStart("ui");
            var oldToken = model.GetState().StepToken; store.Fail = true;
            Assert.That(model.TryAdvance(oldToken), Is.EqualTo(TutorialResult.SaveFailed));
            var id = model.PendingOperation.Id;
            Assert.That(model.TrySkip(), Is.EqualTo(TutorialResult.Busy));
            Assert.That(model.TryStart("other"), Is.EqualTo(TutorialResult.Busy));
            Assert.That(model.RetryPending(Guid.NewGuid()), Is.EqualTo(TutorialResult.InvalidToken));
            model.Suspend(); model.Resume();
            Assert.That(model.GetState().StepToken, Is.Not.EqualTo(oldToken));
            Assert.That(model.GetState().ErrorCode, Is.EqualTo(TutorialErrorCode.PersistenceFailed));
            Assert.That(model.PendingOperation.Id, Is.EqualTo(id));
            store.Fail = false; Assert.That(model.RetryPending(id), Is.EqualTo(TutorialResult.Advanced));
            Assert.That(model.PendingOperation, Is.Null);
            Assert.That(model.RetryPending(id), Is.EqualTo(TutorialResult.NotActive));
            Assert.That(model.TryAdvance(oldToken), Is.EqualTo(TutorialResult.InvalidToken));
        }
        [Test] public void RetryWhileSuspended_CommitsWithoutOpeningNextStep()
        {
            var store = new TutorialTestStore(); var model = Model(store); model.TryStart("ui"); store.Fail = true;
            model.TryAdvance(model.GetState().StepToken); var id = model.PendingOperation.Id; model.Suspend();
            store.Fail = false; Assert.That(model.RetryPending(id), Is.EqualTo(TutorialResult.Advanced));
            Assert.That(model.GetState().Status, Is.EqualTo(TutorialStatus.Suspended));
            Assert.That(model.GetState().Step.Id, Is.EqualTo("click")); Assert.That(model.GetState().StepToken, Is.EqualTo(Guid.Empty));
        }
        [Test] public void FailedStartAndSkip_AreRetriedByOperationIdentity()
        {
            var store = new TutorialTestStore { Fail = true }; var model = Model(store);
            model.TryStart("ui"); var startId = model.PendingOperation.Id;
            Assert.That(model.PendingOperation.Kind, Is.EqualTo(TutorialOperationKind.Start));
            store.Fail = false; Assert.That(model.RetryPending(startId), Is.EqualTo(TutorialResult.Started));
            store.Fail = true; model.TrySkip(); var skipId = model.PendingOperation.Id;
            Assert.That(model.PendingOperation.Kind, Is.EqualTo(TutorialOperationKind.Skip));
            store.Fail = false; Assert.That(model.RetryPending(skipId), Is.EqualTo(TutorialResult.Skipped));
        }
        [Test] public void ObserverFailureAndReentry_DoNotInterruptCommit_OrDuplicateCompletion()
        {
            int faults = 0, received = 0; var reentry = new List<TutorialResult>(); var events = new List<TutorialEvent>(); double clock = 12;
            var store = new TutorialTestStore();
            var model = new TutorialModel(TutorialModelTests.Catalog(), store, "tutorials",
                new TutorialModelOptions { Clock = () => clock, ObserverFailed = _ => faults++ });
            model.StateChanged += () => throw new Exception("bad view");
            model.StateChanged += () => received++;
            model.EventRaised += _ => throw new Exception("bad analytics");
            model.EventRaised += e => { events.Add(e); reentry.Add(model.TrySkip()); };
            model.TryStart("other"); store.Fail = true; model.TryAdvance(model.GetState().StepToken);
            var id = model.PendingOperation.Id; store.Fail = false; model.RetryPending(id); model.RetryPending(id);
            Assert.That(model.GetState().Status, Is.EqualTo(TutorialStatus.Completed));
            Assert.That(reentry, Is.All.EqualTo(TutorialResult.Busy));
            Assert.That(faults, Is.GreaterThan(0)); Assert.That(received, Is.GreaterThan(0));
            Assert.That(events.Count(e => e.Kind == TutorialEventKind.CompletionReceived), Is.EqualTo(1));
            Assert.That(events.Count(e => e.Kind == TutorialEventKind.StepCompleted), Is.EqualTo(1));
            Assert.That(events.Count(e => e.Kind == TutorialEventKind.FlowCompleted), Is.EqualTo(1));
            Assert.That(events.Single(e => e.Kind == TutorialEventKind.StepCompleted).OperationId, Is.EqualTo(id));
            Assert.That(events.All(e => e.TimestampSeconds == clock), Is.True);
        }
        [Test] public void ProgressQuery_IsReadOnly_AndCatalogDowngradeDoesNotOverwriteSave()
        {
            var store = new TutorialTestStore();
            var newer = new TutorialModel(TutorialModelTests.Catalog(TutorialModelTests.Json.Replace("\"revision\":1", "\"revision\":2")), store);
            newer.TryStart("ui");
            var older = Model(store); Assert.That(older.TryStart("ui"), Is.EqualTo(TutorialResult.MigrationRequired));
            Assert.That(older.TryGetProgress("ui", out var progress), Is.True);
            Assert.That(progress.SavedRevision, Is.EqualTo(2));
            Assert.That(store.Load<TutorialSaveData>("tutorials").Revision, Is.EqualTo(2));
        }
        [Test] public void PresentationOwnership_IsExclusiveAndReleasable()
        {
            var model = Model(new TutorialTestStore()); var first = new object(); var second = new object();
            Assert.That(model.TryAcquirePresentation(first), Is.True);
            Assert.That(model.TryAcquirePresentation(second), Is.False); model.ReleasePresentation(second);
            Assert.That(model.TryAcquirePresentation(second), Is.False); model.ReleasePresentation(first);
            Assert.That(model.TryAcquirePresentation(second), Is.True);
        }
        [Test] public void FaultyTelemetryClockCannotInterruptPersistedCompletion()
        {
            var model = new TutorialModel(TutorialModelTests.Catalog(), new TutorialTestStore(), "tutorials",
                new TutorialModelOptions { Clock = () => throw new Exception("clock"), ObserverFailed = _ => throw new Exception("sink") });
            Assert.That(model.TryStart("other"), Is.EqualTo(TutorialResult.Started));
            Assert.That(model.TryAdvance(model.GetState().StepToken), Is.EqualTo(TutorialResult.Completed));
        }
    }
}
