namespace Dreamy.Tutorial
{
    // A single active presenter may drive target readiness for a service.
    public interface ITutorialPresentationOwnership
    {
        bool TryAcquirePresentation(object owner);
        void ReleasePresentation(object owner);
    }
}
