using System.Linq;
using Content.Server.GameTicking.Presets;
using Content.Server.Voting;
using Content.Shared.CCVar;
using Content.Shared.CMU14.util;
using Content.Shared.Maps;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server.CMU14.Round;

// Submodes: presets that are voted on after the gamemode they belong to has won, and that may fix the ship and threat.
public sealed partial class AuRoundSystem
{
    [Dependency] private CMUPresetVoteSystem _presetVote = default!;

    private bool _subModeVoteRunning;

    /// <summary>
    ///     Asks which submode of the winning gamemode to play, then carries on with the vote sequence.
    ///     Skips the question when there is nothing to choose.
    /// </summary>
    private void StartSubModeVote(int sequenceId, GamePresetPrototype preset, Action<GamePresetPrototype> onFinished)
    {
        var options = GetSubModeOptions(preset);
        if (options.Count <= 1)
        {
            onFinished(options.Count == 1 ? ApplySubMode(preset, options[0]) : preset);
            return;
        }

        var vote = new VoteOptions
        {
            Title = Loc.GetString("cmu-vote-title-submode", ("mode", Loc.GetString(preset.ModeTitle))),
            Options = options.Select(option => (GetSubModeName(option), (object) option.ID)).ToList(),
            Duration = TimeSpan.FromSeconds(_cfg.GetCVar(CCVars.VotePlatoonDuration)),
        };
        vote.SetInitiatorOrServer(null);

        _subModeVoteRunning = true;
        var handle = _voteManager.CreateVote(vote);
        TrackVoteHandle(handle);
        handle.OnFinished += (_, args) =>
        {
            if (!IsCurrentVoteSequence(sequenceId))
                return;

            _subModeVoteRunning = false;
            var picked = args.Winner as string ?? _random.Pick(args.Winners) as string;
            var winner = options.FirstOrDefault(option => option.ID == picked) ?? options[0];
            args.ResolveWinner(winner.ID);
            AnnounceVoteResult(args, Loc.GetString("cmu-vote-name-submode"), GetSubModeName(winner));
            onFinished(ApplySubMode(preset, winner));
        };
    }

    private string GetSubModeName(GamePresetPrototype preset)
        => Loc.GetString(preset.SubModeName ?? preset.ModeTitle);

    private GamePresetPrototype ApplySubMode(GamePresetPrototype voted, GamePresetPrototype subMode)
    {
        if (voted.ID != subMode.ID)
            _gameTicker.SetGamePreset(subMode);

        return subMode;
    }

    private List<GamePresetPrototype> GetSubModeOptions(GamePresetPrototype preset)
    {
        var options = new List<GamePresetPrototype>();

        // An admin who locks a gamemode means that gamemode, not one of its variants.
        if (_presetVote.LockedPresets.Count > 0)
            return options;

        var players = _playerManager.PlayerCount;
        foreach (var id in preset.SubModes)
        {
            if (_prototypeManager.TryIndex(id, out var subMode) &&
                players >= (subMode.MinPlayers ?? int.MinValue) &&
                players <= (subMode.MaxPlayers ?? int.MaxValue))
                options.Add(subMode);
        }

        return options;
    }

    /// <summary>
    ///     The ship GOVFOR flies in a preset that brings its own, or null if the platoon's ships are used.
    /// </summary>
    public string? GetForcedGovforShip(GamePresetPrototype? preset)
    {
        if (preset is not { GovforShips.Count: > 0 })
            return null;

        // The vote's winner or an admin's pick. An admin who forces the preset skips the vote.
        if (_selectedGovforShip is { } selected && preset.GovforShips.Any(ship => ship.Id == selected))
            return selected;

        return preset.GovforShips[0];
    }

    /// <summary>
    ///     The ships an admin can pick for GOVFOR: the ones the current gamemode brings, or else every platoon's.
    /// </summary>
    public List<string> GetGovforShipOptions()
    {
        var modeShips = (_gameTicker.Preset ?? _selectedPreset)?.GovforShips;
        var ships = modeShips is { Count: > 0 }
            ? modeShips.Select(ship => ship.Id)
            : _prototypeManager.EnumeratePrototypes<PlatoonPrototype>().SelectMany(platoon => platoon.PossibleShips);
        return ships.Distinct().OrderBy(id => id).ToList();
    }

    /// <summary>
    ///     Why the current gamemode would not fly this ship, or null if it would. A gamemode that brings its own ships
    ///     ignores all others, and no other gamemode can use them.
    /// </summary>
    public string? GetGovforShipProblem(string shipId)
    {
        var preset = _gameTicker.Preset ?? _selectedPreset;
        if (preset is { GovforShips.Count: > 0 })
        {
            return preset.GovforShips.Any(ship => ship.Id == shipId)
                ? null
                : Loc.GetString("cmu-setgovforship-wrong-ship",
                    ("mode", Loc.GetString(preset.ModeTitle)),
                    ("ships", string.Join(", ", GetGovforShipOptions())));
        }

        var owner = _prototypeManager.EnumeratePrototypes<GamePresetPrototype>()
            .FirstOrDefault(mode => mode.GovforShips.Any(ship => ship.Id == shipId));
        return owner == null
            ? null
            : Loc.GetString("cmu-setgovforship-wrong-mode", ("ship", shipId), ("mode", Loc.GetString(owner.ModeTitle)), ("preset", owner.ID));
    }

    private string GetShipName(string shipId)
        => _prototypeManager.TryIndex<GameMapPrototype>(shipId, out var ship) ? ship.MapName : shipId;

    /// <summary>
    ///     Settles the ship and threat of a preset that brings them, also when no vote ran because an admin forced it.
    ///     Called as the maps load.
    /// </summary>
    private void ApplyForcedSelections(GamePresetPrototype? preset)
    {
        if (GetForcedGovforShip(preset) is { } ship)
            SetGovforShip(ship);

        ApplyForcedThreat(preset);
    }

    private void ApplyForcedThreat(GamePresetPrototype? preset)
    {
        if (preset?.ForcedThreat is { } threatId && _prototypeManager.TryIndex(threatId, out var threat) &&
            SelectedThreat?.ID != threat.ID)
            SetSelectedThreat(threat);
    }

    /// <summary>
    ///     Drops what a preset forced once the round is no longer going to play it.
    /// </summary>
    private void ClearForcedSelections(GamePresetPrototype? previous, GamePresetPrototype? next)
    {
        if (previous == null || previous.ID == next?.ID)
            return;

        if (previous.GovforShips.Any(ship => ship.Id == _selectedGovforShip))
            _selectedGovforShip = null;

        if (previous.ForcedThreat is { } threat && SelectedThreat?.ID == threat.Id)
            SetSelectedThreat(null);
    }
}
