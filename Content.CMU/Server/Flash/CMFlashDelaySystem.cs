using Content.Shared.Timing;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Melee.Events;

namespace Content.Server.CMU14.Flash;

/// <summary>
///     Lets CMFlash swing again straight after a hit. Its parent prototype puts a use delay on every melee hit.
/// </summary>
public sealed partial class CMFlashDelaySystem : EntitySystem
{
    private const string Flash = "CMFlash";

    public override void Initialize()
    {
        SubscribeLocalEvent<UseDelayComponent, MeleeHitEvent>(OnMeleeHit, after: [typeof(UseDelayOnMeleeHitSystem)]);
    }

    private void OnMeleeHit(Entity<UseDelayComponent> ent, ref MeleeHitEvent args)
    {
        if (args.IsHit && args.HitEntities.Count > 0 && Prototype(ent)?.ID == Flash)
            RemCompDeferred(ent, ent.Comp);
    }
}
