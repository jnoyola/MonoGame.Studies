namespace Study4.Game;

public enum Rarity : byte { Common, Fine, Rare, Epic, Legendary }

public enum ItemKind : byte { Weapon, Armour, Consumable, Curio, Money }

/// <summary>Where gear is worn, one thing in each: armour from the head down, what is held, and jewellery.</summary>
public enum GearSlot : byte { Head, Shoulders, Chest, Hands, Legs, Feet, MainHand, OffHand, Neck, Ring, SecondRing }

/// <summary>One line of a comparison: what a thing gives, and how far that is from what it is compared with.</summary>
public readonly record struct StatLine(string Name, int Amount, int Change);

/// <summary>
/// What a thing is, the same for every one of it: read-only, and shared by all who hold it. Files and rules
/// go by its ID, which never changes; the name is for the player, and may be translated or used twice.
/// </summary>
public sealed record ItemDefinition(string Id, string Name, string Icon, ItemKind Kind, Rarity Rarity, string Text)
{
    /// <summary>What it adds when worn.</summary>
    public (string Name, int Amount)[] Stats { get; init; } = [];
    /// <summary>Where it is worn, if it can be. A <see cref="GearSlot.Ring"/> goes on either hand.</summary>
    public GearSlot? Slot { get; init; }
    public bool Fits(GearSlot slot) => Slot == slot || Slot == GearSlot.Ring && slot == GearSlot.SecondRing;
}

/// <summary>Things someone has, in one place: what they are, and how many.</summary>
public sealed class Item(ItemDefinition definition, int count = 1)
{
    public ItemDefinition Definition => definition;
    public int Count { get; set; } = count;

    public string Name => definition.Name;
    public string Icon => definition.Icon;
    public ItemKind Kind => definition.Kind;
    public Rarity Rarity => definition.Rarity;
    public string Text => definition.Text;
    public (string Name, int Amount)[] Stats => definition.Stats;
    public GearSlot? Slot => definition.Slot;
    public bool Fits(GearSlot slot) => definition.Fits(slot);

    /// <summary>What to call it in a list: money by how much it is.</summary>
    public string Title => Kind == ItemKind.Money ? $"{Count:N0} gold" : Name;
    /// <summary>Whether the two go in one place: more of the same, and not gear, of which each is its own.</summary>
    public bool StacksWith(Item other) => Slot == null && definition.Id == other.Definition.Id;
}

/// <summary>What the hero carries, in a fixed number of places, some empty, and what they wear.</summary>
public sealed class Bag
{
    public const int Size = 64;

    public readonly Item?[] Places = new Item?[Size];
    /// <summary>By <see cref="GearSlot"/>.</summary>
    public readonly Item?[] Worn =
    [
        new(ItemLibrary.WatchCap),
        new(ItemLibrary.PortersPads),
        new(ItemLibrary.RingmailCoat),
        new(ItemLibrary.DroversGloves),
        new(ItemLibrary.SplintGreaves),
        new(ItemLibrary.MarchingBoots),
        new(ItemLibrary.GarrisonBlade),
        null,
        new(ItemLibrary.SaintsToken),
        new(ItemLibrary.TinSignet),
        null,
    ];
    /// <summary>Everything gear can change, and how much of it the hero has without any.</summary>
    public static readonly (string Name, int Amount)[] Bare =
        [("Attack", 140), ("Spell power", 120), ("Critical", 5), ("Haste", 0), ("Armour", 60), ("Health", 3870), ("Mana", 1800)];

    /// <summary>Counts changes, so the UI rereads the places only after one.</summary>
    public int Version { get; private set; }

    public Bag()
    {
        Item[] items =
        [
            new(ItemLibrary.Dawnbreaker),
            new(ItemLibrary.GroveSplitter),
            new(ItemLibrary.Tidecaller),
            new(ItemLibrary.FletchersRegret),
            new(ItemLibrary.WardensPlate),
            new(ItemLibrary.HollowHelm),
            new(ItemLibrary.FalconVisor),
            new(ItemLibrary.MothEatenCowl),
            new(ItemLibrary.CrownOfTheShortReign),
            new(ItemLibrary.ThornwoodJerkin),
            new(ItemLibrary.RobeOfLowTide),
            new(ItemLibrary.DrillYardHarness),
            new(ItemLibrary.SurefootBoots),
            new(ItemLibrary.StoneguardGrips),
            new(ItemLibrary.BandOfTheNinth),
            new(ItemLibrary.Heartglass),
            new(ItemLibrary.Gatekeeper),
            new(ItemLibrary.OathkeepersEmber),
            new(ItemLibrary.StormcrowMantle),
            new(ItemLibrary.KneelersGreaves),
            new(ItemLibrary.RedTonic, 12),
            new(ItemLibrary.CloudyTonic, 5),
            new(ItemLibrary.TrailBread, 8),
            new(ItemLibrary.SmokedHaunch, 3),
            new(ItemLibrary.LanternCap, 6),
            new(ItemLibrary.CinderOpal, 2),
            new(ItemLibrary.BarrowKey),
            new(ItemLibrary.TornEdict),
            new(ItemLibrary.FieldBestiary),
            new(ItemLibrary.BentCompass),
            new(ItemLibrary.ChampionsWreath),
            new(ItemLibrary.QuillOfRecord),
        ];
        // Mostly together at the top, with a few gaps and stragglers, as bags are.
        for (int i = 0; i < items.Length; ++i)
            Places[i < 23 ? i : i < 28 ? i + 2 : i * 2 - 20] = items[i];
    }

    /// <summary>
    /// Moves what is in one place to another: onto more of the same, or in exchange for what is there.
    /// </summary>
    public void Move(int from, int to)
    {
        if (from == to)
            return;
        if (Places[from] is { } moved && Places[to] is { } there && moved.StacksWith(there))
        {
            there.Count += moved.Count;
            Places[from] = null;
        }
        else
            (Places[from], Places[to]) = (Places[to], Places[from]);
        ++Version;
    }

    public bool CanSplit(int place) => Places[place] is { Count: > 1 };

    /// <summary>
    /// Whether part of what is in one place can be put in another: an empty one, or more of the same.
    /// </summary>
    public bool CanSplit(int from, int to) => from != to && CanSplit(from) && (Places[to] is not { } there || there.StacksWith(Places[from]!));

    /// <summary>Takes some of a stack to another place.</summary>
    public void Split(int from, int to, int take)
    {
        var item = Places[from]!;
        if (Places[to] is { } there)
            there.Count += take;
        else
            Places[to] = new Item(item.Definition, take);
        item.Count -= take;
        ++Version;
    }

    /// <summary>What the hero wears where a thing would go.</summary>
    public Item? WornFor(Item item) => SlotFor(item) is { } slot ? Worn[(int)slot] : null;

    /// <summary>Where a thing goes if nobody says: a ring on the free hand, if there is one.</summary>
    private GearSlot? SlotFor(Item item) =>
        item.Slot == GearSlot.Ring && Worn[(int)GearSlot.Ring] != null && Worn[(int)GearSlot.SecondRing] == null ? GearSlot.SecondRing : item.Slot;

    /// <summary>Puts on what is in a place, and what was worn there in the place.</summary>
    /// <param name="slot">Where, for what fits more than one.</param>
    public void Equip(int place, GearSlot? slot = null)
    {
        if (Places[place] is not { } item || (slot ?? SlotFor(item)) is not { } to || !item.Fits(to))
            return;
        (Places[place], Worn[(int)to]) = (Worn[(int)to], item);
        ++Version;
    }

    public bool CanTakeOff(GearSlot slot) => Worn[(int)slot] != null && FreePlace >= 0;

    /// <summary>Puts what is worn into the first free place.</summary>
    public void TakeOff(GearSlot slot)
    {
        if (!CanTakeOff(slot))
            return;
        Places[FreePlace] = Worn[(int)slot];
        Worn[(int)slot] = null;
        ++Version;
    }

    /// <summary>What one thing gives against another, with a line also for what only the other gives.</summary>
    public static List<StatLine> Compare(Item? item, Item? with)
    {
        var lines = new List<StatLine>();
        foreach (var (name, amount) in item?.Stats ?? [])
            lines.Add(new(name, amount, amount - Amount(with, name)));
        foreach (var (name, amount) in with?.Stats ?? [])
        {
            if (!lines.Exists(line => line.Name == name))
                lines.Add(new(name, 0, -amount));
        }
        return lines;
    }

    /// <summary>What the hero has of something, gear included.</summary>
    public int Total(string stat) => Array.Find(Bare, s => s.Name == stat).Amount + Worn.Sum(item => Amount(item, stat));

    private static int Amount(Item? item, string stat) => item == null ? 0 : Array.Find(item.Stats, s => s.Name == stat).Amount;

    /// <summary>The first free place; -1 if there is none.</summary>
    private int FreePlace => Array.IndexOf(Places, null);
    public int Filled => Size - Places.Count(item => item == null);

    /// <summary>
    /// Puts something new in: with more of the same, or in the first free place. False if there is no room.
    /// </summary>
    public bool Add(Item item)
    {
        var same = Array.FindIndex(Places, there => there?.StacksWith(item) == true);
        if (same >= 0)
            Places[same]!.Count += item.Count;
        else if (FreePlace is >= 0 and var free)
            Places[free] = item;
        else
            return false;
        ++Version;
        return true;
    }

    public void Discard(int place)
    {
        Places[place] = null;
        ++Version;
    }

    /// <summary>By kind, then the rarest first; the empty places last.</summary>
    public void Sort()
    {
        Array.Sort(Places, (a, b) => a is null ? b is null ? 0 : 1 : b is null ? -1
            : a.Kind != b.Kind ? a.Kind.CompareTo(b.Kind)
            : a.Rarity != b.Rarity ? b.Rarity.CompareTo(a.Rarity) : string.CompareOrdinal(a.Name, b.Name));
        ++Version;
    }
}
