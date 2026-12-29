using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Study6.Game.Rendering;

/// <summary>The camera of a frame. Positions are relative to it, so matrices hold no large numbers.</summary>
public sealed class SceneFrame
{
    public Vector3 Eye;
    /// <summary>View without the eye's translation, times projection.</summary>
    public Matrix ViewProjection;
    public readonly BoundingFrustum Frustum = new(Matrix.Identity);

    public void SetCamera(Vector3 eye, Matrix view, Matrix projection)
    {
        Eye = eye;
        view.Translation = Vector3.Zero;
        ViewProjection = view * projection;
        Frustum.Matrix = ViewProjection;
    }

    /// <summary>Whether a box in the world is in view.</summary>
    public bool Sees(Vector3 min, Vector3 max)
    {
        var box = new BoundingBox(min - Eye, max - Eye);
        Frustum.Contains(ref box, out var result);
        return result != ContainmentType.Disjoint;
    }
}

/// <summary>An effect that includes Common.fxh, with its shared parameters looked up once.</summary>
public sealed class SceneEffect(Effect effect)
{
    public readonly Effect Effect = effect;
    private readonly EffectParameter? _viewProjection = effect.Parameters["ViewProjection"], _eye = effect.Parameters["Eye"];

    /// <summary>A parameter of its own; null if the shader compiler found it unused.</summary>
    public EffectParameter? this[string name] => Effect.Parameters[name];

    public EffectTechnique Technique(string name) => Effect.Techniques[name] ?? throw new ArgumentException($"No technique {name}.");

    public void Begin(SceneFrame f)
    {
        _viewProjection?.SetValue(f.ViewProjection);
        _eye?.SetValue(f.Eye);
    }
}
