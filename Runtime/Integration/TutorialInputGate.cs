using System;
using System.Collections.Generic;
namespace Dreamy.Tutorial
{
    // Shared by tutorial and other modal owners. The host maps scopes to its actual input backend.
    public sealed class TutorialInputGate
    {
        private readonly Dictionary<string, int> counts = new(StringComparer.Ordinal);
        private readonly Action<Exception> observerFailed;
        public event Action<string, bool> Changed;
        public TutorialInputGate(Action<Exception> observerFailed = null) { this.observerFailed = observerFailed; }
        public bool IsBlocked(string scope) => scope != null && counts.TryGetValue(scope, out int count) && count > 0;
        public IDisposable Acquire(string scope)
        {
            if (string.IsNullOrWhiteSpace(scope)) throw new ArgumentException("Input scope is required.", nameof(scope));
            counts.TryGetValue(scope, out int count); counts[scope] = count + 1;
            if (count == 0) Notify(scope, true);
            return new Lease(this, scope);
        }
        private void Release(string scope)
        {
            if (!counts.TryGetValue(scope, out int count)) return;
            if (count > 1) counts[scope] = count - 1;
            else { counts.Remove(scope); Notify(scope, false); }
        }
        private void Notify(string scope, bool blocked)
        {
            if (Changed == null) return;
            foreach (Action<string, bool> callback in Changed.GetInvocationList())
                try { callback(scope, blocked); }
                catch (Exception exception) { try { observerFailed?.Invoke(exception); } catch { } }
        }
        private sealed class Lease : IDisposable
        {
            private TutorialInputGate owner; private readonly string scope;
            public Lease(TutorialInputGate owner, string scope) { this.owner = owner; this.scope = scope; }
            public void Dispose() { var value = owner; owner = null; value?.Release(scope); }
        }
    }
    public sealed class TutorialInputBinding : IDisposable
    {
        private readonly ITutorialService service;
        private readonly TutorialInputGate gate;
        private readonly Func<TutorialState, IEnumerable<string>> policy;
        private readonly Dictionary<string, IDisposable> leases = new(StringComparer.Ordinal);
        private bool disposed;
        public TutorialInputBinding(ITutorialService service, TutorialInputGate gate,
            Func<TutorialState, IEnumerable<string>> policy = null)
        {
            this.service = service ?? throw new ArgumentNullException(nameof(service));
            this.gate = gate ?? throw new ArgumentNullException(nameof(gate));
            this.policy = policy ?? (state => state.Status == TutorialStatus.ActiveStep && !state.CanRetry
                ? state.Step?.BlockedInputScopes : null);
            service.StateChanged += Refresh;
            try { Refresh(); } catch { Dispose(); throw; }
        }
        public void Refresh()
        {
            if (disposed) return;
            try
            {
                var desired = new HashSet<string>(policy(service.GetState()) ?? Array.Empty<string>(), StringComparer.Ordinal);
                foreach (var scope in desired)
                    if (string.IsNullOrWhiteSpace(scope)) throw new InvalidOperationException("Input policy returned an empty scope.");
                foreach (var scope in new List<string>(leases.Keys))
                    if (!desired.Contains(scope) && leases.TryGetValue(scope, out var existing))
                    { leases.Remove(scope); existing.Dispose(); }
                foreach (var scope in desired)
                {
                    if (disposed) break;
                    if (leases.ContainsKey(scope)) continue;
                    var acquired = gate.Acquire(scope);
                    if (disposed) acquired.Dispose();
                    else leases[scope] = acquired;
                }
            }
            catch { ReleaseAll(); throw; }
        }
        private void ReleaseAll()
        { var snapshot = new List<IDisposable>(leases.Values); leases.Clear(); foreach (var lease in snapshot) lease.Dispose(); }
        public void Dispose()
        { if (disposed) return; disposed = true; service.StateChanged -= Refresh; ReleaseAll(); }
    }
}
