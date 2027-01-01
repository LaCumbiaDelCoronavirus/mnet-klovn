using System.Numerics;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using DependencyAttribute = Robust.Shared.IoC.DependencyAttribute;
using DrawDepth = Content.Shared.DrawDepth.DrawDepth;

namespace Content.Client._KS14.Weapons.GunEffects;

/// <summary>
///     Draws the streaks of <see cref="KsTracerSystem"/>, glowing in the dark, under the projectiles themselves.
/// </summary>
public sealed partial class KsTracerOverlay : Overlay
{
    [Dependency] private IPrototypeManager _prototypeManager = default!;
    [Dependency] private SharedTransformSystem _transformSystem = default!;
    [Dependency] private KsTracerSystem _tracerSystem = default!;
    [Dependency] private EntityQuery<TransformComponent> _transformQuery = default!;

    private static readonly ProtoId<ShaderPrototype> Shader = "KsParticleAdditive";

    private const int VerticesPerSegment = 6;

    private DrawVertexUV2DColor[] _vertices = [];
    private int _vertexCount;

    public override OverlaySpace Space => OverlaySpace.WorldSpaceEntities;

    public KsTracerOverlay()
    {
        ZIndex = (int)DrawDepth.OverMobs;
    }

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        _vertexCount = 0;

        if (args.Viewport.Eye == null || args.MapId == MapId.Nullspace)
            return false;

        foreach (var streak in _tracerSystem.Streaks)
        {
            if (streak.Points.Count > 1 &&
                _transformQuery.TryComp(streak.Frame, out var frameTransform) &&
                frameTransform.MapID == args.MapId)
                AddStreak(streak, _transformSystem.GetWorldMatrix(frameTransform), args.WorldAABB);
        }

        return _vertexCount > 0;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        var worldHandle = args.WorldHandle;
        worldHandle.UseShader(_prototypeManager.Index(Shader).Instance());
        worldHandle.DrawPrimitives(
            DrawPrimitiveTopology.TriangleList,
            Texture.White,
            new ReadOnlySpan<DrawVertexUV2DColor>(_vertices, 0, _vertexCount));
        worldHandle.UseShader(null);
    }

    private void AddStreak(KsTracerStreak streak, Matrix3x2 matrix, Box2 view)
    {
        var points = streak.Points;
        var from = Vector2.Transform(points[0].Position, matrix);

        for (var i = 1; i < points.Count; i++)
        {
            var to = Vector2.Transform(points[i].Position, matrix);
            if (from != to && view.Intersects(Box2.FromTwoPoints(from, to)))
                AddSegment(streak, (from, streak.GetStrength(points[i - 1].Age)), (to, streak.GetStrength(points[i].Age)));

            from = to;
        }
    }

    private void AddSegment(KsTracerStreak streak, (Vector2 Position, float Strength) from, (Vector2 Position, float Strength) to)
    {
        if (_vertexCount + VerticesPerSegment > _vertices.Length)
            Array.Resize(ref _vertices, Math.Max(_vertices.Length * 2, VerticesPerSegment * 64));

        var along = (to.Position - from.Position).Normalized();
        var side = new Vector2(-along.Y, along.X) * streak.Width / 2f;

        var fromLeft = Vertex(from, side);
        var fromRight = Vertex(from, -side);
        var toLeft = Vertex(to, side);
        var toRight = Vertex(to, -side);

        _vertices[_vertexCount++] = fromLeft;
        _vertices[_vertexCount++] = fromRight;
        _vertices[_vertexCount++] = toLeft;
        _vertices[_vertexCount++] = toLeft;
        _vertices[_vertexCount++] = fromRight;
        _vertices[_vertexCount++] = toRight;

        DrawVertexUV2DColor Vertex((Vector2 Position, float Strength) end, Vector2 offset)
        {
            var color = Color.FromSrgb(streak.Color);
            return new DrawVertexUV2DColor(end.Position + offset * end.Strength, Vector2.One / 2f, color.WithAlpha(color.A * end.Strength));
        }
    }
}
