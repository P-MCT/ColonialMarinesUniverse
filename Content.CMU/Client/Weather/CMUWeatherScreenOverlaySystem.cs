using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client.CMU14.Weather;

/// <summary>
///     Registers the local fullscreen weather obstruction overlay.
/// </summary>
public sealed partial class CMUWeatherScreenOverlaySystem : EntitySystem
{
    [Dependency] private IOverlayManager _overlay = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IGameTiming _timing = default!;

    public override void Initialize()
    {
        base.Initialize();
        _overlay.AddOverlay(new CMUWeatherFullscreenOverlay(EntityManager, _player, _timing, _prototypes));
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _overlay.RemoveOverlay<CMUWeatherFullscreenOverlay>();
    }
}
