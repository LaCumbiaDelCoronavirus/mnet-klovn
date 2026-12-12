#nullable enable
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.Server.Parallax;
using Content.Shared.Parallax.Biomes;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._KS14.Biome;

public sealed class KsBiomeChunkLoadTest : GameTest
{
    private static readonly ProtoId<BiomeTemplatePrototype> BiomeTemplate = "Snow";

    private async Task<(EntityUid Planet, EntityUid Player, MapId MapId)> Setup()
    {
        var map = await Pair.CreateTestMap();
        EntityUid planet = default;
        EntityUid player = default;
        await Server.WaitPost(() =>
        {
            Server.EntMan.DeleteEntity(map.Grid);
            planet = map.MapUid;
            Server.System<BiomeSystem>().EnsurePlanet(planet, Server.ProtoMan.Index(BiomeTemplate), seed: 7);
            player = Server.EntMan.SpawnEntity(null, new MapCoordinates(0f, 0f, map.MapId));
            Server.PlayerMan.SetAttachedEntity(ServerSession!, player);
        });
        return (planet, player, map.MapId);
    }

    /// <summary>
    ///     The player walks and teleports across chunks, calling BiomeSystem.Update directly and timing it.
    ///         Reports max and p95 milliseconds per update.
    /// </summary>
    [TestCase(0f)]
    [TestCase(2f)]
    public async Task ChunkLoadUpdateTimes(float budgetMs)
    {
        var (planet, player, _) = await Setup();
        var transform = Server.System<SharedTransformSystem>();
        var biomeSystem = Server.System<BiomeSystem>();
        Server.CfgMan.SetCVar(Content.Shared._KS14.CCVar.KsCCVars.BiomeChunkLoadBudgetMs, budgetMs);
        var times = new List<double>();
        var loaded = 0;
        var totalMs = 0d;

        await Server.WaitPost(() =>
        {
            // Warm-up far away with no budget, so JIT and caches are not measured.
            Server.CfgMan.SetCVar(Content.Shared._KS14.CCVar.KsCCVars.BiomeChunkLoadBudgetMs, 0f);
            transform.SetWorldPosition(player, new Vector2(-9000f, 9000f));
            for (var warm = 0; warm < 3; warm++)
            {
                biomeSystem.Update(0.016f);
                transform.SetWorldPosition(player, new Vector2(-9000f + 40f * (warm + 1), 9000f));
            }

            transform.SetWorldPosition(player, Vector2.Zero);
            Server.CfgMan.SetCVar(Content.Shared._KS14.CCVar.KsCCVars.BiomeChunkLoadBudgetMs, budgetMs);
            biomeSystem.Update(0.016f);
            for (var step = 1; step <= 120; step++)
            {
                // Mix of walking (one chunk) and teleporting (a whole new view).
                var distance = step % 10 == 0 ? 64f : 8f;
                var position = transform.GetWorldPosition(player);
                transform.SetWorldPosition(player, position + new Vector2(distance, 0f));
                var before = new HashSet<Vector2i>(Server.EntMan.GetComponent<BiomeComponent>(planet).LoadedChunks);

                var watch = Stopwatch.StartNew();
                biomeSystem.Update(0.016f);
                watch.Stop();

                times.Add(watch.Elapsed.TotalMilliseconds);
                totalMs += watch.Elapsed.TotalMilliseconds;
                loaded += Server.EntMan.GetComponent<BiomeComponent>(planet).LoadedChunks.Count(c => !before.Contains(c));
            }
        });

        TestContext.Out.WriteLine($"BIOMESTEPS {string.Join(' ', times.Select((t, i) => (t, i)).Where(x => x.t > 25).Select(x => $"{x.i}:{x.t:F0}"))}");
        times.Sort();
        var p95 = times[(int)(times.Count * 0.95)];
        TestContext.Out.WriteLine($"BIOMEBENCH budget {budgetMs} max {times.Max():F2} ms p95 {p95:F2} ms mean {times.Average():F2} ms chunks loaded {loaded} in {totalMs:F0} ms = {loaded / (totalMs / 1000d):F1} chunks/s");
    }

    /// <summary>
    ///     However far the player jumps, and whatever the per-tick budget, the chunk they stand in is generated
    ///         in the same update, so there is never an ungenerated tile under their feet.
    /// </summary>
    [Test]
    public async Task ChunkUnderPlayerLoadsSameUpdate()
    {
        var (planet, player, _) = await Setup();
        var transform = Server.System<SharedTransformSystem>();
        var biomeSystem = Server.System<BiomeSystem>();
        var mapSystem = Server.System<SharedMapSystem>();

        await Server.WaitAssertion(() =>
        {
            Server.CfgMan.SetCVar(Content.Shared._KS14.CCVar.KsCCVars.BiomeChunkLoadBudgetMs, 0.001f);

            for (var step = 0; step < 25; step++)
            {
                var position = new Vector2(step * 83f - 400f, step * -47f + 200f);
                transform.SetWorldPosition(player, position);
                biomeSystem.Update(0.016f);

                var tile = new Vector2i((int)MathF.Floor(position.X), (int)MathF.Floor(position.Y));
                var grid = Server.EntMan.GetComponent<MapGridComponent>(planet);
                Assert.That(mapSystem.TryGetTileRef(planet, grid, tile, out var tileRef) && !tileRef.Tile.IsEmpty,
                    Is.True, $"no ground under the player at {tile} in the update they arrived");
            }

            // The tiny budget really did defer the others.
            var biome = Server.EntMan.GetComponent<BiomeComponent>(planet);
            Assert.That(biome.LoadedChunks.Count, Is.LessThan(25 * 16), "the budget deferred nothing");
        });
    }
}
