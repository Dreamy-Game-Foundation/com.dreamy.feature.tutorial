using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using NUnit.Framework;
namespace Dreamy.Tutorial.Tests
{
    public sealed class TutorialBridgeTests
    {
        internal static TutorialCatalogConfig Catalog(string extra = "") => JsonConvert.DeserializeObject<TutorialCatalogConfig>(
            "{\"catalogId\":\"bridges\",\"revision\":1,\"flows\":[{\"id\":\"flow\",\"steps\":[{\"id\":\"one\",\"messageKey\":\"one\",\"completionMode\":\"HostSignal\",\"signalKey\":\"done\"" + extra + "},{\"id\":\"two\",\"messageKey\":\"two\",\"completionMode\":\"HostSignal\",\"signalKey\":\"done\"}]}]}");
        [Test] public void SignalHandle_IsOneShotEvenWhenSaveFails_AndOldHandleCannotCompleteNextStep()
        {
            var store = new TutorialTestStore(); var model = new TutorialModel(Catalog(), store); model.TryStart("flow");
            using var signal = new TutorialSignalHandle(model, "done"); store.Fail = true;
            Assert.That(signal.ReportSuccess(), Is.EqualTo(TutorialResult.SaveFailed));
            Assert.That(signal.ReportSuccess(), Is.EqualTo(TutorialResult.NotActive));
            var id = model.PendingOperation.Id; store.Fail = false; model.RetryPending(id);
            Assert.That(signal.ReportSuccess(), Is.EqualTo(TutorialResult.NotActive));
            Assert.That(model.GetState().Step.Id, Is.EqualTo("two"));
        }
        [Test] public void StaleActionAfterResume_CannotCompleteNewSessionToken()
        {
            var model = new TutorialModel(Catalog(), new TutorialTestStore()); model.TryStart("flow");
            using var old = new TutorialSignalHandle(model, "done"); model.Suspend(); model.Resume();
            Assert.That(old.ReportSuccess(), Is.EqualTo(TutorialResult.InvalidToken));
            using var current = new TutorialSignalHandle(model, "done"); Assert.That(current.ReportSuccess(), Is.EqualTo(TutorialResult.Advanced));
        }
        [Test] public void ConditionBridge_EvaluatesExistingState_AndCombinesCountWithGameplayPredicate()
        {
            var model = new TutorialModel(Catalog(), new TutorialTestStore()); model.TryStart("flow");
            bool hitConfirmed = false; var count = new TutorialCountCondition(2);
            using var binding = new TutorialConditionBinding(model, "done",
                TutorialCondition.All(count, TutorialCondition.FromPredicate(() => hitConfirmed)));
            count.Record(); count.Record(); Assert.That(binding.Tick(), Is.EqualTo(TutorialResult.NotActive));
            hitConfirmed = true; Assert.That(binding.Tick(), Is.EqualTo(TutorialResult.Advanced));
            using var alreadyTrue = new TutorialConditionBinding(model, "done",
                TutorialCondition.Any(TutorialCondition.FromPredicate(() => false), TutorialCondition.FromPredicate(() => true)));
            Assert.That(alreadyTrue.Tick(), Is.EqualTo(TutorialResult.Completed));
        }
        [Test] public void DisposedConditionBinding_DoesNotEvaluateOrComplete()
        {
            var model = new TutorialModel(Catalog(), new TutorialTestStore()); model.TryStart("flow"); int evaluations = 0;
            var binding = new TutorialConditionBinding(model, "done", TutorialCondition.FromPredicate(() => { evaluations++; return true; }));
            binding.Dispose(); binding.Tick(); Assert.That(evaluations, Is.Zero);
        }
        [Test] public void InputGate_UsesIndependentIdempotentOwnerLeases()
        {
            var gate = new TutorialInputGate(); var changes = new List<bool>(); gate.Changed += (_, blocked) => changes.Add(blocked);
            var tutorial = gate.Acquire("player.attack"); var modal = gate.Acquire("player.attack");
            tutorial.Dispose(); tutorial.Dispose(); Assert.That(gate.IsBlocked("player.attack"), Is.True);
            modal.Dispose(); Assert.That(gate.IsBlocked("player.attack"), Is.False);
            Assert.That(changes, Is.EqualTo(new[] { true, false }));
        }
        [Test] public void InputBinding_ReleasesOnPendingSuspendAndDispose_WithoutUnlockingOtherOwner()
        {
            var store = new TutorialTestStore(); var model = new TutorialModel(Catalog(",\"blockedInputScopes\":[\"player.attack\"]"), store);
            var gate = new TutorialInputGate(); using var binding = new TutorialInputBinding(model, gate);
            model.TryStart("flow"); Assert.That(gate.IsBlocked("player.attack"), Is.True);
            model.Suspend(); Assert.That(gate.IsBlocked("player.attack"), Is.False); model.Resume();
            var other = gate.Acquire("player.attack"); store.Fail = true;
            model.ReportSignal("done", model.GetState().StepToken); Assert.That(gate.IsBlocked("player.attack"), Is.True);
            other.Dispose(); Assert.That(gate.IsBlocked("player.attack"), Is.False);
            store.Fail = false; model.RetryPending(model.PendingOperation.Id); binding.Dispose();
            Assert.That(gate.IsBlocked("player.attack"), Is.False);
        }
        [Test] public void InvalidInputPolicy_ReleasesItsLeases_AndObserverFailureCannotLeakGate()
        {
            int faults = 0; var gate = new TutorialInputGate(_ => faults++);
            gate.Changed += (_, _) => throw new Exception("backend failure");
            var model = new TutorialModel(Catalog(), new TutorialTestStore()); model.TryStart("flow");
            bool invalid = false; using var binding = new TutorialInputBinding(model, gate,
                _ => invalid ? new[] { "" } : new[] { "player.attack" });
            Assert.That(gate.IsBlocked("player.attack"), Is.True); invalid = true;
            Assert.Throws<InvalidOperationException>(() => binding.Refresh());
            Assert.That(gate.IsBlocked("player.attack"), Is.False); Assert.That(faults, Is.EqualTo(2));
        }
        [TestCase(",\"blockedInputScopes\":[\"a\",\"a\"]")]
        [TestCase(",\"waitingTimeoutSeconds\":-1")]
        public void InvalidExtensionConfig_ReportsStepLocation(string extra)
        {
            var error = Assert.Throws<Dreamy.DataConfig.DataConfigException>(() => Catalog(extra).Initialize("test"));
            Assert.That(error.Message, Does.Contain("one"));
        }
        [Test] public void InputBackendCanDisposeBindingDuringAcquire_WithoutLeakingLease()
        {
            var gate = new TutorialInputGate();
            var model = new TutorialModel(Catalog(",\"blockedInputScopes\":[\"player.attack\"]"), new TutorialTestStore());
            var binding = new TutorialInputBinding(model, gate);
            gate.Changed += (_, blocked) => { if (blocked) binding.Dispose(); };
            model.TryStart("flow"); Assert.That(gate.IsBlocked("player.attack"), Is.False);
        }
    }
}
