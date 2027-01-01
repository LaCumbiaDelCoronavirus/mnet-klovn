#nullable enable
using System;
using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.Shared._KS14.Explosion.Shockwave;
using NUnit.Framework;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._KS14.Explosion;

/// <summary>
///     Where walls stop a shockwave.
/// </summary>
[TestFixture]
[TestOf(typeof(KsShockwaveReach))]
public sealed class KsShockwaveReachTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false, Dirty = true };

    private const float OpenDistance = 10f;

    private readonly EntProtoId _wall = "KsTestReachWall";
    private readonly EntProtoId _table = "KsTestReachTable";

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: KsTestReachWall
  components:
  - type: Transform
    anchored: true
  - type: Physics
    bodyType: Static
  - type: Fixtures
    fixtures:
      fix1:
        shape:
          !type:PhysShapeAabb
          bounds: '-0.5,-0.5,0.5,0.5'
        layer:
        - WallLayer
        hard: true

- type: entity
  parent: KsTestReachWall
  id: KsTestReachTable
  components:
  - type: Fixtures
    fixtures:
      fix1:
        shape:
          !type:PhysShapeAabb
          bounds: '-0.5,-0.5,0.5,0.5'
        layer:
        - TableLayer
        hard: true
";

    /// <summary>
    ///     A wall 4 m to the east, 6 m long and 1 m thick, with its corners in either order.
    /// </summary>
    [TestCase(false)]
    [TestCase(true)]
    public void StopsAtTheFace(bool reversed)
    {
        Vector2[] corners = [new(4f, -3f), new(5f, -3f), new(5f, 3f), new(4f, 3f)];
        if (reversed)
            Array.Reverse(corners);

        var reach = new KsShockwaveReach(OpenDistance);
        reach.Block(corners);

        using (Assert.EnterMultipleScope())
        {
            // On and between the measured directions alike.
            for (var degrees = -35f; degrees <= 35f; degrees += 0.5f)
            {
                var angle = Angle.FromDegrees(degrees);
                Assert.That(reach.GetDistance(angle), Is.EqualTo(4f / (float)Math.Cos(angle.Theta)).Within(0.01f), $"at {degrees} degrees");
            }

            Assert.That(reach[0].WallNormal, Is.EqualTo(new Vector2(-1f, 0f)));
            foreach (var degrees in new[] { 45f, 90f, 180f, 315f, -45f })
                Assert.That(reach.GetDistance(Angle.FromDegrees(degrees)), Is.EqualTo(OpenDistance).Within(1e-3f), $"Nothing is in the way at {degrees} degrees.");

            Assert.That(reach[KsShockwaveReach.RayCount / 2].WallNormal, Is.Null);
        }
    }

    [Test]
    public void NearestWallCountsAndTheOneAroundTheBlastDoesNot()
    {
        var reach = new KsShockwaveReach(OpenDistance);
        reach.Block([new(-0.5f, -0.5f), new(0.5f, -0.5f), new(0.5f, 0.5f), new(-0.5f, 0.5f)]);
        reach.Block([new(2f, -1f), new(3f, -1f), new(3f, 1f), new(2f, 1f)]);
        reach.Block([new(6f, -1f), new(7f, -1f), new(7f, 1f), new(6f, 1f)]);
        Assert.That(reach.GetDistance(Angle.Zero), Is.EqualTo(2f).Within(1e-3f));
    }

    /// <summary>
    ///     A row of walls shields what is behind them, on a grid turned any way, and a table does not.
    /// </summary>
    [TestCase(0f)]
    [TestCase(37f)]
    public async Task MeasuresWallsOnATurnedGrid(float gridDegrees)
    {
        var testMap = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var transformSystem = SEntMan.System<SharedTransformSystem>();
            var mapSystem = SEntMan.System<SharedMapSystem>();
            var (gridUid, gridComponent) = testMap.Grid;
            for (var x = -5; x <= 5; x++)
            for (var y = -5; y <= 5; y++)
                mapSystem.SetTile(gridUid, gridComponent, new Vector2i(x, y), testMap.Tile.Tile);

            for (var y = -1; y <= 1; y++)
                SEntMan.SpawnEntity(_wall, new EntityCoordinates(gridUid, 3.5f, y + 0.5f));
            SEntMan.SpawnEntity(_table, new EntityCoordinates(gridUid, 0.5f, 3.5f));

            transformSystem.SetWorldRotation(gridUid, Angle.FromDegrees(gridDegrees));
            var epicenter = transformSystem.ToMapCoordinates(new EntityCoordinates(gridUid, 0.5f, 0.5f));
            var reach = SEntMan.System<KsShockwaveReachSystem>().Measure(epicenter, transformSystem.GetWorldRotation(gridUid), OpenDistance);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(reach.GetDistance(Angle.Zero), Is.EqualTo(2.5f).Within(0.01f), "It went through the wall.");
                Assert.That(reach.GetDistance(Angle.FromDegrees(90f)), Is.EqualTo(OpenDistance).Within(0.01f), "A table stopped it.");
                Assert.That(reach.GetDistance(Angle.FromDegrees(180f)), Is.EqualTo(OpenDistance).Within(0.01f));
            }
        });
    }
}
