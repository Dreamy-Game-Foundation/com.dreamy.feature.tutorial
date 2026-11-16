# Tutorial 0.3: cross-genre integration

The engine-independent model is shared across games. Games own gameplay queries, scene/spawn, localization, actual input handling and analytics vendors. The existing `ITutorialService`, target, resolver and view interfaces remain unchanged. New interfaces are optional capabilities; an old custom service can still bind but does not automatically gain model-owned persistence recovery.

## Composition and ownership

Use one model per save key/player context and one active presenter per model. `TutorialModel` implements `ITutorialPresentationOwnership`; a second presenter fails before it can drive target readiness. The controller disposes the presenter on disable/pause and recreates it on reopen. A factory must create a presenter with the controller's service. Root teardown disposes host bridges/input bindings/observers and unregisters the installed service.

Config owns authored flow/step IDs and keys. Model owns runtime state and durable checkpoints. Presenter owns only rendering, target bindings and transient waiting timing. Game owns action authority. Runtime assemblies remain free of UnityEngine/UnityEditor; adapters and the Editor window are separate.

## Pending persistence and retry

`TutorialModel` implements `ITutorialPersistence`. A valid start/advance/skip creates one immutable operation identity and candidate checkpoint. On a save failure, `PendingOperation` and `TutorialState.CanRetry` remain set; `ErrorCode` is `PersistenceFailed`. Invalid commands never replace it; starting another flow or skipping over a pending completion returns `Busy`.

```csharp
var persistence = (ITutorialPersistence)service;
Guid pendingId = persistence.PendingOperation.Id;
TutorialResult result = persistence.RetryPending(pendingId);
```

The provided presenter routes Retry to this capability, so it works after a new presenter is created. Resume creates a new step token while preserving the pending operation and error. Retry uses the captured operation ID, never a gameplay delegate. Retrying while suspended can commit the next checkpoint, but leaves the next step suspended. A stale operation ID cannot retry a newer operation.

For source compatibility, repeating the same valid start/advance command also retries that operation. New integrations should use operation identity. Legacy custom services without this capability retain presenter-local retry only; it cannot survive presenter disposal.

Pending data lives in the service's RAM. It survives UI/controller reopen with the same service, not process termination or model replacement. If a gameplay action cannot be repeated, the host must reconcile from its own saved gameplay state/action ID. There is no cross-service transaction or exactly-once guarantee.

The default overlay resolves `tutorial.save.failed` with `ResolveMessage`. Technical exception details remain in state/diagnostics, rather than requiring the card to show them. A failed start remains Idle, so the root must provide its own start-failure UI or retry using `ITutorialPersistence`; an active-step overlay is not created for a failed start.

## Safe gameplay callbacks and conditions

Capture before starting an action, then report only after gameplay confirms success:

```csharp
using var signal = new TutorialSignalHandle(service, "building.placed");
// Run and await the host's gameplay action, with host-owned cancellation.
// Only if gameplay succeeded:
TutorialResult result = signal.ReportSuccess();
```

A handle is bound to the current HostSignal key and StepToken. Success or SaveFailed consumes it; subsequent calls never replay gameplay or submit another completion. Disable/pause/resume changes the token, so rebuild the host bridge for the new token. Dispose/cancel outstanding actions at the host; a handle does not cancel arbitrary tasks.

For reusable goals, `ITutorialCondition` exposes a read-only satisfaction predicate. `TutorialCondition.FromPredicate`, `All`, `Any` and `TutorialCountCondition` compose host state:

```csharp
var hits = new TutorialCountCondition(2);
using var goal = new TutorialConditionBinding(service, "practice.confirmed",
    TutorialCondition.All(TutorialCondition.FromPredicate(() => movementConfirmed), hits));
// Host gameplay-confirmed hit callback for this captured session:
hits.Record();
// Host update, after presenter/target readiness:
goal.Tick();
```

Predicates evaluate current gameplay state and may already be true when the step opens. Counters are transient occurrences: create one per step/session and reconnect subscriptions when the token changes. If a count must survive reload, keep it in game save and expose it as a predicate. Do not evaluate/mutate the tutorial from `StateChanged`: commands are rejected as Busy inside notifications. Host Tick retries unsatisfied or not-yet-active conditions; after SaveFailed, retry persistence through the model.

## Input scopes and recovery

Optional step JSON:

```json
{
  "id": "practice",
  "messageKey": "tutorial.practice",
  "completionMode": "HostSignal",
  "signalKey": "practice.confirmed",
  "blockedInputScopes": ["player.special", "ui.other-shops"],
  "focusTargetIds": ["pickup"],
  "inputTargetIds": [],
  "waitingTimeoutSeconds": 8
}
```

`blockedInputScopes` defaults to empty, preserving existing catalogs. `TutorialInputGate` provides independent, idempotent `Acquire(scope)` leases. Share the gate with other modal owners; releasing tutorial's lease cannot unlock another owner's scope. The host observes `Changed` and maps scopes to its input backend. Connect the backend before acquiring leases, or query `IsBlocked` when attaching later.

Create/dispose `TutorialInputBinding(service, gate)` at the scene/root owner. Its default policy blocks configured scopes only during an ActiveStep without a pending save; waiting, suspend, completion, skip and save failure release them. A host can inject another state-to-scopes policy. Dispose on teardown. Host state changes that occur outside tutorial notifications require an explicit `Refresh()`. This is opt-in input integration; spotlight still only filters UI raycasts.

`waitingTimeoutSeconds` overrides host `TutorialWaitingOptions.TimeoutSeconds`; omitted uses host default, zero disables. Timeout remains a hint/recovery notification, never automatic completion. Use `TargetTimedOut` for telemetry and `RecoverRequested` for host fixture recovery. Capture/check token and own async cancellation before applying recovery results. Existing targets remain all required; optional markers belong to the host view until a concrete optional-target requirement is introduced.

## Progress, diagnostics and observability

- `ITutorialProgress.TryGetProgress` returns an immutable snapshot of the last committed checkpoint; it does not start or mutate a flow.
- `TutorialPresenter.GetDiagnostics()` / `TutorialController.GetDiagnostics()` returns state, missing/unavailable target IDs, optional adapter reason codes, waiting elapsed and timeout status. Lists are copied. No presenter means the controller returns null; `Service.GetState()` is still available.
- Custom targets may implement `ITutorialTargetDiagnostics.UnavailableReason`; generic fallback codes are `target.missing` and `target.unavailable`.
- `ITutorialEvents.EventRaised` reports flow/step entry, readiness waiting, completion received, checkpoint committed, skip, suspend/resume and save failure/retry. Each event carries catalog/revision, session/operation correlation and monotonic timestamp. Compute durations by matching lifecycle events; waiting timeout is a presenter-level `TutorialWaitingOptions.TargetTimedOut` callback.
- `CompletionReceived` is gameplay acceptance; `StepCompleted`/`FlowCompleted` mean persistence succeeded. Count the latter for completion analytics. Retry does not duplicate committed completion.
- Pass `TutorialModelOptions.ObserverFailed` for technical logging and `Clock` for deterministic time. Subscriber failures are isolated; subscribers cannot reenter commands or block later observers. Unsubscribe vendor adapters at teardown. No PII or free-form gameplay payload is sent by the package.

## Authoring and migration

Open `Tools > Dreamy > Tutorial > Inspector and Catalog Preview`. Select a controller to inspect runtime state and a TextAsset to preview a JSON draft. The optional target scope audits a scene object or prefab subtree, including inactive targets. The window does not write catalogs/scenes/player saves.

`TutorialCatalogAudit.Inspect(catalog, messageKeyExists, targetKnown)` supports host localization and target lookups. Missing localization is an error when an authoritative lookup is supplied; absent targets are warnings because they may spawn or live in another scene. Structural validation errors identify the flow and step. The window leaves localization lookup to the host rather than assuming a localization package API.

Save schema remains version 1; pending runtime state is not serialized. Newer catalog revisions can resume by stable step ID; removed/renamed checkpoints require explicit `stepMigrations` to an existing step. A different catalog ID or a saved revision newer than the installed catalog returns MigrationRequired without overwriting the save. Completed/skipped flows remain terminal and progress of removed/other flows is retained. Do not silently reset save data to bypass migration; the host owns rollout/rollback migration.

## Cross-genre consumers and verification

Import the updated Tutorial Feature sample once, replacing/migrating the old imported copy rather than creating duplicate assemblies. `Config/crossGenreCatalog.json` is separate from the default catalog; do not place both at the same Resources/DataConfig key. Load it explicitly for these examples and use a separate sample save key.

`TutorialGenreExamples` exposes host-owned puzzle placement, action movement + two confirmed hits, idle upgrade + production predicate, and simulation building placement sessions. They share the same model/presenter/input/condition contracts. `TutorialScenarioSession` is disposable; its occurrence callback is token scoped. These are executable integration examples and tests, not four finished games or newly authored UI scenes.

Sample tests exercise the four genres, reload, stale sessions, retry after reopen, and dynamic-target loss for puzzle/simulation. Runtime tests cover idempotency, observer failures, multiple input owners, legacy checkpoint migration and target physics scenes. Use the isolated consumer verifier to import the fresh sample without changing the host's older sample snapshot.

Declared minimum Unity 6000.0 still requires separate verification; current receipts are Linux Editor 6000.4.12f1. Player/device, platform input backends and a game's own view/analytics require host verification. Branching graphs, concurrent flows, persistent condition counters and cross-service transactions remain future capabilities requiring concrete consumers and explicit arbitration/migration rules.
