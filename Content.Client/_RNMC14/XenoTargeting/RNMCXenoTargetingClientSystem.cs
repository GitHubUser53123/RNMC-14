using Robust.Client.Graphics;

namespace Content.Client._RNMC14.XenoTargeting;

public sealed class RNMCXenoTargetingClientSystem : EntitySystem
{
    [Dependency] private readonly IOverlayManager _overlay = default!;

    public override void Initialize()
    {
        if (!_overlay.HasOverlay<XenoTargetingOverlay>())
            _overlay.AddOverlay(new XenoTargetingOverlay());
    }

    public override void Shutdown()
    {
        _overlay.RemoveOverlay<XenoTargetingOverlay>();
    }
}
