#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client._KS14.SurfaceMarks;
using Content.Client.Clickable;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared._KS14.Impacts;
using Content.Shared._KS14.SurfaceMarks;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.GameObjects;
using Robust.Shared.Graphics;
using Robust.Shared.Graphics.RSI;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._KS14.SurfaceMarks;

/// <summary>
///     No mark is drawn past the sprite of what it is on.
/// </summary>
[TestOf(typeof(KsSurfaceMarkLayerSystem))]
public sealed class KsSurfaceMarkFitTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true };

    private static readonly EntProtoId WallPrototype = "WallSolid";
    private static readonly EntProtoId ThinWindowPrototype = "WindowDirectional";
    private static readonly ProtoId<KsSurfaceMarkPrototype> LargestMark = "KsRoundExitWood";

    /// <summary>
    ///     Everything in the game that holds marks, turned each way, hit from every side and at its corners by what leaves
    ///         the largest marks on it. Whether a pixel is on it is asked of what decides what a click hits, which counts one
    ///         up to two pixels off.
    /// </summary>
    [Test]
    public async Task MarksStayOnEverythingThatHoldsThem()
    {
        var testMap = await Pair.CreateTestMap();
        await Pair.RunTicksSync(5);

        await Client.WaitAssertion(() =>
        {
            var gridUid = Pair.ToClientUid(testMap.Grid);
            var outside = new SortedSet<string>();
            var unmarked = new SortedSet<string>();
            var checkedCount = 0;

            foreach (var prototype in CProtoMan.EnumeratePrototypes<EntityPrototype>())
            {
                if (prototype.Abstract ||
                    !prototype.TryComp<KsImpactSurfaceComponent>(out var surfaceComponent, CEntMan.ComponentFactory) ||
                    !surfaceComponent.Marks ||
                    CProtoMan.Index(surfaceComponent.Material).HoleMark == null ||
                    !prototype.TryComp<TransformComponent>(out var prototypeTransform, CEntMan.ComponentFactory) ||
                    !prototypeTransform.Anchored ||
                    !prototype.HasComp<ClickableComponent>(CEntMan.ComponentFactory))
                    continue;

                checkedCount++;
                var rotation = Angle.FromDegrees(90 * (checkedCount % 4));
                var uid = CEntMan.SpawnEntity(prototype.ID, new EntityCoordinates(gridUid, 0.5f, 0.5f));
                CEntMan.System<SharedTransformSystem>().SetLocalRotation(uid, rotation);

                HitFromEverySide(uid, CProtoMan.Index(surfaceComponent.Material));
                var layers = MarkLayers(uid);
                if (layers.Count == 0)
                    unmarked.Add(prototype.ID);
                else if (!AllOnSprite(uid, layers))
                    outside.Add(prototype.ID);

                CEntMan.DeleteEntity(uid);
            }

            Assert.Multiple(() =>
            {
                Assert.That(checkedCount, Is.GreaterThan(0));
                Assert.That(outside, Is.Empty, $"marks stuck out of these: {string.Join(", ", outside)}");
                Assert.That(unmarked, Is.Empty, $"no mark fitted on these: {string.Join(", ", unmarked)}");
            });
        });
    }

    /// <summary>
    ///     To the pixel, on the two plainest shapes: a whole tile, and a strip along one side of it.
    /// </summary>
    [Test]
    public async Task LargestMarkIsInsideAWallAndAThinWindow([Values] bool thinWindow, [Values(0, 90, 180, 270)] int degrees)
    {
        var testMap = await Pair.CreateTestMap();
        await Pair.RunTicksSync(5);

        await Client.WaitAssertion(() =>
        {
            var uid = CEntMan.SpawnEntity(thinWindow ? ThinWindowPrototype : WallPrototype, new EntityCoordinates(Pair.ToClientUid(testMap.Grid), 0.5f, 0.5f));
            CEntMan.System<SharedTransformSystem>().SetLocalRotation(uid, Angle.FromDegrees(degrees));

            // The window is drawn about as wide as its fixture, which is along its south side.
            var bounds = CEntMan.System<EntityLookupSystem>().GetAABBNoContainer(uid, Vector2.Zero, Angle.Zero).Enlarged(0.001f);
            if (thinWindow)
                bounds.Top += 2f / EyeManager.PixelsPerMeter;

            foreach (var direction in Sides)
            {
                CEntMan.System<KsSurfaceMarksSystem>().AddMark(uid, LargestMark, Entry(uid, direction), direction, damageShare: 1f);
            }

            var layers = MarkLayers(uid);
            Assert.That(layers, Has.Count.EqualTo(Sides.Length));
            foreach (var layer in layers)
            {
                Assert.That(DrawnPositions(uid, layer).Where(position => !bounds.Contains(position)), Is.Empty);
            }
        });
    }

    private static readonly Vector2[] Sides =
    [
        new(1f, 0f), new(-1f, 0f), new(0f, 1f), new(0f, -1f),
        new(1f, 1f), new(-1f, 1f), new(1f, -1f), new(-1f, -1f),
    ];

    private void HitFromEverySide(EntityUid uid, KsImpactMaterialPrototype material)
    {
        var marks = new[] { material.HoleMark, material.ExitMark, material.SlashMark, material.ScorchMark };
        var hit = 0;
        foreach (var direction in Sides)
        {
            if (marks[hit++ % marks.Length] is { } mark)
                CEntMan.System<KsSurfaceMarksSystem>().AddMark(uid, mark, Entry(uid, direction), direction, damageShare: 1f);
        }
    }

    /// <summary>
    ///     Just off the tile, on the side a hit in <paramref name="direction"/> comes from: in line with its middle, or its
    ///         corner.
    /// </summary>
    private EntityCoordinates Entry(EntityUid uid, Vector2 direction)
    {
        return CEntMan.GetComponent<TransformComponent>(uid).Coordinates.Offset(-direction * 0.55f);
    }

    private List<SpriteComponent.Layer> MarkLayers(EntityUid uid)
    {
        var layers = new List<SpriteComponent.Layer>();
        if (!CEntMan.TryGetComponent<KsSurfaceMarksComponent>(uid, out var marksComponent))
            return layers;

        foreach (var mark in marksComponent.Marks)
        {
            Assert.That(CEntMan.System<SpriteSystem>().TryGetLayer(uid, mark.LayerKey, out var layer, logMissing: true));
            layers.Add(layer!);
        }

        return layers;
    }

    private bool AllOnSprite(EntityUid uid, List<SpriteComponent.Layer> layers)
    {
        // Or a mark would be found on itself.
        foreach (var layer in layers)
        {
            CEntMan.System<SpriteSystem>().LayerSetVisible(layer, false);
        }

        Entity<ClickableComponent?, SpriteComponent, TransformComponent?, Client.Sprite.FadingSpriteComponent?> entity = (uid, null, CEntMan.GetComponent<SpriteComponent>(uid), null, null);
        var matrix = CEntMan.System<SharedTransformSystem>().GetWorldMatrix(uid);
        return layers.All(layer => DrawnPositions(uid, layer).All(position =>
            new[] { 0, 90 }.All(eyeDegrees => CEntMan.System<ClickableSystem>().CheckClick(
                entity,
                Vector2.Transform(position, matrix),
                new Eye { Rotation = Angle.FromDegrees(eyeDegrees) },
                excludeFaded: false,
                out _, out _, out _))));
    }

    /// <summary>
    ///     The middles of the pixels a mark draws on, in the frame of what it is on.
    /// </summary>
    private List<Vector2> DrawnPositions(EntityUid uid, SpriteComponent.Layer layer)
    {
        var clickMapManager = Client.ResolveDependency<IClickMapManager>();
        var matrix = layer.LocalMatrix * CEntMan.GetComponent<SpriteComponent>(uid).LocalMatrix;
        var texture = layer.ActualState?.GetFrame(RsiDirection.South, 0) ?? layer.Texture!;
        var positions = new List<Vector2>();

        // A cut mark is a part of a frame, whose pixels are only known by the state it is from.
        var (state, corner) = FindState((AtlasTexture)texture);
        for (var x = 0; x < texture.Width; x++)
        {
            for (var y = 0; y < texture.Height; y++)
            {
                if (clickMapManager.IsOpaque(state.RSI, state.StateId, RsiDirection.South, 0, corner + new Vector2i(x, y)))
                    positions.Add(Vector2.Transform(new Vector2(x + 0.5f - texture.Width / 2f, texture.Height / 2f - y - 0.5f) / EyeManager.PixelsPerMeter, matrix));
            }
        }

        Assert.That(positions, Is.Not.Empty, "a mark that draws nothing");
        return positions;
    }

    private (RSI.State State, Vector2i Corner) FindState(AtlasTexture texture)
    {
        var spriteSystem = CEntMan.System<SpriteSystem>();
        foreach (var mark in CProtoMan.EnumeratePrototypes<KsSurfaceMarkPrototype>())
        {
            foreach (var sprite in mark.Sprites.Concat(mark.Small?.Sprites ?? []).Concat(mark.Large?.Sprites ?? []))
            {
                var state = spriteSystem.GetState(sprite);
                var frame = (AtlasTexture)state.GetFrame(RsiDirection.South, 0);
                if (frame.SourceTexture == texture.SourceTexture && frame.SubRegion.Contains(texture.SubRegion.Center))
                    return (state, (Vector2i)(texture.SubRegion.TopLeft - frame.SubRegion.TopLeft));
            }
        }

        throw new KeyNotFoundException("not the sprite of any mark");
    }
}
