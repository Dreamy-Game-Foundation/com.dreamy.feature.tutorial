using System;
using Dreamy.UI;
using UnityEngine;
namespace Dreamy.Tutorial.Integration
{
    public sealed class TutorialController : MonoBehaviour
    {
        [SerializeField] private TutorialOverlay overlay;
        [SerializeField] private TutorialTargetRegistry registry;
        private PanelPresenterHost host;
        private ITutorialService service;
        private bool opened;
        public ITutorialService Service => service;
        public TutorialDiagnosticsSnapshot GetDiagnostics() => host?.Presenter is TutorialPresenter presenter
            ? presenter.GetDiagnostics() : null;
        private sealed class ViewBinding { public ITutorialView View; }
        public void Initialize(ITutorialService tutorialService, TutorialOverlay view, TutorialTargetRegistry targets)
            => Initialize(tutorialService, (ITutorialView)view, targets);
        public void Initialize(ITutorialService tutorialService, ITutorialView view, ITutorialTargetResolver targets,
            TutorialWaitingOptions waiting = null)
        {
            Validate(tutorialService, view, targets);
            var factory = new PanelPresenterFactory();
            factory.Register<ViewBinding>(v => new TutorialPresenter(tutorialService, v.View, targets, waiting));
            Bind(factory, tutorialService, new ViewBinding { View = view });
        }
        public void Initialize(PanelPresenterFactory factory, ITutorialService tutorialService,
            TutorialOverlay view, TutorialTargetRegistry targets)
            => Initialize(factory, tutorialService, (ITutorialView)view, targets);
        // Register the concrete view type in the supplied factory at the composition root.
        public void Initialize(PanelPresenterFactory factory, ITutorialService tutorialService,
            ITutorialView view, ITutorialTargetResolver targets)
        {
            Validate(tutorialService, view, targets);
            if (factory == null) throw new ArgumentNullException(nameof(factory));
            Bind(factory, tutorialService, view);
        }
        private static void Validate(ITutorialService tutorialService, ITutorialView view, ITutorialTargetResolver targets)
        {
            if (tutorialService == null) throw new ArgumentNullException(nameof(tutorialService));
            if (view == null || view is UnityEngine.Object obj && obj == null) throw new ArgumentNullException(nameof(view));
            if (targets == null) throw new ArgumentNullException(nameof(targets));
        }
        private void Bind(PanelPresenterFactory factory, ITutorialService tutorialService, object view)
        {
            Close();
            service = tutorialService;
            host = new PanelPresenterHost(factory, view);
            if (isActiveAndEnabled) Open();
        }
        private void Open()
        {
            if (opened) return;
            try
            {
                host?.Show();
                if (host?.Presenter is not TutorialPresenter presenter || !ReferenceEquals(presenter.Service, service))
                    throw new InvalidOperationException("Register the concrete tutorial view type with a TutorialPresenter using this service.");
                opened = true;
                service.Resume();
                host.Tick();
            }
            catch { Close(); throw; }
        }
        private void Close()
        {
            bool wasOpen = opened; opened = false;
            try { host?.Dispose(); }
            finally { if (wasOpen) service?.Suspend(); }
        }
        private void OnEnable() { if (service != null) Open(); }
        private void LateUpdate() { if (opened) host?.Tick(); }
        public TutorialResult ReportSignal(string key, Guid token) => opened && host?.Presenter is TutorialPresenter presenter
            ? presenter.ReportSignal(key, token) : TutorialResult.NotActive;
        private void OnDisable() => Close();
        private void OnApplicationPause(bool paused)
        {
            if (service == null || !isActiveAndEnabled) return;
            if (paused) Close();
            else Open();
        }
        private void OnDestroy() { Close(); host = null; }
    }
}
