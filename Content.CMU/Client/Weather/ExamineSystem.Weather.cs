using System.Numerics;
using Content.Client.CMU14.Weather;
using Content.Shared.CMU14.Weather;
using Robust.Shared.Map;

namespace Content.Client.Examine;

// CMU14: bad weather limits what an exposed mob can click and examine.
public sealed partial class ExamineSystem
{
    [Dependency] private CMUWeatherSystem _cmuWeather = default!;
    [Dependency] private SharedTransformSystem _cmuTransform = default!;

    /// <summary>
    ///     Out in heavy weather, only things inside the clear part of the screen can be examined.
    /// </summary>
    private bool CanExamineThroughWeatherOverlay(EntityUid examiner, MapCoordinates target, Box2Rotated viewBounds)
    {
        if (!TryComp(examiner, out TransformComponent? xform) ||
            target.MapId != xform.MapID ||
            !_cmuWeather.TryGetCurrentScreenOverlay(xform.MapID, out var overlay) ||
            !_cmuWeather.IsWeatherExposed(examiner))
        {
            return true;
        }

        var box = viewBounds.Box;
        var (clearHalfSize, _) = CMUWeatherFullscreenOverlay.GetOverlayHalfSizes(overlay, box.Width, box.Height);
        var center = new Vector2((box.Left + box.Right) * 0.5f, (box.Bottom + box.Top) * 0.5f);
        var localTarget = viewBounds.Origin + (-viewBounds.Rotation).RotateVec(target.Position - viewBounds.Origin);
        var delta = localTarget - center;

        return Math.Abs(delta.X) <= clearHalfSize.X && Math.Abs(delta.Y) <= clearHalfSize.Y;
    }

    /// <summary>
    ///     Uses the clicked point, so a large sprite can't be examined through its visible edge.
    /// </summary>
    private bool CanExamineClicked(EntityUid player, EntityUid entity, EntityCoordinates clicked)
    {
        // Client-side UI entities and clicks with no position keep the plain entity check.
        if (IsClientSide(entity) || !clicked.IsValid(EntityManager))
            return CanExamine(player, entity);

        return !Deleted(entity) &&
               CanExamine(player, _cmuTransform.ToMapCoordinates(clicked), e => e == player || e == entity, entity);
    }
}
