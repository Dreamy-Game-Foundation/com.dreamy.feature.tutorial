using System;
using Dreamy.Tutorial;
namespace Dreamy.Feature.Tutorial.Integration
{
    // Small host-owned integrations: no game-specific queries are added to TutorialModel.
    public static class TutorialGenreExamples
    {
        public static TutorialScenarioSession Puzzle(ITutorialService service, Func<bool> placementConfirmed, TutorialInputGate gate) =>
            new(service, "puzzle", "piece.placed", TutorialCondition.FromPredicate(placementConfirmed), gate);
        public static TutorialScenarioSession Action(ITutorialService service, Func<bool> moved, TutorialInputGate gate)
        {
            var hits = new TutorialCountCondition(2);
            return new TutorialScenarioSession(service, "action", "practice.confirmed",
                TutorialCondition.All(TutorialCondition.FromPredicate(moved), hits), gate, hits);
        }
        public static TutorialScenarioSession Idle(ITutorialService service, Func<bool> upgradeOwned, Func<bool> productionReached, TutorialInputGate gate) =>
            new(service, "idle", "production.reached", TutorialCondition.All(
                TutorialCondition.FromPredicate(upgradeOwned), TutorialCondition.FromPredicate(productionReached)), gate);
        public static TutorialScenarioSession Simulation(ITutorialService service, Func<bool> buildingConfirmed, TutorialInputGate gate) =>
            new(service, "simulation", "building.placed", TutorialCondition.FromPredicate(buildingConfirmed), gate);
    }
    public sealed class TutorialScenarioSession : IDisposable
    {
        private readonly ITutorialService service;
        private readonly TutorialConditionBinding completion;
        private readonly TutorialInputBinding input;
        private readonly TutorialCountCondition counter;
        internal TutorialScenarioSession(ITutorialService service, string flowId, string signal,
            ITutorialCondition condition, TutorialInputGate gate, TutorialCountCondition counter = null)
        {
            this.service = service ?? throw new ArgumentNullException(nameof(service));
            if (condition == null) throw new ArgumentNullException(nameof(condition));
            if (gate == null) throw new ArgumentNullException(nameof(gate));
            var result = service.TryStart(flowId);
            if (result != TutorialResult.Started && result != TutorialResult.AlreadyActive)
                throw new InvalidOperationException("Cannot start scenario: " + result);
            completion = new TutorialConditionBinding(service, signal, condition); this.counter = counter;
            try { input = new TutorialInputBinding(service, gate); }
            catch { completion.Dispose(); throw; }
        }
        // Call only for a gameplay-confirmed occurrence; a stale session never counts for a new token.
        public void RecordConfirmedOccurrence()
        { if (completion.IsCurrent && service.GetState().Status == TutorialStatus.ActiveStep) counter?.Record(); }
        public TutorialResult Tick() => completion.Tick();
        public void Dispose() { completion.Dispose(); input.Dispose(); }
    }
}
