using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client._KS14.SurfaceMarks;
using NUnit.Framework;
using Robust.Client.Graphics;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._KS14.SurfaceMarks;

[TestFixture, TestOf(typeof(KsSurfaceMarkPlacement))]
public sealed class KsSurfaceMarkPlacementTest
{
    private static readonly Box2 Wall = Box2.CenteredAround(Vector2.Zero, Vector2.One);

    /// <summary>
    ///     A mark four pixels square in the middle of a sprite eight across.
    /// </summary>
    private static readonly Vector2i SpriteSize = new(8, 8);
    private static readonly List<KsSurfaceMarkPlacement.MarkPixel> Mark = (
        from x in Enumerable.Range(2, 4)
        from y in Enumerable.Range(2, 4)
        select new KsSurfaceMarkPlacement.MarkPixel(new Vector2i(x, y), new Vector2(x - 3.5f, 3.5f - y) / EyeManager.PixelsPerMeter)).ToList();

    [Test]
    public void GoesInFromTheFaceThatWasHit()
    {
        var position = KsSurfaceMarkPlacement.GetPosition(Wall, new Vector2(0f, -0.5f), new Vector2(0f, 3f), depth: 0.25f, sideways: 0.125f);
        Assert.That(position, Is.EqualTo(new Vector2(-0.125f, -0.25f)));
    }

    /// <summary>
    ///     By where the hit was, not which way it went: a slanting one is still on the face it met.
    /// </summary>
    [TestCase(0.45f, -0.55f, Direction.South)]
    [TestCase(0.55f, 0.45f, Direction.East)]
    [TestCase(-0.45f, 0.55f, Direction.North)]
    [TestCase(-0.55f, -0.45f, Direction.West)]
    public void IsOnTheNearestFace(float x, float y, Direction face)
    {
        Assert.That(KsSurfaceMarkPlacement.GetFace(Wall, new Vector2(x, y)).GetCardinalDir(), Is.EqualTo(face));
    }

    [Test]
    public void MovesNoFurtherThanItMustToFit()
    {
        // Drawn on a tile, less a corner.
        bool IsDrawn(Vector2i pixel) => pixel is { X: >= -16 and < 16, Y: >= -16 and < 16 } && pixel.X + pixel.Y < 28;

        var middle = KsSurfaceMarkPlacement.Fit(Mark, Vector2.Zero, IsDrawn);
        var edge = KsSurfaceMarkPlacement.Fit(Mark, new Vector2(-0.5f, 0f), IsDrawn);
        var corner = KsSurfaceMarkPlacement.Fit(Mark, new Vector2(0.5f, 0.5f), IsDrawn);

        Assert.Multiple(() =>
        {
            Assert.That(middle, Is.EqualTo(Vector2.Zero));
            Assert.That(edge, Is.EqualTo(new Vector2(-14f, 0f) / EyeManager.PixelsPerMeter));
            Assert.That(KsSurfaceMarkPlacement.Crop(Mark, corner, SpriteSize, IsDrawn), Is.EqualTo(new Box2i(Vector2i.Zero, SpriteSize)), "all of it should be in the corner");
        });
    }

    [Test]
    public void WhatIsTooBigIsCutDown()
    {
        // Two pixels high.
        Func<Vector2i, bool> isDrawn = pixel => pixel.Y is 10 or 11;
        var position = KsSurfaceMarkPlacement.Fit(Mark, Vector2.Zero, isDrawn);
        var crop = KsSurfaceMarkPlacement.Crop(Mark, position, SpriteSize, isDrawn);

        Assert.That(crop, Is.Not.Null);
        Assert.That(Mark.Count(pixel => pixel.Source.Y >= crop!.Value.Bottom && pixel.Source.Y < crop.Value.Top), Is.EqualTo(8), "two of its four rows should be left");
        Assert.That(KsSurfaceMarkPlacement.Crop(Mark, position, SpriteSize, _ => false), Is.Null);
    }
}
