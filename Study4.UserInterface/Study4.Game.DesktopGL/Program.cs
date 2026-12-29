using System.Reflection;
using Microsoft.Xna.Framework.Input;
using Synthapixel.MonoGame.AgentTools;
using Study4.Game;

// --no-reuse: the UI does all its work again every frame, to compare pictures and times.
using var game = new Game(keepsWork: !args.Contains("--no-reuse"));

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
    Notes = "Controls (gamepad: the same menus, by stick or d-pad, A, B, LB and RB):\nWASD - Run\nLeft, Right - Turn the camera\n1-5 - Abilities\nTab - Next target\nF, held - Open the chest, when beside it (gamepad A)\nI, O, M - Inventory, equipment, map (the same key closes it; Q and E turn the pages)\nEsc - Menu\nT - Theme\nG - Shapes and text gallery\nR - Performance test: a crowd of 0, 100, 250, 500 or 1000 unit frames\nN - What the crowd does: move, change or keep still",
    CustomMetrics =
    [
        ("UI quads", () => game.Instances),
        ("UI draws", () => game.DrawCalls),
        ("UI elements drawn", () => game.Ui.ElementsDrawn),
        ("UI elements laid out", () => game.Ui.ElementsLaidOut),
        ("UI update (ms)", () => game.Ui.UpdateMilliseconds),
        ("UI layout (ms)", () => game.Ui.LayoutMilliseconds),
        ("UI draw (ms)", () => game.Ui.DrawMilliseconds),
        ("UI upload (ms)", () => game.Ui.UploadMilliseconds),
        // The test's settings, by key, after the counters.
        ("[R] crowd", () => game.CrowdSize),
        ("[N] crowd motion (0 moves, 1 changes, 2 still)", () => game.CrowdMotion),
    ],
});

game.Run();
