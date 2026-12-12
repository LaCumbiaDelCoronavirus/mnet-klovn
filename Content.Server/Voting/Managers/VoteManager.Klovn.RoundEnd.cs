using Content.Shared._KS14.CCVar;
using Content.Shared.CCVar;

namespace Content.Server.Voting.Managers;

// The automatic next-gamemode vote that runs between the end of a round and the lobby.
public sealed partial class VoteManager
{
    /// <summary>
    ///     The vote ends this long before the restart, so its result is applied while the round is still ending.
    /// </summary>
    private static readonly TimeSpan KsRoundEndVoteMargin = TimeSpan.FromSeconds(3);

    private static readonly TimeSpan KsRoundEndVoteMinimum = TimeSpan.FromSeconds(5);

    public bool KsTryStartRoundEndPresetVote(TimeSpan untilRestart)
    {
        if (!_cfg.GetCVar(KsCCVars.VoteRoundEndPresetEnabled) || !_cfg.GetCVar(CCVars.VotePresetEnabled))
            return false;

        // One vote of this kind at a time: an admin or player may have called it already.
        var title = Loc.GetString("ui-vote-gamemode-title");
        foreach (var existing in _votes.Values)
        {
            if (existing.Title == title && !existing.Finished)
                return false;
        }

        var duration = TimeSpan.FromSeconds(_cfg.GetCVar(KsCCVars.VoteRoundEndPresetDuration));
        duration = TimeSpan.FromTicks(Math.Min(duration.Ticks, (untilRestart - KsRoundEndVoteMargin).Ticks));
        if (duration < KsRoundEndVoteMinimum)
            return false;

        var presets = GetGamePresets();
        if (presets.Count == 0)
            return false;

        CreatePresetVote(initiator: null, duration);
        return true;
    }
}
