using System.Text.Json;
using System.Text.Json.Serialization;

namespace Study3.Game.Input;

/// <summary>
/// Saves the player's bindings to a JSON file and loads them back, by action name, so they survive
/// restarts and a game update that adds actions (cf. Unity Input System's SaveBindingOverridesAsJson,
/// Unreal's saved player mappable key settings). Runs only when bindings change and at load.
/// </summary>
public static class InputBindingsFile
{
    private const int Version = 1;

    private sealed record FileContents(int Version, List<SavedBinding> Bindings);

    private sealed record SavedBinding(
        string Action, InputBindingKind Kind,
        InputControl Control, InputControl Up, InputControl Down, InputControl Left, InputControl Right,
        float InnerDeadZone, float OuterDeadZone, float Exponent, float ScaleX, float ScaleY);

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public static void Save(InputStore store, string path)
    {
        var bindings = new List<SavedBinding>(store.BindingCount);
        for (int i = 0; i < store.BindingCount; ++i)
        {
            ref readonly var b = ref store.Bindings[i];
            bindings.Add(new SavedBinding(
                store.ActionNames[b.Action], b.Kind, b.Control, b.Up, b.Down, b.Left, b.Right,
                b.InnerDeadZone, b.OuterDeadZone, b.Exponent, b.Scale.X, b.Scale.Y));
        }
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, JsonSerializer.Serialize(new FileContents(Version, bindings), Options));
    }

    /// <summary>
    /// Replaces the store's bindings with the file's, if it exists and every action in it is still
    /// registered (actions added since get their defaults); otherwise leaves the defaults. Returns whether it loaded.
    /// </summary>
    public static bool TryLoad(InputStore store, string path)
    {
        if (!File.Exists(path))
            return false;
        FileContents? contents;
        try
        {
            contents = JsonSerializer.Deserialize<FileContents>(File.ReadAllText(path), Options);
        }
        catch (JsonException)
        {
            return false;
        }
        if (contents is null || contents.Version != Version || contents.Bindings.Count > InputStore.MaxBindings)
            return false;

        var actions = new int[contents.Bindings.Count];
        for (int i = 0; i < actions.Length; ++i)
        {
            actions[i] = Array.IndexOf(store.ActionNames, contents.Bindings[i].Action, 0, store.ActionCount);
            if (actions[i] < 0)
                return false;
        }
        store.BindingCount = 0;
        for (int i = 0; i < actions.Length; ++i)
        {
            var s = contents.Bindings[i];
            store.AddBinding(new InputBinding
            {
                Action = actions[i],
                Kind = s.Kind,
                Control = s.Control,
                Up = s.Up,
                Down = s.Down,
                Left = s.Left,
                Right = s.Right,
                InnerDeadZone = s.InnerDeadZone,
                OuterDeadZone = s.OuterDeadZone,
                Exponent = s.Exponent,
                Scale = new(s.ScaleX, s.ScaleY),
            });
        }
        store.AddMissingDefaults();
        return true;
    }
}
