#nullable enable
using System;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Content.IntegrationTests.Fixtures;
using Content.Shared._KS14.Explosion.Visuals;
using NUnit.Framework;
using Robust.Shared.ContentPack;
using Robust.Shared.Serialization.TypeSerializers.Implementations;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace Content.IntegrationTests.Tests._KS14.Explosion;

/// <summary>
///     The fireball art of every explosion look. A floor may be seen breaking in the fire's first frame, so that frame
///         must already burn.
/// </summary>
[TestFixture]
public sealed class KsExplosionFireSpriteTest : GameTest
{
    /// <summary>
    ///     The least light in the first frame, as a share of the brightest frame's.
    /// </summary>
    private const double MinFirstFrameShare = 0.5;

    [Test]
    public async Task FirstFrameAlreadyBurns()
    {
        var client = Pair.Client;
        await client.WaitAssertion(() =>
        {
            var resources = client.ResolveDependency<IResourceManager>();
            var sprites = CProtoMan.EnumeratePrototypes<KsExplosionVisualsPrototype>()
                .Select(visuals => visuals.FireSprite)
                .OfType<Robust.Shared.Utility.SpriteSpecifier.Rsi>()
                .Select(sprite => (Path: SpriteSpecifierSerializer.TextureRoot / sprite.RsiPath, State: sprite.RsiState))
                .Distinct()
                .ToList();

            Assert.That(sprites, Is.Not.Empty);
            foreach (var (path, state) in sprites)
            {
                using var meta = JsonDocument.Parse(resources.ContentFileRead(path / "meta.json"));
                var size = meta.RootElement.GetProperty("size");
                var width = size.GetProperty("x").GetInt32();
                var height = size.GetProperty("y").GetInt32();

                using var stream = resources.ContentFileRead(path / $"{state}.png");
                using var image = Image.Load<Rgba32>(stream);
                var light = new double[image.Width / width * (image.Height / height)];
                for (var x = 0; x < image.Width; x++)
                {
                    for (var y = 0; y < image.Height; y++)
                    {
                        var pixel = image[x, y];
                        var frame = y / height * (image.Width / width) + x / width;
                        light[frame] += pixel.A * Math.Max(pixel.R, Math.Max(pixel.G, pixel.B));
                    }
                }

                Assert.That(light[0], Is.GreaterThanOrEqualTo(light.Max() * MinFirstFrameShare),
                    $"{path}, state '{state}', starts out too faint to be seen.");
            }
        });
    }
}
