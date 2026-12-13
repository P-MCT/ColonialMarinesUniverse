using Content.Shared.CMU14.Weather;

namespace Content.Shared.Examine;

// CMU14: bad weather shortens how far an exposed mob can examine.
public abstract partial class ExamineSystemShared
{
    [Dependency] private CMUWeatherSystem _cmuWeather = default!;

    /// <summary>
    ///     Clamps <paramref name="baseRange"/> to the clear part of the weather overlay, scaled by the eye's zoom,
    ///     while the examiner is out in weather that has one.
    /// </summary>
    private float GetWeatherExaminerRange(EntityUid examiner, float baseRange)
    {
        if (!TryComp(examiner, out TransformComponent? xform) ||
            !_cmuWeather.TryGetCurrentExamineRange(xform.MapID, out var weatherRange) ||
            !_cmuWeather.IsWeatherExposed(examiner))
        {
            return baseRange;
        }

        var zoomScale = 1f;
        if (TryComp<EyeComponent>(examiner, out var eye))
            zoomScale = Math.Max(eye.Zoom.X, eye.Zoom.Y);

        return Math.Clamp(weatherRange * zoomScale, 0, baseRange);
    }
}
