#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client._KS14.SurfaceMarks;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared._KS14.CCVar;
using Content.Shared._KS14.HitReaction;
using Content.Shared._KS14.Impacts;
using Content.Shared._KS14.Particles;
using Content.Shared._KS14.Projectiles;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Doors.Components;
using Content.Shared.Weapons.Melee.Events;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._KS14.SurfaceMarks;

/// <summary>
///     Hits leave marks on surfaces, on this client only: the right one for the hit, on the side that was hit, and never
///         too many.
/// </summary>
[TestOf(typeof(KsSurfaceMarksSystem))]
public sealed class KsSurfaceMarksTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";

    private const string Wall = "KsTestMarksWall";
    private const string GappedWall = "KsTestMarksGappedWall";
    private const string Door = "KsTestMarksDoor";
    private const string SlashWeapon = "KsTestMarksSlashWeapon";

    private const string HoleState = "hole_1";
    private const string ScorchState = "scorch_1";
    private const string SlashState = "slash_1";
    private const string SmallHoleState = "hole_small_1";
    private const string LargeHoleState = "hole_large_1";

    private const string EntryState = "hole_entry_mid_1";
    private const string ExitState = "hole_exit_mid_1";

    private const string RoundWall = "KsTestMarksRoundWall";
    private const string RoundPane = "KsTestMarksRoundPane";
    private const string ExitDebris = "KsTestMarksExitDebris";

    private const string SizedWall = "KsTestMarksSizedWall";
    private const string EndlessWall = "KsTestMarksEndlessWall";

    private static readonly ProtoId<DamageTypePrototype> PiercingDamage = "Piercing";
    private static readonly ProtoId<DamageTypePrototype> HeatDamage = "Heat";
    private static readonly ProtoId<DamageTypePrototype> BluntDamage = "Blunt";
    private static readonly ProtoId<DamageTypePrototype> SlashDamage = "Slash";
    private static readonly ProtoId<DamageTypePrototype> StructuralDamage = "Structural";

    [TestPrototypes]
    private const string Prototypes = @$"
- type: ksSurfaceMark
  id: KsTestHoleMark
  sprites:
  - sprite: _KS14/Effects/surface_marks.rsi
    state: {HoleState}

- type: ksSurfaceMark
  id: KsTestScorchMark
  sprites:
  - sprite: _KS14/Effects/surface_marks.rsi
    state: {ScorchState}

- type: ksSurfaceMark
  id: KsTestSlashMark
  orientation: AcrossBlow
  sprites:
  - sprite: _KS14/Effects/surface_marks.rsi
    state: {SlashState}

- type: ksImpactMaterial
  id: KsTestMarksMaterial
  smoke: null
  holeMark: KsTestHoleMark
  scorchMark: KsTestScorchMark
  slashMark: KsTestSlashMark

- type: entity
  id: {Wall}
  components:
  - type: Transform
    anchored: true
  - type: Sprite
    offset: 0, 0.5
    layers:
    - sprite: Structures/Walls/solid.rsi
      state: full
      offset: 0, -0.5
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
  - type: Damageable
  - type: Injurable
    damageContainer: StructuralInorganic
  - type: KsImpactSurface
    material: KsTestMarksMaterial

- type: entity
  parent: {Wall}
  id: {GappedWall}
  components:
  - type: KsImpactSurface
    marks: false

- type: entity
  parent: {Wall}
  id: {Door}
  components:
  - type: Appearance

- type: ksSurfaceMark
  id: KsTestSizedHoleMark
  sprites:
  - sprite: _KS14/Effects/surface_marks.rsi
    state: {HoleState}
  small:
    share: 0.1
    sprites:
    - sprite: _KS14/Effects/surface_marks.rsi
      state: {SmallHoleState}
  large:
    share: 0.5
    sprites:
    - sprite: _KS14/Effects/surface_marks.rsi
      state: {LargeHoleState}

- type: ksImpactMaterial
  id: KsTestSizedMarksMaterial
  smoke: null
  holeMark: KsTestSizedHoleMark

- type: entity
  parent: {Wall}
  id: {EndlessWall}
  components:
  - type: KsImpactSurface
    material: KsTestSizedMarksMaterial

- type: ksSurfaceMark
  id: KsTestEntryMark
  sprites:
  - sprite: _KS14/Effects/surface_marks.rsi
    state: {EntryState}

- type: ksSurfaceMark
  id: KsTestExitMark
  sprites:
  - sprite: _KS14/Effects/surface_marks.rsi
    state: {ExitState}

- type: ksParticles
  id: {ExitDebris}
  burst: 1
  count: 1
  spawning: 0
  oneShot: true
  lifespan: 5

- type: ksImpactMaterial
  id: KsTestRoundMarksMaterial
  smoke: null
  exitDebris:
  - {ExitDebris}
  holeMark: KsTestHoleMark
  entryMark: KsTestEntryMark
  exitMark: KsTestExitMark

- type: entity
  parent: {Wall}
  id: {RoundWall}
  components:
  - type: KsImpactSurface
    material: KsTestRoundMarksMaterial

- type: entity
  parent: {RoundWall}
  id: {RoundPane}
  components:
  - type: Fixtures
    fixtures:
      fix1:
        shape:
          !type:PhysShapeAabb
          bounds: ""-0.5,-0.5,0.5,-0.3""
        layer:
        - WallLayer

# The higher threshold comes first, as on real walls and windows.
- type: entity
  parent: {EndlessWall}
  id: {SizedWall}
  components:
  - type: Destructible
    thresholds:
    - trigger:
        !type:DamageTrigger
        damage: 300
      behaviors:
      - !type:DoActsBehavior
        acts: [ ""Destruction"" ]
    - trigger:
        !type:DamageTrigger
        damage: 100
      behaviors:
      - !type:DoActsBehavior
        acts: [ ""Destruction"" ]

- type: entity
  id: {SlashWeapon}
  components:
  - type: Item
  - type: MeleeWeapon
    damage:
      types:
        Slash: 5
";

    [Test]
    public async Task MarkSuitsTheHit()
    {
        await SpawnTarget(Wall);

        await Shoot(BluntDamage);
        Assert.That(MarkStates(), Is.Empty, "a blunt shot left a mark");

        await Shoot(PiercingDamage);
        await Shoot(HeatDamage);
        Assert.That(MarkStates(), Is.EqualTo(new[] { HoleState, ScorchState }));
    }

    /// <summary>
    ///     A hole is sized by the damage the shot dealt, not what it carried, over the damage that destroys the surface;
    ///         one that nothing destroys is measured as <see cref="KsSurfaceMarkHitsSystem.FallbackDestroyDamage"/>.
    /// </summary>
    [Test]
    public async Task HoleSizeFollowsTheShareOfDestroyDamage()
    {
        await SpawnTarget(SizedWall);
        await Shoot(PiercingDamage, dealt: 5);
        await Shoot(PiercingDamage, dealt: 20);
        await Shoot(PiercingDamage, dealt: 60);
        Assert.That(MarkStates(), Is.EqualTo(new[] { SmallHoleState, HoleState, LargeHoleState }));

        await SpawnTarget(EndlessWall);
        const int fallback = (int)KsSurfaceMarkHitsSystem.FallbackDestroyDamage;
        await Shoot(PiercingDamage, dealt: fallback / 20);
        await Shoot(PiercingDamage, dealt: fallback / 4);
        await Shoot(PiercingDamage, dealt: fallback);
        Assert.That(MarkStates(), Is.EqualTo(new[] { SmallHoleState, HoleState, LargeHoleState }));
    }

    [Test]
    public async Task SurfaceWithGapsGetsNoMarks()
    {
        await SpawnTarget(GappedWall);
        await Shoot(PiercingDamage);
        Assert.That(MarkStates(), Is.Empty);
    }

    /// <summary>
    ///     The wall is turned and its sprite offset, and the mark still lands just inside the face the shot hit.
    /// </summary>
    [Test]
    public async Task MarkIsOnTheSideThatWasHit()
    {
        await SpawnTarget(Wall);
        await Server.WaitPost(() => Transform.SetLocalRotation(STarget!.Value, Angle.FromDegrees(90)));
        await RunTicks(5);

        // Each goes in to a random depth.
        for (var shot = 0; shot < KsSurfaceMarksSystem.MaxPerSurface; shot++)
        {
            await Shoot(PiercingDamage, Vector2.UnitX);
        }

        var positions = await MarkPositions();
        Assert.Multiple(() =>
        {
            Assert.That(positions.Select(position => position.X), Is.Not.Empty.And.All.InRange(-0.5f, -0.1f), "a shot flying east should mark the west side");
            Assert.That(positions.Select(position => position.Y), Is.All.InRange(-0.1f, 0.1f), "the mark should be level with the shot");
        });
    }

    /// <summary>
    ///     A round that stays leaves the plain hole, as what is no round does. One that goes through leaves others, one in
    ///         either face, and throws debris out of the far one.
    /// </summary>
    [Test]
    public async Task RoundMarksTheFacesItWentThrough()
    {
        await SpawnTarget(RoundWall);
        await Shoot(PiercingDamage);
        await Shoot(PiercingDamage, outcome: KsRoundOutcome.Embedded);
        Assert.That(MarkStates(), Is.EqualTo(new[] { HoleState, HoleState }));
        Assert.That(ExitDebrisOffsets(), Is.Empty, "nothing came out of the far side");

        await Shoot(PiercingDamage, Vector2.UnitX, outcome: KsRoundOutcome.Exited);
        Assert.That(MarkStates(), Is.EqualTo(new[] { HoleState, HoleState, EntryState, ExitState }));

        var positions = await MarkPositions();
        Assert.Multiple(() =>
        {
            Assert.That(positions[2].X, Is.InRange(-0.5f, -0.1f), "a round flying east comes in by the west face");
            Assert.That(positions[3].X, Is.InRange(0.1f, 0.5f), "and goes out by the east one");
            Assert.That(ExitDebrisOffsets().Single().X, Is.InRange(0.5f, 0.6f), "its debris comes off the east face");
        });
    }

    /// <summary>
    ///     The faces of a thin pane are too near each other to hold a hole each.
    /// </summary>
    [Test]
    public async Task ThinPaneHasOneHoleThrough()
    {
        await SpawnTarget(RoundPane);
        await Shoot(PiercingDamage, outcome: KsRoundOutcome.Exited);
        Assert.That(MarkStates(), Is.EqualTo(new[] { ExitState }));
    }

    [Test]
    public async Task OldestMarksGoFirst()
    {
        await SpawnTarget(Wall);
        await Shoot(HeatDamage);
        await RunTicks(1);

        for (var shot = 0; shot < KsSurfaceMarksSystem.MaxPerSurface; shot++)
        {
            await Shoot(PiercingDamage);
        }

        Assert.That(MarkStates(), Is.EqualTo(Enumerable.Repeat(HoleState, KsSurfaceMarksSystem.MaxPerSurface)),
            "the oldest mark should make way for one too many");

        // The limit on all surfaces together drops the oldest wherever it is.
        var first = Target;
        await RunTicks(1);
        await SpawnTarget(Wall);
        await Client.WaitPost(() => Client.CfgMan.SetCVar(KsCCVars.SurfaceMarksMax, 2));
        await Shoot(HeatDamage);
        Assert.That(MarkStates(), Is.EqualTo(new[] { ScorchState }));
        Target = first;
        Assert.That(MarkStates(), Is.EqualTo(new[] { HoleState }));

        await Client.WaitPost(() => Client.CfgMan.SetCVar(KsCCVars.SurfaceMarksMax, 0));
        await Shoot(PiercingDamage);
        Assert.That(MarkStates(), Is.Empty, "0 should turn marks off");
    }

    [Test]
    public async Task MarkFadesAndGoes()
    {
        const float lifetime = 8f;
        await Client.WaitPost(() => Client.CfgMan.SetCVar(KsCCVars.SurfaceMarksLifetime, lifetime));
        await SpawnTarget(Wall);
        await Shoot(PiercingDamage);

        await RunSeconds(lifetime / 2);
        await FadeMarks();
        Assert.That(MarkLayers().Single().Color.A, Is.EqualTo(1f), "it should stay whole for most of its life");

        await RunSeconds(lifetime * 0.4f);
        await FadeMarks();
        Assert.That(MarkLayers().Single().Color.A, Is.InRange(0.01f, 0.9f), "it should be fading near its end");

        await RunSeconds(lifetime * 0.2f);
        Assert.Multiple(() =>
        {
            Assert.That(MarkLayers(), Is.Empty);
            Assert.That(CEntMan.HasComponent<KsSurfaceMarksComponent>(CTarget!.Value), Is.False);
        });
    }

    [Test]
    public async Task MarksAreHiddenWhileADoorIsOpen()
    {
        await SpawnTarget(Door);
        await Shoot(PiercingDamage);
        Assert.That(MarkLayers().Single().Visible, Is.True);

        await SetDoorState(DoorState.Open);
        Assert.That(MarkLayers().Single().Visible, Is.False);

        await SetDoorState(DoorState.Closed);
        Assert.That(MarkLayers().Single().Visible, Is.True);
    }

    [Test]
    public async Task BladeSlashesAWallOnce()
    {
        await SpawnTarget(Wall);
        var weaponNetEntity = await PlaceInHands(SlashWeapon);
        await SetCombatMode(true);
        await RunSeconds(2f); // any attack cooldown

        await Client.WaitPost(() => CEntMan.RaisePredictiveEvent(new LightAttackEvent(Target, weaponNetEntity, TargetCoords)));
        await RunTicks(30);

        Assert.That(MarkStates(), Is.EqualTo(new[] { SlashState }));
    }

    /// <summary>
    ///     A fire axe does far more structural damage than it slashes, and cuts all the same.
    /// </summary>
    [Test]
    public void StructuralDamageDoesNotHideTheBlade()
    {
        var damage = new DamageSpecifier();
        damage.DamageDict[SlashDamage] = 10;
        damage.DamageDict[StructuralDamage] = 40;
        Assert.That(KsSharedHitReactionSystem.GetImpact(damage), Is.EqualTo(KsMeleeImpact.Slash));
    }

    /// <summary>
    ///     Plays a shot into the middle of the target's face on this client, as a bullet's or a hitscan's hit does.
    /// </summary>
    /// <param name="dealt">How much of it got through, if not all.</param>
    private async Task Shoot(ProtoId<DamageTypePrototype> damageType, Vector2? direction = null, int? dealt = null, KsRoundOutcome outcome = KsRoundOutcome.None)
    {
        var damage = new DamageSpecifier();
        damage.DamageDict[damageType] = 10;
        var dealtDamage = new DamageSpecifier();
        dealtDamage.DamageDict[damageType] = dealt ?? 10;
        await Client.WaitPost(() =>
        {
            var targetUid = CTarget!.Value;
            CEntMan.System<KsImpactSurfaceSystem>()
                .PlayImpact(targetUid, CEntMan.GetComponent<TransformComponent>(targetUid).Coordinates, direction ?? Vector2.UnitY, damage, dealtDamage, outcome);
        });
    }

    /// <summary>
    ///     Fades the target's marks as drawing them does, for an eye that sees every side.
    /// </summary>
    private async Task FadeMarks()
    {
        await Client.WaitPost(() =>
        {
            var target = CEntMan.System<SharedTransformSystem>().GetMapCoordinates(CTarget!.Value);
            CEntMan.System<KsSurfaceMarkFadingSystem>().FadeMarks(target.MapId, Box2.CenteredAround(target.Position, Vector2.One), eyeState: null);
        });
    }

    /// <summary>
    ///     Where the target's marks are from its middle, in the world, oldest first.
    /// </summary>
    private async Task<List<Vector2>> MarkPositions()
    {
        var positions = new List<Vector2>();
        await Client.WaitPost(() =>
        {
            var spriteComponent = CEntMan.GetComponent<SpriteComponent>(CTarget!.Value);
            var transformSystem = CEntMan.System<SharedTransformSystem>();
            foreach (var layer in MarkLayers())
            {
                var local = Vector2.Transform(Vector2.Transform(Vector2.Zero, layer.LocalMatrix), spriteComponent.LocalMatrix);
                positions.Add(Vector2.Transform(local, transformSystem.GetWorldMatrix(CTarget!.Value)) - transformSystem.GetWorldPosition(CTarget.Value));
            }
        });

        return positions;
    }

    /// <summary>
    ///     Where debris was thrown off the target's far side, from its middle.
    /// </summary>
    private List<Vector2> ExitDebrisOffsets()
    {
        var offsets = new List<Vector2>();
        var transformSystem = CEntMan.System<SharedTransformSystem>();
        var query = CEntMan.AllEntityQueryEnumerator<KsParticlesComponent>();
        while (query.MoveNext(out var uid, out var particlesComponent))
        {
            if (particlesComponent.Prototype?.Id == ExitDebris)
                offsets.Add(transformSystem.GetWorldPosition(uid) - transformSystem.GetWorldPosition(CTarget!.Value));
        }

        return offsets;
    }

    private async Task SetDoorState(DoorState state)
    {
        await Server.WaitPost(() => SEntMan.System<SharedAppearanceSystem>().SetData(STarget!.Value, DoorVisuals.State, state));
        await RunTicks(10);
    }

    /// <summary>
    ///     The sprite layers of the target's marks, oldest first.
    /// </summary>
    private List<SpriteComponent.Layer> MarkLayers()
    {
        var spriteComponent = CEntMan.GetComponent<SpriteComponent>(CTarget!.Value);
        return spriteComponent.AllLayers
            .OfType<SpriteComponent.Layer>()
            .Where(layer => layer.ActualRsi?.Path.ToString().EndsWith("surface_marks.rsi", StringComparison.Ordinal) == true)
            .ToList();
    }

    private List<string?> MarkStates()
    {
        return MarkLayers().Select(layer => layer.State.Name).ToList();
    }
}
