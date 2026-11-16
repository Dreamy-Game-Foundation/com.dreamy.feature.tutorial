using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Dreamy.Datasave;
using Dreamy.Feature.Tutorial.Integration;
using Newtonsoft.Json;
using NUnit.Framework;
using UnityEngine;
namespace Dreamy.Tutorial.Sample.Tests
{
    public sealed class TutorialGenreExamplesTests
    {
        private sealed class Store : IDatasaveService
        {
            private readonly TutorialDemoMemorySave inner = new(); public bool Fail;
            public T Load<T>(string key = null) where T : SaveData, new() => inner.Load<T>(key);
            public void Save<T>(T value, string key = null) where T : SaveData
            { if (Fail) throw new IOException("Sample disk unavailable"); inner.Save(value, key); }
            public void SaveAll() => inner.SaveAll(); public bool Exists(string key) => inner.Exists(key);
            public void Delete(string key) => inner.Delete(key); public void DeleteAll() => inner.DeleteAll();
        }
        private sealed class Target : ITutorialTarget
        { public string Id { get; set; } public bool IsAvailable { get; set; } = true; public event Action Clicked { add {} remove {} } }
        private sealed class Targets : ITutorialTargetResolver
        {
            public bool Available = true;
            public readonly Dictionary<string, Target> Items = new() { ["board"] = new() { Id = "board" }, ["building"] = new() { Id = "building" } };
            public bool TryResolve(string id, out ITutorialTarget target)
            { target = null; if (!Available || !Items.TryGetValue(id, out var value)) return false; target = value; return true; }
        }
        private sealed class View : ITutorialView
        {
            public event Action NextRequested { add {} remove {} } public event Action SkipRequested { add {} remove {} }
            public event Action RetryRequested; public string Error;
            public void Render(TutorialState state, ITutorialTarget target) {} public void ShowError(string error) => Error = error;
            public void Hide() {} public void Retry() => RetryRequested?.Invoke();
        }
        private static TutorialCatalogConfig Catalog()
        {
            var files = Directory.GetFiles(Application.dataPath, "crossGenreCatalog.json", SearchOption.AllDirectories);
            Assert.That(files.Length, Is.EqualTo(1), "Import exactly one Tutorial Feature sample.");
            return JsonConvert.DeserializeObject<TutorialCatalogConfig>(File.ReadAllText(files[0]));
        }
        private static TutorialScenarioSession Open(string genre, TutorialModel model, Func<bool> confirmed, TutorialInputGate gate) => genre switch
        {
            "puzzle" => TutorialGenreExamples.Puzzle(model, confirmed, gate),
            "action" => TutorialGenreExamples.Action(model, confirmed, gate),
            "idle" => TutorialGenreExamples.Idle(model, confirmed, confirmed, gate),
            _ => TutorialGenreExamples.Simulation(model, confirmed, gate)
        };
        private static void Confirm(TutorialScenarioSession session) { session.RecordConfirmedOccurrence(); session.RecordConfirmedOccurrence(); }
        [TestCase("puzzle")][TestCase("action")][TestCase("idle")][TestCase("simulation")]
        public void Genre_CompletesOnceAndRestoresTerminalProgress(string genre)
        {
            var store = new Store(); var model = new TutorialModel(Catalog(), store); var gate = new TutorialInputGate(); bool done = false;
            var events = new List<TutorialEvent>(); model.EventRaised += events.Add;
            using var session = Open(genre, model, () => done, gate);
            using var presenter = new TutorialPresenter(model, new View(), new Targets()); presenter.Show();
            var scopes = model.GetState().Step.BlockedInputScopes;
            Assert.That(scopes.All(gate.IsBlocked), Is.True); Assert.That(session.Tick(), Is.EqualTo(TutorialResult.NotActive));
            done = true; Confirm(session); Assert.That(session.Tick(), Is.EqualTo(TutorialResult.Completed));
            Assert.That(session.Tick(), Is.EqualTo(TutorialResult.NotActive)); Assert.That(scopes.Any(gate.IsBlocked), Is.False);
            Assert.That(events.Count(e => e.Kind == TutorialEventKind.FlowCompleted), Is.EqualTo(1));
            Assert.That(new TutorialModel(Catalog(), store).TryStart(genre), Is.EqualTo(TutorialResult.AlreadyCompleted));
        }
        [TestCase("puzzle")][TestCase("action")][TestCase("idle")][TestCase("simulation")]
        public void Genre_ReopenRetriesPersistenceWithoutRepeatingGameplay(string genre)
        {
            var store = new Store(); var model = new TutorialModel(Catalog(), store); var gate = new TutorialInputGate(); bool done = false;
            using var session = Open(genre, model, () => done, gate);
            var targets = new Targets(); var presenter = new TutorialPresenter(model, new View(), targets); presenter.Show();
            done = true; Confirm(session); store.Fail = true;
            Assert.That(session.Tick(), Is.EqualTo(TutorialResult.SaveFailed));
            presenter.Dispose(); model.Suspend(); model.Resume(); var reopened = new View();
            using var current = new TutorialPresenter(model, reopened, targets); current.Show();
            Assert.That(reopened.Error, Is.EqualTo("tutorial.save.failed"));
            Assert.That(session.Tick(), Is.EqualTo(TutorialResult.NotActive));
            store.Fail = false; reopened.Retry(); Assert.That(model.GetState().Status, Is.EqualTo(TutorialStatus.Completed));
        }
        [TestCase("puzzle")][TestCase("action")][TestCase("idle")][TestCase("simulation")]
        public void Genre_ResumeRejectsStaleSession_AndRebuildsBridgeForNewToken(string genre)
        {
            var model = new TutorialModel(Catalog(), new Store()); var gate = new TutorialInputGate(); bool done = false;
            using var old = Open(genre, model, () => done, gate);
            using var presenter = new TutorialPresenter(model, new View(), new Targets()); presenter.Show();
            model.Suspend(); model.Resume(); presenter.Tick(); done = true;
            Confirm(old); Assert.That(old.Tick(), Is.EqualTo(TutorialResult.NotActive)); old.Dispose();
            using var resumed = Open(genre, model, () => done, gate); Confirm(resumed);
            Assert.That(resumed.Tick(), Is.EqualTo(TutorialResult.Completed));
        }
        [TestCase("puzzle")][TestCase("simulation")]
        public void Genre_DynamicTargetCanDisappearAndReturn(string genre)
        {
            var model = new TutorialModel(Catalog(), new Store()); var gate = new TutorialInputGate();
            using var session = Open(genre, model, () => false, gate); var targets = new Targets();
            using var presenter = new TutorialPresenter(model, new View(), targets); presenter.Show();
            var token = model.GetState().StepToken; targets.Available = false; presenter.Tick();
            Assert.That(model.GetState().Status, Is.EqualTo(TutorialStatus.WaitingForTarget));
            Assert.That(presenter.GetDiagnostics().UnavailableTargetIds.Count, Is.EqualTo(1));
            targets.Available = true; presenter.Tick(); Assert.That(model.GetState().Status, Is.EqualTo(TutorialStatus.ActiveStep));
            Assert.That(model.GetState().StepToken, Is.EqualTo(token));
        }
    }
}
