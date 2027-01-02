#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client._KS14.ArcVisibility;
using Content.Client._KS14.SurfaceMarks;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared._KS14.CCVar;
using Content.Shared._KS14.Impacts;
using Content.Shared._KS14.Projectiles;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.GameObjects;
using Robust.Shared.Graphics;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._KS14.SurfaceMarks;

/// <summary>
///     Marks are seen from the side they are on, unless the surface can be seen through. The headless client draws no
///         overlays, so this looks for itself, as <see cref="KsSurfaceMarkFadingOverlay"/> does for a viewport.
/// </summary>
[TestOf(typeof(KsSurfaceMarkFadingSystem))]
public sealed class KsSurfaceMarkFadingTest : InteractionTest
{
    private const string OpaqueWall = "KsTestFadingOpaqueWall";
    private const string ClearWall = "KsTestFadingClearWall";

    private static readonly ProtoId<DamageTypePrototype> PiercingDamage = "Piercing";

    [TestPrototypes]
    private const string Prototypes = @$"
- type: ksSurfaceMark
  id: KsTestFadingMark
  sprites:
  - sprite: _KS14/Effects/surface_marks.rsi
    state: hole_1

- type: ksImpactMaterial
  id: KsTestFadingMaterial
  smoke: null
  holeMark: KsTestFadingMark
  entryMark: KsTestFadingMark
  exitMark: KsTestFadingMark

- type: entity
  id: {ClearWall}
  components:
  - type: Transform
    anchored: true
  - type: Sprite
    sprite: Structures/Walls/solid.rsi
    state: full
  - type: Physics
    bodyType: Static
  - type: Fixtures
    fixtures:
      fix1:
        shape:
          !type:PhysShapeAabb
          bounds: ""-0.5,-0.5,0.5,0.5""
        layer:
        - WallLayer
  - type: KsImpactSurface
    material: KsTestFadingMaterial

- type: entity
  parent: {ClearWall}
  id: {OpaqueWall}
  components:
  - type: Occluder
";

    /// <summary>
    ///     Whichever way the wall and the camera are turned.
    /// </summary>
    [Test]
    public async Task MarkIsSeenFromItsOwnSide([Values(0, 90)] int wallDegrees, [Values(0, 90)] int eyeDegrees)
    {
        await SpawnTurnedTarget(OpaqueWall, wallDegrees);

        foreach (var side in new[] { Direction.South, Direction.East, Direction.North, Direction.West })
        {
            await ShootFrom(side);
            await LookFrom(side, eyeDegrees);
            Assert.That((await MarkAlphas())[^1], Is.EqualTo(1f), $"shot from the {side}, seen from there");
            await LookFrom(side.GetOpposite(), eyeDegrees);
            Assert.That((await MarkAlphas())[^1], Is.EqualTo(0f), $"shot from the {side}, seen from the far side");
        }
    }

    [Test]
    public async Task ExitHoleIsOnTheFarSide()
    {
        await SpawnTurnedTarget(OpaqueWall, 0);
        await ShootFrom(Direction.West, KsRoundOutcome.Exited);

        await LookFrom(Direction.West);
        Assert.That(await MarkAlphas(), Is.EqualTo(new[] { 1f, 0f }), "the shooter sees where the round went in");
        await LookFrom(Direction.East);
        Assert.That(await MarkAlphas(), Is.EqualTo(new[] { 0f, 1f }), "the far side shows where it came out");
    }

    [Test]
    public async Task BothSidesAreSeenThroughAClearWallOrWithoutFov()
    {
        await SpawnTurnedTarget(ClearWall, 0);
        await ShootFrom(Direction.West);
        await LookFrom(Direction.East);
        Assert.That(await MarkAlphas(), Is.EqualTo(new[] { 1f }), "a wall that can be seen through has no hidden side");

        await SpawnTurnedTarget(OpaqueWall, 0);
        await ShootFrom(Direction.West);
        await LookFrom(Direction.East);
        Assert.That(await MarkAlphas(), Is.EqualTo(new[] { 0f }));
        await LookFrom(null);
        Assert.That(await MarkAlphas(), Is.EqualTo(new[] { 1f }), "an eye without FOV sees every side");
    }

    /// <summary>
    ///     An old mark is faint from its own side and still hidden from the other.
    /// </summary>
    [Test]
    public async Task AgeAndSideFadeTogether()
    {
        const float lifetime = 8f;
        await Client.WaitPost(() => Client.CfgMan.SetCVar(KsCCVars.SurfaceMarksLifetime, lifetime));
        await SpawnTurnedTarget(OpaqueWall, 0);
        await ShootFrom(Direction.West);
        await RunSeconds(lifetime * 0.9f);

        await LookFrom(Direction.West);
        Assert.That((await MarkAlphas()).Single(), Is.InRange(0.01f, 0.9f));
        await LookFrom(Direction.East);
        Assert.That((await MarkAlphas()).Single(), Is.EqualTo(0f));
    }

    private async Task SpawnTurnedTarget(string prototype, int degrees)
    {
        await SpawnTarget(prototype);
        await Server.WaitPost(() => Transform.SetLocalRotation(STarget!.Value, Angle.FromDegrees(degrees)));
        await RunTicks(5);
    }

    private async Task ShootFrom(Direction side, KsRoundOutcome outcome = KsRoundOutcome.None)
    {
        var damage = new DamageSpecifier();
        damage.DamageDict[PiercingDamage] = 10;
        await Client.WaitPost(() =>
        {
            var targetUid = CTarget!.Value;
            CEntMan.System<KsImpactSurfaceSystem>()
                .PlayImpact(targetUid, CEntMan.GetComponent<TransformComponent>(targetUid).Coordinates, -side.ToVec(), damage, damage, outcome);
        });
    }

    /// <summary>
    ///     Fades the marks for an eye some way off the target, or, for no side, for one that sees every side.
    /// </summary>
    private async Task LookFrom(Direction? side, int eyeDegrees = 0)
    {
        await Client.WaitPost(() =>
        {
            var target = CEntMan.System<SharedTransformSystem>().GetMapCoordinates(CTarget!.Value);
            ArcVisibilityEyeState? eyeState = null;
            if (side is { } direction)
            {
                var eye = new Eye
                {
                    Position = new MapCoordinates(target.Position + direction.ToVec() * 3f, target.MapId),
                    Rotation = Angle.FromDegrees(eyeDegrees),
                };
                // As a viewport's GetWorldToLocalMatrix has it.
                eye.GetViewMatrix(out var viewMatrix, new Vector2(EyeManager.PixelsPerMeter, -EyeManager.PixelsPerMeter));
                eyeState = new ArcVisibilityEyeState(viewMatrix, Vector2.Transform(eye.Position.Position, viewMatrix), eye.Rotation);
            }

            CEntMan.System<KsSurfaceMarkFadingSystem>().FadeMarks(target.MapId, Box2.CenteredAround(target.Position, Vector2.One), eyeState);
        });
    }

    /// <summary>
    ///     How opaque each of the target's marks is, oldest first.
    /// </summary>
    private async Task<List<float>> MarkAlphas()
    {
        var alphas = new List<float>();
        await Client.WaitPost(() =>
        {
            var targetUid = CTarget!.Value;
            var spriteSystem = CEntMan.System<SpriteSystem>();
            foreach (var mark in CEntMan.GetComponent<KsSurfaceMarksComponent>(targetUid).Marks)
            {
                Assert.That(spriteSystem.TryGetLayer(targetUid, mark.LayerKey, out var layer, logMissing: true));
                alphas.Add(layer!.Color.A);
            }
        });

        return alphas;
    }
}
