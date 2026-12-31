using Content.Shared.CMU14.Crash;
using Robust.Client.GameObjects;

namespace Content.Client.CMU14.Crash;

public sealed partial class CMUCrashDisabledConsoleVisualsSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprite = default!;

    private const string OffState = "off";

    public override void Initialize()
    {
        SubscribeLocalEvent<CMUCrashDisabledConsoleComponent, ComponentStartup>(OnConsoleDisabled);
    }

    private void OnConsoleDisabled(Entity<CMUCrashDisabledConsoleComponent> ent, ref ComponentStartup args)
    {
        if (TryComp(ent, out SpriteComponent? sprite) &&
            _sprite.LayerGetEffectiveRsi((ent, sprite), 0)?.TryGetState(OffState, out _) == true)
            _sprite.LayerSetRsiState((ent, sprite), 0, OffState);
    }
}
