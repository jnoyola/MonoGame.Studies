namespace Study4.Game;

public enum Rarity : byte { Common, Fine, Rare, Epic, Legendary }

public enum ItemKind : byte { Weapon, Armour, Consumable, Curio }

public sealed record Item(string Name, string Icon, ItemKind Kind, Rarity Rarity, string Text)
{
    /// <summary>What it adds when worn: name and amount, against what the hero wears now.</summary>
    public (string Name, int Amount, int Change)[] Stats { get; init; } = [];
    public int Count { get; set; } = 1;
}

/// <summary>The hero's bag: a fixed number of places, some empty.</summary>
public sealed class Bag
{
    public const int Size = 64;

    public readonly Item?[] Places = new Item?[Size];
    /// <summary>Counts changes, so the UI rereads the places only after one.</summary>
    public int Version { get; private set; }

    public Bag()
    {
        Item[] items =
        [
            new("Dawnbreaker", "broadsword", ItemKind.Weapon, Rarity.Legendary, "Forged the morning the city fell, and warm to the touch ever since.") { Stats = [("Attack", 412, 86), ("Critical", 18, 6), ("Haste", 4, -3)] },
            new("Grove Splitter", "battle-axe", ItemKind.Weapon, Rarity.Rare, "The haft is living ash. It has opinions about being swung.") { Stats = [("Attack", 367, 41), ("Haste", 2, -5)] },
            new("Tidecaller", "wizard-staff", ItemKind.Weapon, Rarity.Epic, "Drives back water, rain and unwelcome company.") { Stats = [("Spell power", 455, 120), ("Mana", 260, 80)] },
            new("Fletcher's Regret", "high-shot", ItemKind.Weapon, Rarity.Fine, "Pulls a little to the left. You learn to stand a little to the right.") { Stats = [("Attack", 288, -38), ("Haste", 11, 4)] },
            new("Warden's Plate", "breastplate", ItemKind.Armour, Rarity.Epic, "Every dent is recorded in the garrison's ledger, with an apology.") { Stats = [("Armour", 640, 95), ("Health", 820, 210)] },
            new("Hollow Helm", "helmet", ItemKind.Armour, Rarity.Rare, "Whispers, but only good advice.") { Stats = [("Armour", 310, 22), ("Health", 340, 0)] },
            new("Surefoot Boots", "boots", ItemKind.Armour, Rarity.Fine, "Resoled four times by the same cobbler.") { Stats = [("Armour", 142, -8), ("Haste", 7, 5)] },
            new("Stoneguard Grips", "gauntlet", ItemKind.Armour, Rarity.Common, "Good for holding things that would rather not be held.") { Stats = [("Armour", 155, 12)] },
            new("Band of the Ninth", "ring", ItemKind.Armour, Rarity.Legendary, "The other eight are accounted for.") { Stats = [("Spell power", 98, 98), ("Critical", 9, 9)] },
            new("Heartglass", "gem-pendant", ItemKind.Armour, Rarity.Rare, "Beats once an hour.") { Stats = [("Health", 510, 130)] },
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
            Places[i < 13 ? i : i < 18 ? i + 2 : i * 2 - 8] = items[i];
    }

    /// <summary>Moves what is in one place to another, and what was there back.</summary>
    public void Swap(int a, int b)
    {
        (Places[a], Places[b]) = (Places[b], Places[a]);
        ++Version;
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
