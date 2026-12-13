using Content.Shared._RMC14.Areas;
using Content.Shared._RMC14.Light;
using Content.Shared.CMU14.ZLevels.Core.EntitySystems;
using Content.Shared.Light.Components;
using Content.Shared.Light.EntitySystems;
using Content.Shared.Weather;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Shared.CMU14.Weather;

/// <summary>
///     CMU weather, layered on the status-effect weather in <see cref="SharedWeatherSystem"/>.
///     <list type="bullet">
///         <item>Weather is set across a whole z-network at once, so every floor of a map shares it.</item>
///         <item>Map weather cycles roll warned weather events (CMUWeatherSystem.Cycle.cs).</item>
///         <item>Running events smother fires, dilute acid, wash decals and hurt the exposed (CMUWeatherSystem.Effects.cs).</item>
///     </list>
///     The weather cycle, its overlays and its sirens were first ported from RMC-14.
/// </summary>
public sealed partial class CMUWeatherSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedMapSystem _mapSystem = default!;
    [Dependency] private SharedRoofSystem _roof = default!;
    [Dependency] private AreaSystem _area = default!;
    [Dependency] private SharedWeatherSystem _weather = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private RMCAmbientLightSystem _ambientLight = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private CMUSharedZLevelsSystem _zLevels = default!;

    private EntityQuery<BlockWeatherComponent> _blockQuery;

    public override void Initialize()
    {
        base.Initialize();
        _blockQuery = GetEntityQuery<BlockWeatherComponent>();

        SubscribeLocalEvent<CMUWeatherCycleComponent, MapInitEvent>(OnCycleMapInit);
        InitializeCycle();
    }

    public override void Update(float frameTime)
    {
        UpdateCycles(frameTime);
    }

    private void OnCycleMapInit(Entity<CMUWeatherCycleComponent> ent, ref MapInitEvent args)
    {
        if (ent.Comp.WeatherEvents.Count <= 0)
            return;

        ResetCycle(ent);
    }

    /// <summary>
    ///     Whether weather can reach this tile: no roof, the area allows weather and nothing anchored blocks it.
    ///     Renderers can pass a roof result they already resolved for the batch.
    /// </summary>
    public bool CanWeatherAffectArea(EntityUid uid, MapGridComponent grid, TileRef tileRef,
        RoofComponent? roofComp = null, bool? roofed = null)
    {
        if (roofed ?? (Resolve(uid, ref roofComp, false) && _roof.IsRooved((uid, grid, roofComp), tileRef.GridIndices)))
            return false;

        if (!_area.IsWeatherEnabled((uid, grid), tileRef.GridIndices))
            return false;

        var anchoredEntities = _mapSystem.GetAnchoredEntities(uid, grid, tileRef.GridIndices);
        while (anchoredEntities.MoveNext(out var ent))
        {
            if (_blockQuery.HasComponent(ent.Value))
                return false;
        }

        return true;
    }

    /// <summary>
    ///     Sets the weather on a map and every other floor of its z-network. A map without a network just sets its own.
    ///     A null weather clears it.
    /// </summary>
    public bool SetNetworkWeather(EntityUid uid, EntProtoId? weather, TimeSpan? duration)
    {
        var xform = Transform(uid);
        if (xform.MapUid is not { } mapUid)
            return _weather.TrySetWeather(xform.MapID, weather, out _, duration);

        var success = false;
        foreach (var zMap in _zLevels.GetAllNetworkMaps(mapUid))
        {
            if (TryComp<MapComponent>(zMap, out var mapComp))
                success |= _weather.TrySetWeather(mapComp.MapId, weather, out _, duration);
        }

        return success;
    }

    /// <summary>
    ///     Rolls the running event's lightning: a flash on the cycle's map and thunder on every floor of the network.
    /// </summary>
    public void HandleLightning(Entity<CMUWeatherCycleComponent> ent, CMUWeatherEvent weatherEvent)
    {
        if (weatherEvent.LightningChance <= 0 || weatherEvent.LightningEffects.Count <= 0)
            return;

        if (!_random.Prob(weatherEvent.LightningChance))
            return;

        EnsureComp<RMCAmbientLightComponent>(ent, out var lightComp);
        EnsureComp<MapLightComponent>(ent, out var mapLightComp);

        // The lightning animation runs from black to black, so skip it while the lighting is anything else.
        if (lightComp.IsAnimating || mapLightComp.AmbientLightColor != Color.Black)
            return;

        var lightningEffect = _ambientLight.ProcessPrototype(_random.Pick(weatherEvent.LightningEffects));
        _ambientLight.SetColor((ent, lightComp), lightningEffect, weatherEvent.LightningDuration);

        var thunderFilter = Filter.Empty();
        foreach (var zMap in _zLevels.GetAllNetworkMaps(Transform(ent).MapUid ?? ent))
        {
            if (TryComp<MapComponent>(zMap, out var zMapComp))
                thunderFilter.AddInMap(zMapComp.MapId);
        }

        _audio.PlayGlobal(_audio.ResolveSound(weatherEvent.LightningSound), thunderFilter, true);
    }
}
