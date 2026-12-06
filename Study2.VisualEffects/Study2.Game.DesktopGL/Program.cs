using System.Reflection;
using Microsoft.Xna.Framework.Input;
using Synthapixel.MonoGame.AgentTools;
using Study2.Game;

using var game = new Game();

// Pre-allocate memory.
var keyboardAssembly = typeof(Keyboard).Assembly;
var keyboardUtil = keyboardAssembly.GetType("Microsoft.Xna.Framework.Input.KeyboardUtil");
if (keyboardUtil != null)
{
    // Call the KeyboardUtil static constructor up front, instead of waiting until the first key is pressed.
    System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(keyboardUtil.TypeHandle);
}
var keysField = typeof(Keyboard).GetField("_keys", BindingFlags.NonPublic | BindingFlags.Static);
if (keysField != null)
{
    var keys = keysField.GetValue(null);
    if (keys is List<Keys> keyList)
    {
        // Make room for 8 keys to be pressed simultaneously, instead of expanding the list as keys are pressed.
        keyList.EnsureCapacity(8);
    }
}

AgentTools.Attach(game, args, new()
{
    ShowHud = true,
    Notes = "Controls:\nC - Change camera\nR - Crowd (showcase, 100, 250, 500, 1000 effects)\nE - Effects: all kinds, or one kind alone\nL - Lighting: forward or deferred\nO - Draw order: by instance (back to front) or by template (fewer draws, wrong order)\nEsc - Exit",
    CustomMetrics =
    [
        ("particles", () => game.ParticleCount),
        ("lights", () => game.LightCount),
        ("effects", () => game.EffectCount),
        ("kind alone (0 = all)", () => game.SoloEffect),
        ("deferred", () => game.Deferred ? 1 : 0),
        ("draw order (0 template, 1 instance)", () => (int)game.DrawOrder),
        ("translucent draws", () => game.TranslucentRuns),
    ],
});

game.Run();
