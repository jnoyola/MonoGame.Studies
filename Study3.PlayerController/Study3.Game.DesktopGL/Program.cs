using System.Reflection;
using Microsoft.Xna.Framework.Input;
using Synthapixel.MonoGame.AgentTools;
using Study3.Game;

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
    Notes = "Controls (also on screen; rebind in the menu):\nWASD / left stick - Move\nMouse / right stick - Look\nSpace / A - Jump\nShift / LS click - Sprint\nCtrl - Walk\nR / View - Respawn\n1-9 - Study toggles\nEsc / Menu - Controls menu",
    CustomMetrics =
    [
        ("speed (m/s)", () => game.Speed),
        ("grounded", () => game.Grounded ? 1 : 0),
        ("height (m)", () => game.Height),
        ("camera arm (m)", () => game.CameraArm),
        ("device (0 kb, 1 pad)", () => game.ActiveDevice),
        ("run clip speed (m/s)", () => game.RunClipSpeed),
        ("hips lowered by feet (m)", () => game.FootPelvis),
        ("drawn height (m)", () => game.DrawnHeight),
        ("foot slide (m/s)", () => game.FootSlide),
    ],
});

game.Run();
