using System;
using System.Linq;
using Dreamy.Tutorial.Integration;
using Newtonsoft.Json;
using UnityEditor;
using UnityEngine;
namespace Dreamy.Tutorial.Editor
{
    // Read-only runtime inspection and draft validation; never writes scenes, catalogs or player saves.
    public sealed class TutorialInspectorWindow : EditorWindow
    {
        private TutorialController controller;
        private GameObject targetScope;
        private TextAsset catalogAsset;
        private string draft = "", report = "Select a catalog or paste JSON to validate.";
        private Vector2 scroll;
        [MenuItem("Tools/Dreamy/Tutorial/Inspector and Catalog Preview")]
        public static void Open() => GetWindow<TutorialInspectorWindow>("Tutorial Inspector");
        private void OnInspectorUpdate() { if (Application.isPlaying) Repaint(); }
        private void OnGUI()
        {
            scroll = EditorGUILayout.BeginScrollView(scroll);
            controller = (TutorialController)EditorGUILayout.ObjectField("Runtime controller", controller, typeof(TutorialController), true);
            var diagnostics = controller != null ? controller.GetDiagnostics() : null;
            if (diagnostics != null)
            {
                var state = diagnostics.State;
                EditorGUILayout.LabelField("Flow / step", (state.FlowId ?? "-") + " / " + (state.Step?.Id ?? "-"));
                EditorGUILayout.LabelField("State / mode", state.Status + " / " + state.Step?.CompletionMode);
                EditorGUILayout.LabelField("Step token", state.StepToken.ToString());
                EditorGUILayout.LabelField("Unavailable targets", string.Join(", ", diagnostics.UnavailableTargetIds));
                foreach (var issue in diagnostics.UnavailableTargets)
                    EditorGUILayout.LabelField(issue.TargetId, issue.ReasonCode);
                EditorGUILayout.LabelField("Waiting", diagnostics.WaitingSeconds.ToString("F1") + "s; timed out: " + diagnostics.TimedOut);
                EditorGUILayout.LabelField("Pending operation", state.PendingOperation == null ? "-" : state.PendingOperation.Kind + " / " + state.PendingOperation.Id);
                EditorGUILayout.LabelField("Error code", state.ErrorCode.ToString());
                if (!string.IsNullOrEmpty(state.Error)) EditorGUILayout.HelpBox(state.Error, MessageType.Warning);
            }
            EditorGUILayout.Space();
            var selected = (TextAsset)EditorGUILayout.ObjectField("Catalog JSON", catalogAsset, typeof(TextAsset), false);
            if (selected != catalogAsset) { catalogAsset = selected; draft = selected != null ? selected.text : ""; }
            targetScope = (GameObject)EditorGUILayout.ObjectField("Target scope (optional)", targetScope, typeof(GameObject), true);
            EditorGUILayout.HelpBox("Draft preview only. Missing targets may be spawned at runtime. Localization checks are available through TutorialCatalogAudit with a host lookup.", MessageType.Info);
            draft = EditorGUILayout.TextArea(draft, GUILayout.MinHeight(160));
            if (GUILayout.Button("Validate draft"))
            {
                try
                {
                    var catalog = JsonConvert.DeserializeObject<TutorialCatalogConfig>(draft);
                    var targets = targetScope == null ? null : targetScope.GetComponentsInChildren<MonoBehaviour>(true).OfType<ITutorialTarget>().Select(t => t.Id).ToHashSet();
                    var issues = TutorialCatalogAudit.Inspect(catalog, targetKnown: targets == null ? null : id => targets.Contains(id));
                    report = issues.Count == 0 ? "Catalog is valid." : string.Join("\n", issues.Select(i => i.Severity + " " + i.Location + ": " + i.Message));
                }
                catch (Exception exception) { report = exception.Message; }
            }
            EditorGUILayout.HelpBox(report, MessageType.None);
            EditorGUILayout.EndScrollView();
        }
    }
}
