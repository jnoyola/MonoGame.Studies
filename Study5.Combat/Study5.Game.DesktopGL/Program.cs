using System.Reflection;
using Microsoft.Xna.Framework.Input;
using Synthapixel.MonoGame.AgentTools;
using Study5.Game;

using var game = new Game
{
    // --no-hud: a clean picture.
    ShowHud = !args.Contains("--no-hud"),
};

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
    Notes = "Controls (also on screen; rebind in the menu):\nWASD / left stick - Move\nMouse / right stick - Look\nLeft mouse / X - Attack\nRight mouse / Y - Heavy (hold to charge)\nSpace / A - Dodge\nQ / LB - Block\nR / View - Restart\n1-5 - Study toggles\nEsc / Menu - Controls menu",
    CustomMetrics =
    [
        ("action (0 free, 1 attack, 2 dodge, 3 block)", () => game.PlayerAction),
        ("particles", () => game.Particles),
        ("wrist bend (deg)", () => game.WeaponChecks.Wrist),
        ("elbow bend (deg)", () => game.WeaponChecks.Elbow),
        ("elbow out to the side (deg)", () => game.WeaponChecks.ElbowOut),
        ("arm swing (deg)", () => game.WeaponChecks.Swing),
        ("weapon inside its holder (cm)", () => game.WeaponChecks.Inside),
        ("cutting: edge off its travel (deg)", () => game.WeaponChecks.EdgeOff),
        ("cutting: weapon drawn off the one simulated (deg)", () => game.WeaponChecks.BladeOff),
    ],
});

game.Run();
