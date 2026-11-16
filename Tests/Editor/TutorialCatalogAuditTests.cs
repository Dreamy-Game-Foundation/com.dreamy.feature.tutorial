using System.Linq;
using NUnit.Framework;
namespace Dreamy.Tutorial.Tests
{
    public sealed class TutorialCatalogAuditTests
    {
        [Test] public void Audit_DistinguishesMissingLocalizationFromDynamicTarget_WithoutMutatingCatalog()
        {
            var catalog = TutorialModelTests.Catalog();
            var issues = TutorialCatalogAudit.Inspect(catalog, messageKeyExists: key => key != "hello", targetKnown: _ => false);
            Assert.That(issues.Count(i => i.Severity == TutorialIssueSeverity.Error), Is.EqualTo(1));
            Assert.That(issues.Count(i => i.Severity == TutorialIssueSeverity.Warning), Is.EqualTo(1));
            Assert.That(issues.Single(i => i.Severity == TutorialIssueSeverity.Error).Location, Is.EqualTo("ui/intro"));
            Assert.That(catalog.Flows[0].Steps[1].TargetId, Is.EqualTo("button"));
        }
        [Test] public void OldSave_MigratesRemovedStepById_PreservesOtherFlowsAndTerminalProgress()
        {
            var store = new TutorialTestStore();
            store.Save(new TutorialSaveData { CatalogId = "test", Revision = 1,
                Flows = new System.Collections.Generic.Dictionary<string, TutorialFlowProgress> {
                    ["ui"] = new() { Status = TutorialStatus.Suspended, NextStepId = "removed" },
                    ["other"] = new() { Status = TutorialStatus.Completed },
                    ["retired-flow"] = new() { Status = TutorialStatus.Skipped } } }, "tutorials");
            string json = TutorialModelTests.Json.Replace("\"allowSkip\":true", "\"allowSkip\":true,\"stepMigrations\":{\"removed\":\"click\"}")
                .Replace("\"revision\":1", "\"revision\":2");
            var model = new TutorialModel(TutorialModelTests.Catalog(json), store);
            Assert.That(model.TryStart("ui"), Is.EqualTo(TutorialResult.Started)); Assert.That(model.GetState().Step.Id, Is.EqualTo("click"));
            var saved = store.Load<TutorialSaveData>("tutorials");
            Assert.That(saved.Flows["other"].Status, Is.EqualTo(TutorialStatus.Completed));
            Assert.That(saved.Flows["retired-flow"].Status, Is.EqualTo(TutorialStatus.Skipped));
        }
        [Test] public void InvalidSavedProgress_IsNotSilentlyRestarted()
        {
            var store = new TutorialTestStore();
            store.Save(new TutorialSaveData { CatalogId = "test", Revision = 1,
                Flows = new System.Collections.Generic.Dictionary<string, TutorialFlowProgress> { ["ui"] = null } }, "tutorials");
            var model = new TutorialModel(TutorialModelTests.Catalog(), store);
            Assert.That(model.TryStart("ui"), Is.EqualTo(TutorialResult.MigrationRequired));
            Assert.That(store.Load<TutorialSaveData>("tutorials").Flows["ui"], Is.Null);
        }
    }
}
