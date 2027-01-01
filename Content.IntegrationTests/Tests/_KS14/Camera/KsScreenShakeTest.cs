#nullable enable
using System;
using System.Numerics;
using System.Threading.Tasks;
using Content.Client._KS14.Camera;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared.Camera;
using Content.Shared.CCVar;
using NUnit.Framework;
using Robust.Shared.GameObjects;
using Robust.Shared.Timing;
using Robust.UnitTesting.Pool;

namespace Content.IntegrationTests.Tests._KS14.Camera;

/// <summary>
///     The local player's camera shake (<see cref="KsScreenShakeSystem"/>) has a limit, ends, and obeys the player's
///         settings.
/// </summary>
[TestFixture]
[TestOf(typeof(KsScreenShakeSystem))]
public sealed class KsScreenShakeTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true };

    private async Task<EntityUid> SpawnPlayerAsync()
    {
        var testMap = await Pair.CreateTestMap();
        await Server.WaitPost(() =>
        {
            var playerUid = SEntMan.SpawnEntity(null, testMap.GridCoords);
            Server.PlayerMan.SetAttachedEntity(Pair.Player!, playerUid);
        });
        await Pair.RunTicksSync(10);

        Assert.That(Client.AttachedEntity, Is.Not.Null);
        return Client.AttachedEntity!.Value;
    }

    /// <summary>
    ///     Shakes as hard as can be, several times over, and returns the furthest the camera went on either axis, and
    ///         where it was left.
    /// </summary>
    private async Task<(float Furthest, Vector2 Last)> ShakeAsync(EntityUid playerUid)
    {
        await Client.WaitPost(() =>
        {
            for (var i = 0; i < 5; i++)
                CEntMan.System<KsScreenShakeSystem>().AddTrauma(1f);
        });

        var furthest = 0f;
        var last = Vector2.Zero;
        // Twice as long as full trauma takes to drain.
        var ticks = (int)(Client.ResolveDependency<IGameTiming>().TickRate * 2 / KsScreenShakeSystem.TraumaDrain);
        for (var i = 0; i < ticks; i++)
        {
            await Client.WaitPost(() =>
            {
                var ev = new GetEyeOffsetEvent();
                CEntMan.EventBus.RaiseLocalEvent(playerUid, ref ev);
                last = ev.Offset;
                furthest = MathF.Max(furthest, MathF.Max(MathF.Abs(last.X), MathF.Abs(last.Y)));
            });
            await Pair.RunTicksSync(1);
        }

        return (furthest, last);
    }

    [Test]
    public async Task ShakeIsLimitedAndEnds()
    {
        var playerUid = await SpawnPlayerAsync();
        await OverrideCVar(Side.Client, CCVars.ScreenShakeIntensity, 1f);
        await OverrideCVar(Side.Client, CCVars.ReducedMotion, false);

        var (furthest, last) = await ShakeAsync(playerUid);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(furthest, Is.GreaterThan(0f).And.LessThanOrEqualTo(KsScreenShakeSystem.MaxOffset));
            Assert.That(last, Is.EqualTo(Vector2.Zero), "The camera should come back to rest.");
        }
    }

    [Test]
    public async Task NoShakeWhenTurnedOff()
    {
        var playerUid = await SpawnPlayerAsync();
        await OverrideCVar(Side.Client, CCVars.ScreenShakeIntensity, 0f);

        var (furthest, _) = await ShakeAsync(playerUid);

        Assert.That(furthest, Is.Zero);
    }
}
