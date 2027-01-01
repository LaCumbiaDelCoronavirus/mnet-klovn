using System.Numerics;
using Content.Client._KS14.SurfaceMarks;
using NUnit.Framework;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._KS14.SurfaceMarks;

[TestFixture, TestOf(typeof(KsSurfaceMarkPlacement))]
public sealed class KsSurfaceMarkPlacementTest
{
    private static readonly Box2 Wall = Box2.CenteredAround(Vector2.Zero, Vector2.One);
    private static readonly Box2 ThinWindow = new(-0.5f, -0.5f, 0.5f, -0.375f);

    [Test]
    public void GoesInFromTheFaceThatWasHit()
    {
        var position = KsSurfaceMarkPlacement.GetPosition(Wall, new Vector2(0f, -0.5f), new Vector2(0f, 3f), depth: 0.25f, sideways: 0.125f, margin: 0.1f);
        Assert.That(position, Is.EqualTo(new Vector2(-0.125f, -0.25f)));
    }

    [Test]
    public void StaysInsideTheSurface()
    {
        var corner = KsSurfaceMarkPlacement.GetPosition(Wall, new Vector2(0.55f, 0.55f), new Vector2(-1f, 0f), depth: 0f, sideways: 0f, margin: 0.125f);
        var thin = KsSurfaceMarkPlacement.GetPosition(ThinWindow, new Vector2(0f, -0.5f), Vector2.UnitY, depth: 0.3f, sideways: 0f, margin: 0.25f);

        Assert.Multiple(() =>
        {
            Assert.That(corner, Is.EqualTo(new Vector2(0.375f, 0.375f)));
            Assert.That(thin.Y, Is.InRange(ThinWindow.Bottom, ThinWindow.Top), "a mark missed a surface thinner than its margins");
        });
    }
}
