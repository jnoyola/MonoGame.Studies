using System.Reflection;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Study5.Game.Rendering;

/// <summary>
/// Makes multisampled render targets that can hold light brighter than 1. MonoGame's OpenGL backend gives the
/// samples of any multisampled target 8 bits a channel, whatever format is asked for, so an HDR scene would be
/// cut off at 1 and nothing would bloom. This gives the samples their storage again, in half floats, through
/// MonoGame's own binding of the OpenGL call. <b>Experimental</b>, since it reaches into MonoGame's internals;
/// the standard is an engine that passes the format on.
/// </summary>
public static class MultisampledTarget
{
    private const int GlRenderbuffer = 0x8D41, GlRgba16F = 0x881A;

    /// <summary>
    /// A half-float target with depth and stencil, multisampled if it can be. Without the internals it needs
    /// (another version or backend of MonoGame), it is an ordinary one: its range matters more than its edges.
    /// </summary>
    public static RenderTarget2D CreateHdr(GraphicsDevice device, int width, int height, int samples)
    {
        if (samples > 1)
        {
            var target = Create(samples);
            if (target.MultiSampleCount > 1 && StoreAsHalfFloats(target))
                return target;
            target.Dispose();
        }
        return Create(0);

        RenderTarget2D Create(int count) => new(device, width, height, false, SurfaceFormat.HalfVector4,
            DepthFormat.Depth24Stencil8, count, RenderTargetUsage.DiscardContents);
    }

    private static bool StoreAsHalfFloats(RenderTarget2D target)
    {
        const BindingFlags any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        var assembly = typeof(GraphicsDevice).Assembly;
        var gl = assembly.GetType("MonoGame.OpenGL.GL");
        var bind = gl?.GetField("BindRenderbuffer", any)?.GetValue(null) as Delegate;
        var store = gl?.GetField("RenderbufferStorageMultisample", any)?.GetValue(null) as Delegate;
        var targetType = assembly.GetType("MonoGame.OpenGL.RenderbufferTarget");
        var storageType = assembly.GetType("MonoGame.OpenGL.RenderbufferStorage");
        var buffer = assembly.GetType("Microsoft.Xna.Framework.Graphics.IRenderTarget")?.GetProperty("GLColorBuffer", any)?.GetValue(target);
        if (bind is null || store is null || targetType is null || storageType is null || buffer is not int id || id == 0)
            return false;

        var renderbuffer = Enum.ToObject(targetType, GlRenderbuffer);
        bind.DynamicInvoke(renderbuffer, id);
        store.DynamicInvoke(renderbuffer, target.MultiSampleCount, Enum.ToObject(storageType, GlRgba16F), target.Width, target.Height);
        return true;
    }
}
