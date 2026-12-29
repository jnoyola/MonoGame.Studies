using System.Reflection;
using Microsoft.Xna.Framework.Input;
using Synthapixel.MonoGame.AgentTools;
using Study6.Game;

using var game = new Game(LaunchOptions.Parse(args));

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
    Notes = "Controls (also on screen):\nWASD - Move\nMouse - Look\nSpace - Jump\nShift - Sprint\nLeft click - Throw a blast\nRight click - Roll a stone\nTab - Sculpt or walk\nF1 F2 F3 - Next world, next style, next sea\n[ ] - Time of day\nF5 F9 - Save, load edits\n1-9 - Study toggles",
    CustomMetrics =
    [
        ("speed (m/s)", () => game.Speed),
        ("water depth (m)", () => game.Depth),
        ("feet over ground (m)", () => game.Clearance),
        ("nodes drawn", () => game.NodesDrawn),
        ("nodes resident", () => game.NodesResident),
        ("nodes in flight", () => game.NodesInFlight),
        ("plants drawn", () => game.PlantsDrawn),
        ("grass clumps drawn", () => game.GrassDrawn),
        ("collision tiles", () => game.ColliderTiles),
        ("settled", () => game.Settled ? 1 : 0),
    ],
});

game.Run();
