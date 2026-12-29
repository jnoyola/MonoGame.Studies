using System.Reflection;
using Microsoft.Xna.Framework.Input;
using Synthapixel.MonoGame.AgentTools;
using Study5.Game;
using Study5.Game.Combat;
using Study5.Game.Combat.Systems;

using var game = new Game
{
    // --demo: the game plays itself. --alone, --training, --duel, --crowd: opens in that mode. --no-hud: a clean picture.
    Demo = args.Contains("--demo"),
    ShowHud = !args.Contains("--no-hud"),
    FirstMode = args.Contains("--crowd") ? EncounterMode.Crowd
        : args.Contains("--alone") ? EncounterMode.Alone
        : args.Contains("--training") ? EncounterMode.Training
        : args.Contains("--duel") ? EncounterMode.Duel
        : EncounterMode.Waves,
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
    Notes = "Controls (also on screen; rebind in the menu):\nWASD / left stick - Move\nMouse / right stick - Look\nLeft mouse / X - Attack\nRight mouse / Y - Heavy (hold to charge)\nSpace / A - Dodge\nQ / LB - Block, or parry on time\nE / RB - Bolt\nF / B - Nova\nTab / RS click - Lock on\nT / D-pad up - Waves, training, duel, crowd\nR / View - Restart\n1-9 - Study toggles\nEsc / Menu - Controls menu",
    CustomMetrics =
    [
        ("fighters", () => game.Fighters),
        ("wave", () => game.Wave),
        ("combo", () => game.Combo),
        ("health", () => game.PlayerHealth),
        ("energy", () => game.PlayerEnergy),
        ("action (0 free, 1 attack, 2 dodge, 3 block, 4 stagger, 5 held)", () => game.PlayerAction),
        ("witch time (s)", () => game.WitchTime),
        ("kills", () => game.Tally(CueKind.Kill)),
        ("parries", () => game.Tally(CueKind.Parry)),
        ("finishers", () => game.Tally(CueKind.Finisher)),
        ("blocks", () => game.Tally(CueKind.Block)),
        ("perfect dodges", () => game.Tally(CueKind.PerfectDodge)),
        ("bolts cast", () => game.Tally(CueKind.Cast)),
        ("novas", () => game.Tally(CueKind.Nova)),
        ("waves cleared", () => game.Tally(CueKind.WaveClear)),
        ("player falls", () => game.Tally(CueKind.PlayerDown)),
        ("particles", () => game.Particles),
        ("wrist bend (deg)", () => game.WeaponChecks.Wrist),
        ("elbow bend (deg)", () => game.WeaponChecks.Elbow),
        ("elbow out to the side (deg)", () => game.WeaponChecks.ElbowOut),
        ("arm swing (deg)", () => game.WeaponChecks.Swing),
        ("weapon inside its holder (cm)", () => game.WeaponChecks.Inside),
        ("cutting: edge off its travel (deg)", () => game.WeaponChecks.EdgeOff),
        ("cutting: weapon drawn off the one that hits (deg)", () => game.WeaponChecks.BladeOff),
    ],
});

game.Run();
