namespace Study4.Game;

public enum Rarity : byte { Common, Fine, Rare, Epic, Legendary }

public enum ItemKind : byte { Weapon, Armour, Consumable, Curio, Money }

/// <summary>Where gear is worn, one thing in each: armour from the head down, what is held, and jewellery.</summary>
public enum GearSlot : byte { Head, Shoulders, Chest, Hands, Legs, Feet, MainHand, OffHand, Neck, Ring, SecondRing }

/// <summary>One line of a comparison: what a thing gives, and how far that is from what it is compared with.</summary>
public readonly record struct StatLine(string Name, int Amount, int Change);

public sealed record Item(string Name, string Icon, ItemKind Kind, Rarity Rarity, string Text)
{
    /// <summary>What it adds when worn.</summary>
    public (string Name, int Amount)[] Stats { get; init; } = [];
    /// <summary>Where it is worn, if it can be. A <see cref="GearSlot.Ring"/> goes on either hand.</summary>
    public GearSlot? Slot { get; init; }
    public bool Fits(GearSlot slot) => Slot == slot || Slot == GearSlot.Ring && slot == GearSlot.SecondRing;
    public int Count { get; set; } = 1;
        /// <summary>What to call it in a list: money by how much it is.</summary>
        public string Title => Kind == ItemKind.Money ? $"{Count:N0} gold" : Name;
    }

/// <summary>What the hero carries, in a fixed number of places, some empty, and what they wear.</summary>
public sealed class Bag
{
    public const int Size = 64;

    public readonly Item?[] Places = new Item?[Size];
    /// <summary>By <see cref="GearSlot"/>.</summary>
    public readonly Item?[] Worn =
    [
        new("Watch Cap", "helmet", ItemKind.Armour, Rarity.Fine, "Smells of lamp oil and long nights.") { Slot = GearSlot.Head, Stats = [("Armour", 288), ("Health", 340)] },
        new("Porter's Pads", "pauldrons", ItemKind.Armour, Rarity.Common, "Made for carrying crates, not arguments.") { Slot = GearSlot.Shoulders, Stats = [("Armour", 176)] },
        new("Ringmail Coat", "breastplate", ItemKind.Armour, Rarity.Rare, "Heavier than it looks, and it looks heavy.") { Slot = GearSlot.Chest, Stats = [("Armour", 545), ("Health", 610)] },
        new("Drover's Gloves", "gauntlet", ItemKind.Armour, Rarity.Common, "Most of the fingers are original.") { Slot = GearSlot.Hands, Stats = [("Armour", 143)] },
        new("Splint Greaves", "greaves", ItemKind.Armour, Rarity.Fine, "The left one squeaks. Everyone knows which hero is coming.") { Slot = GearSlot.Legs, Stats = [("Armour", 231), ("Critical", 2)] },
        new("Marching Boots", "boots", ItemKind.Armour, Rarity.Common, "They know the way home.") { Slot = GearSlot.Feet, Stats = [("Armour", 150), ("Haste", 2)] },
        new("Garrison Blade", "sword-brandish", ItemKind.Weapon, Rarity.Fine, "Issued, signed for, and never asked after again.") { Slot = GearSlot.MainHand, Stats = [("Attack", 326), ("Critical", 12), ("Haste", 7)] },
        null,
        new("Saint's Token", "gem-pendant", ItemKind.Armour, Rarity.Fine, "Which saint is a matter of debate.") { Slot = GearSlot.Neck, Stats = [("Health", 380)] },
        new("Tin Signet", "ring", ItemKind.Armour, Rarity.Common, "The seal of a house that owes money.") { Slot = GearSlot.Ring, Stats = [("Spell power", 14)] },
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
            new("Dawnbreaker", "broadsword", ItemKind.Weapon, Rarity.Legendary, "Forged the morning the city fell, and warm to the touch ever since.") { Slot = GearSlot.MainHand, Stats = [("Attack", 412), ("Critical", 18), ("Haste", 4)] },
            new("Grove Splitter", "battle-axe", ItemKind.Weapon, Rarity.Rare, "The haft is living ash. It has opinions about being swung.") { Slot = GearSlot.MainHand, Stats = [("Attack", 367), ("Haste", 2)] },
            new("Tidecaller", "wizard-staff", ItemKind.Weapon, Rarity.Epic, "Drives back water, rain and unwelcome company.") { Slot = GearSlot.MainHand, Stats = [("Spell power", 455), ("Mana", 260)] },
            new("Fletcher's Regret", "high-shot", ItemKind.Weapon, Rarity.Fine, "Pulls a little to the left. You learn to stand a little to the right.") { Slot = GearSlot.MainHand, Stats = [("Attack", 288), ("Haste", 11)] },
            new("Warden's Plate", "breastplate", ItemKind.Armour, Rarity.Epic, "Every dent is recorded in the garrison's ledger, with an apology.") { Slot = GearSlot.Chest, Stats = [("Armour", 640), ("Health", 820)] },
            new("Hollow Helm", "helmet", ItemKind.Armour, Rarity.Rare, "Whispers, but only good advice.") { Slot = GearSlot.Head, Stats = [("Armour", 310), ("Health", 340)] },
            new("Falcon Visor", "visored-helm", ItemKind.Armour, Rarity.Rare, "You see less, but you see it first.") { Slot = GearSlot.Head, Stats = [("Armour", 272), ("Critical", 11), ("Haste", 3)] },
            new("Moth-Eaten Cowl", "hood", ItemKind.Armour, Rarity.Fine, "The moths went on to do great things.") { Slot = GearSlot.Head, Stats = [("Armour", 96), ("Spell power", 88), ("Mana", 120)] },
            new("Crown of the Short Reign", "crown", ItemKind.Armour, Rarity.Legendary, "Nine days, and people still talk about the parties.") { Slot = GearSlot.Head, Stats = [("Armour", 180), ("Health", 460), ("Critical", 8), ("Haste", 12)] },
            new("Thornwood Jerkin", "leather-armor", ItemKind.Armour, Rarity.Rare, "Quiet in the trees, and faintly smug about it.") { Slot = GearSlot.Chest, Stats = [("Armour", 412), ("Critical", 14), ("Haste", 9)] },
            new("Robe of Low Tide", "robe", ItemKind.Armour, Rarity.Epic, "The hem is always wet.") { Slot = GearSlot.Chest, Stats = [("Armour", 184), ("Spell power", 210), ("Mana", 340)] },
            new("Drill Yard Harness", "lamellar", ItemKind.Armour, Rarity.Common, "Forty recruits have worn it. It outlasted most of them.") { Slot = GearSlot.Chest, Stats = [("Armour", 468), ("Health", 720)] },
            new("Surefoot Boots", "boots", ItemKind.Armour, Rarity.Fine, "Resoled four times by the same cobbler.") { Slot = GearSlot.Feet, Stats = [("Armour", 142), ("Haste", 7)] },
            new("Stoneguard Grips", "gauntlet", ItemKind.Armour, Rarity.Common, "Good for holding things that would rather not be held.") { Slot = GearSlot.Hands, Stats = [("Armour", 155)] },
            new("Band of the Ninth", "ring", ItemKind.Armour, Rarity.Legendary, "The other eight are accounted for.") { Slot = GearSlot.Ring, Stats = [("Spell power", 98), ("Critical", 9)] },
            new("Heartglass", "gem-pendant", ItemKind.Armour, Rarity.Rare, "Beats once an hour.") { Slot = GearSlot.Neck, Stats = [("Health", 510)] },
            new("Gatekeeper", "shield", ItemKind.Armour, Rarity.Rare, "Has been knocked on, politely, by a battering ram.") { Slot = GearSlot.OffHand, Stats = [("Armour", 420), ("Health", 180)] },
            new("Oathkeeper's Ember", "fire-dash", ItemKind.Armour, Rarity.Epic, "Burns brighter near a promise, and brightest near a broken one.") { Slot = GearSlot.OffHand, Stats = [("Spell power", 136), ("Mana", 220)] },
            new("Stormcrow Mantle", "pauldrons", ItemKind.Armour, Rarity.Epic, "The feathers point into the wind, whatever the wind thinks.") { Slot = GearSlot.Shoulders, Stats = [("Armour", 262), ("Haste", 6)] },
            new("Kneeler's Greaves", "greaves", ItemKind.Armour, Rarity.Rare, "Worn smooth at the knees, by prayer or by plumbing.") { Slot = GearSlot.Legs, Stats = [("Armour", 298), ("Health", 240)] },
            new("Red Tonic", "health-potion", ItemKind.Consumable, Rarity.Common, "Restores 1,200 health. Tastes of iron and cherries.") { Count = 12 },
            new("Cloudy Tonic", "potion-ball", ItemKind.Consumable, Rarity.Fine, "Restores 600 mana, and briefly the memory of a melody.") { Count = 5 },
            new("Trail Bread", "bread", ItemKind.Consumable, Rarity.Common, "Keeps for a year. Improves for none of it.") { Count = 8 },
            new("Smoked Haunch", "meat", ItemKind.Consumable, Rarity.Common, "Doubles health regained at a campfire.") { Count = 3 },
            new("Lantern Cap", "mushroom", ItemKind.Consumable, Rarity.Fine, "Glows faintly when it is safe to eat.") { Count = 6 },
            new("Cinder Opal", "gems", ItemKind.Curio, Rarity.Rare, "A jeweller could set this. A dragon would want it back.") { Count = 2 },
            new("Barrow Key", "key", ItemKind.Curio, Rarity.Epic, "The lock it fits is under the hill, and is not a door."),
            new("Torn Edict", "scroll-unfurled", ItemKind.Curio, Rarity.Common, "\"…and by this seal all debts to the crown are\""),
            new("Field Bestiary", "book-cover", ItemKind.Curio, Rarity.Fine, "The chapter on mimics has been eaten."),
            new("Bent Compass", "compass", ItemKind.Curio, Rarity.Rare, "Points to whatever you last lied about."),
            new("Champion's Wreath", "laurels", ItemKind.Curio, Rarity.Epic, "Won fairly, which is the unusual part."),
            new("Quill of Record", "quill-ink", ItemKind.Curio, Rarity.Fine, "Refuses to write anything untrue. It is seldom used."),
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
        if (Places[from] is { } moved && Places[to] is { } there && moved.Name == there.Name)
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
    public bool CanSplit(int from, int to) => from != to && CanSplit(from) && (Places[to] is not { } there || there.Name == Places[from]!.Name);

    /// <summary>Takes some of a stack to another place.</summary>
    public void Split(int from, int to, int take)
    {
        var item = Places[from]!;
        if (Places[to] is { } there)
            there.Count += take;
        else
            Places[to] = item with { Count = take };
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
        var same = item.Slot == null ? Array.FindIndex(Places, there => there?.Name == item.Name) : -1;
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
