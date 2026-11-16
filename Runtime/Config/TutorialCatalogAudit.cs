using System;
using System.Collections.Generic;
using System.Linq;
namespace Dreamy.Tutorial
{
    public enum TutorialIssueSeverity { Warning, Error }
    public sealed class TutorialCatalogIssue
    {
        public TutorialIssueSeverity Severity { get; }
        public string Location { get; }
        public string Message { get; }
        public TutorialCatalogIssue(TutorialIssueSeverity severity, string location, string message)
        { Severity = severity; Location = location; Message = message; }
    }
    public static class TutorialCatalogAudit
    {
        // Optional host lookups; unresolved dynamic targets are warnings, not invalid catalog data.
        public static IReadOnlyList<TutorialCatalogIssue> Inspect(TutorialCatalogConfig catalog,
            Func<string, bool> messageKeyExists = null, Func<string, bool> targetKnown = null)
        {
            if (catalog == null) throw new ArgumentNullException(nameof(catalog));
            catalog.Initialize("tutorialCatalog");
            var issues = new List<TutorialCatalogIssue>();
            foreach (var flow in catalog.Flows)
                foreach (var step in flow.Steps)
                {
                    string location = flow.Id + "/" + step.Id;
                    if (messageKeyExists != null && !messageKeyExists(step.MessageKey))
                        issues.Add(new TutorialCatalogIssue(TutorialIssueSeverity.Error, location, "Missing message key: " + step.MessageKey));
                    if (targetKnown != null)
                        foreach (var id in step.FocusTargetIds.Concat(step.InputTargetIds)
                            .Concat(string.IsNullOrWhiteSpace(step.TargetId) ? Array.Empty<string>() : new[] { step.TargetId }).Distinct(StringComparer.Ordinal))
                            if (!targetKnown(id)) issues.Add(new TutorialCatalogIssue(TutorialIssueSeverity.Warning, location,
                                "Target not found in selected scope (may be spawned or in another scene): " + id));
                }
            return issues.AsReadOnly();
        }
    }
}
