#nullable enable
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server.GameTicking;
using Content.Server.RoundEnd;
using Content.Server.Voting.Managers;
using Content.Shared._KS14.CCVar;
using Robust.Shared.Configuration;
using Robust.UnitTesting.Pool;

namespace Content.IntegrationTests.Tests._KS14.Voting;

/// <summary>
///     When a round ends, a next-gamemode vote opens on its own, ends before the round restarts, and what the players
///         pick is the preset the lobby after the restart has.
/// </summary>
[TestFixture]
[TestOf(typeof(VoteManager))]
public sealed class KsRoundEndPresetVoteTest : GameTest
{
    public override PoolSettings PoolSettings => new()
    {
        Dirty = true,
        DummyTicker = false,
        Connected = true,
        InLobby = true,
    };

    private const string VotedPresetId = "KsTestRoundEndVotedPreset";

    [TestPrototypes]
    private const string Prototypes = @"
- type: gamePreset
  id: KsTestRoundEndVotedPreset
  name: Test voted preset
  description: """"
  showInVote: true
  rules: []
";

    private const float RestartSeconds = 40f;

    [Test]
    public async Task RoundEndOpensPresetVoteAndRestartKeepsWinner()
    {
        var server = Pair.Server;
        var ticker = server.System<GameTicker>();
        var roundEnd = server.System<RoundEndSystem>();
        var voteManager = server.ResolveDependency<IVoteManager>();
        var cfg = server.CfgMan;
        var timing = server.Timing;
        var session = Pair.Player!;

        await server.WaitPost(() =>
        {
            cfg.SetCVar(KsCCVars.VoteRoundEndPresetEnabled, true);
            cfg.SetCVar(KsCCVars.VoteRoundEndPresetDuration, 5f);
            ticker.StartRound();
        });
        await Pair.RunTicksSync(10);

        await server.WaitAssertion(() =>
        {
            Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound));
            Assert.That(voteManager.ActiveVotes, Is.Empty);
            roundEnd.EndRound(TimeSpan.FromSeconds(RestartSeconds));
            Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.PostRound));
            Assert.That(voteManager.ActiveVotes.Count(), Is.EqualTo(1), "ending the round should open the preset vote");

            var vote = voteManager.ActiveVotes.Single();
            var index = vote.VotesPerOption.Keys.ToList().IndexOf(VotedPresetId);
            Assert.That(index, Is.GreaterThanOrEqualTo(0), "the voted preset should be an option");
            vote.CastVote(session, index);
        });

        // The vote ends on its own, well before the restart.
        // Votes run on real time, which simulated ticks don't advance.
        await Task.Delay(TimeSpan.FromSeconds(6));
        await Pair.RunTicksSync(10);

        await server.WaitAssertion(() =>
        {
            Assert.That(voteManager.ActiveVotes, Is.Empty, "the vote should have finished");
            Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.PostRound), "the round should not have restarted yet");
            Assert.That(ticker.Preset?.ID, Is.EqualTo(VotedPresetId));
        });

        await Pair.RunTicksSync((int) (timing.TickRate * RestartSeconds));

        await server.WaitAssertion(() =>
        {
            Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.PreRoundLobby));
            Assert.That(ticker.Preset?.ID, Is.EqualTo(VotedPresetId), "the vote's pick should survive into the lobby");
        });
    }
}
