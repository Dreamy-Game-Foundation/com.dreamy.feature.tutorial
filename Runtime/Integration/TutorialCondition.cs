using System;
using System.Linq;
namespace Dreamy.Tutorial
{
    public interface ITutorialCondition { bool IsSatisfied { get; } }
    public static class TutorialCondition
    {
        private sealed class Predicate : ITutorialCondition
        {
            private readonly Func<bool> evaluate;
            public Predicate(Func<bool> evaluate) { this.evaluate = evaluate; }
            public bool IsSatisfied => evaluate();
        }
        public static ITutorialCondition FromPredicate(Func<bool> evaluate) =>
            new Predicate(evaluate ?? throw new ArgumentNullException(nameof(evaluate)));
        public static ITutorialCondition All(params ITutorialCondition[] conditions) => Combine(conditions, true);
        public static ITutorialCondition Any(params ITutorialCondition[] conditions) => Combine(conditions, false);
        private static ITutorialCondition Combine(ITutorialCondition[] conditions, bool all)
        {
            if (conditions == null || conditions.Length == 0 || conditions.Any(c => c == null))
                throw new ArgumentException("At least one non-null condition is required.", nameof(conditions));
            var copy = (ITutorialCondition[])conditions.Clone();
            return FromPredicate(() => all ? copy.All(c => c.IsSatisfied) : copy.Any(c => c.IsSatisfied));
        }
    }
    // Create a new counter for each step/session; transient occurrences are not persisted.
    public sealed class TutorialCountCondition : ITutorialCondition
    {
        private readonly int required;
        public int Count { get; private set; }
        public bool IsSatisfied => Count >= required;
        public TutorialCountCondition(int required)
        { if (required < 1) throw new ArgumentOutOfRangeException(nameof(required)); this.required = required; }
        public void Record()
        { if (Count < required) Count++; }
    }
    public sealed class TutorialConditionBinding : IDisposable
    {
        private readonly TutorialSignalHandle signal;
        private readonly ITutorialCondition condition;
        public bool IsCurrent => signal.IsCurrent;
        public TutorialConditionBinding(ITutorialService service, string key, ITutorialCondition condition)
        { signal = new TutorialSignalHandle(service, key); this.condition = condition ?? throw new ArgumentNullException(nameof(condition)); }
        // Host ticks after gameplay/target readiness. Never mutate the service from StateChanged.
        public TutorialResult Tick() => signal.IsCurrent && condition.IsSatisfied ? signal.ReportSuccess() : TutorialResult.NotActive;
        public void Dispose() => signal.Dispose();
    }
}
