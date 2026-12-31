namespace Study4.Game;

/// <summary>A chest in the arena, and what is still in it.</summary>
public sealed class Chest
{
    private const float HoldTime = 1f, HoldTimeAgain = 0.15f;

    private readonly List<Item> _items =
    [
        new(ItemLibrary.Gold, 850),
        new(ItemLibrary.TollkeepersGauntlets),
        new(ItemLibrary.NightWatchBoots),
        new(ItemLibrary.RedTonic, 4),
        new(ItemLibrary.CinderOpal),
        new(ItemLibrary.PaymastersLedger),
    ];

    public string Name => "Paymaster's chest";
    public IReadOnlyList<Item> Items => _items;
    /// <summary>How far it is to opening, 0 to 1, while the button is held.</summary>
    public float Opening { get; private set; }
    /// <summary>Somebody has looked inside, so its lid is up.</summary>
    public bool Opened { get; set; }
    public bool IsEmpty => _items.Count == 0;

    public event Action<Item>? OnTaken;

    /// <summary>
    /// Opening takes a second of holding the button, and less once the lid is up. Letting go early winds it
    /// back. True once it is done.
    /// </summary>
    public bool Hold(bool held, float dt)
    {
        Opening = Math.Clamp(Opening + (held ? dt / (Opened ? HoldTimeAgain : HoldTime) : -dt * 5f), 0f, 1f);
        return held && Opening >= 1f;
    }

    /// <summary>
    /// Takes one thing out: money to the purse, the rest to the bag. False if the bag has no room for it.
    /// </summary>
    public bool Take(Item item, Bag bag, Encounter game)
    {
        var count = item.Count;     // in the bag it may join others
        if (item.Kind == ItemKind.Money)
            game.Gold += count;
        else if (!bag.Add(item))
            return false;
        _items.Remove(item);
        OnTaken?.Invoke(new Item(item.Definition, count));
        return true;
    }
}
