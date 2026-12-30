namespace Study4.Game;

/// <summary>Someone in the fight.</summary>
public sealed class Unit(string name, int level, int maxHealth)
{
    public readonly string Name = name;
    public readonly int Level = level;
    public readonly int MaxHealth = maxHealth;
    public int Health = maxHealth;
    /// <summary>Seconds until a fallen opponent stands up again.</summary>
    public float Respawn;
    public bool Alive => Health > 0;
    public float HealthPart => Health / (float)MaxHealth;
}

/// <summary>
/// What a spell is: read-only, and named in files by its ID, which never changes. A negative power heals; the
/// colours are the top and bottom of its icon.
/// </summary>
public sealed record AbilityDefinition(string Id, string Name, string Icon, float Cooldown, int Cost, int Power, uint Top, uint Bottom)
{
    /// <summary>A third of it reaches the other opponents too.</summary>
    public bool Spreads { get; init; }
}

/// <summary>A spell the hero knows, and how it stands with it.</summary>
public sealed class Ability(AbilityDefinition definition)
{
    public AbilityDefinition Definition => definition;
    /// <summary>Seconds until it can be used again.</summary>
    public float Remaining { get; set; }
    /// <summary>Counts its casts, so the UI can answer each one.</summary>
    public int Casts { get; set; }
    /// <summary>
    /// Counts the player's tries that came to nothing: it was recharging, there was too little mana, or nobody
    /// to hit.
    /// </summary>
    public int Refusals { get; set; }
}

/// <summary>A blessing or a curse on the hero, for a time.</summary>
public sealed record Aura(string Icon, float Duration, bool Harmful)
{
    public float Remaining { get; set; }
}

public enum HitKind : byte { Damage, Critical, Heal }

/// <summary>Health that someone just lost or gained. Target -1 is the hero.</summary>
public readonly record struct Hit(int Target, int Amount, HitKind Kind);

/// <summary>
/// The game under the UI: a fight that plays itself until the player joins in. It knows nothing of the
/// UI, which reads these fields (<see cref="UI.Binding"/>) and listens to the two events. Seeded, so
/// every run plays the same.
/// </summary>
public sealed class Encounter
{
    private const float ManualTime = 4f;    // how long the fight waits for the player after a key press
    private const int Mend = 4;             // in Abilities, which go from the weakest attack to the strongest before it

    private readonly Random _random = new(4);
    private float _manual, _autoCast = 0.6f, _enemyAttack = 1.2f;
    private int _nextLoot;

    public readonly Unit Hero = new("Maren Holt", 24, 5200);
    public readonly Unit[] Enemies =
    [
        new("Ashen Duelist", 25, 9400),
        new("Hollow Raider", 23, 6100),
        new("Violet Acolyte", 24, 5200),
    ];
    public const int MaxMana = 1800;
    public float Mana = 1500f;
    public int Target;
    public int Gold = 12480;
    public int Defeated = 3;
    public const int DefeatGoal = 12;

    public readonly Ability[] Abilities =
    [
        new(new("fireball", "Fireball", "fireball", 2.4f, 90, 840, 0xFF9A4D, 0xB8321F)),
        new(new("ice_lance", "Ice Lance", "ice-spear", 5f, 140, 1120, 0x8FD8FF, 0x2E6BC4)),
        new(new("storm_call", "Storm Call", "lightning-storm", 9f, 260, 1650, 0xB49BFF, 0x5236B8) { Spreads = true }),
        new(new("earthbreaker", "Earthbreaker", "earth-crack", 14f, 320, 2100, 0xE0B36A, 0x7A4A20) { Spreads = true }),
        new(new("mend", "Mend", "healing", 11f, 220, -900, 0x9BEB9A, 0x2F8A52)),
    ];

    public readonly Aura[] Auras =
    [
        new("fire-dash", 24f, false) { Remaining = 19f },
        new("shield", 40f, false) { Remaining = 33f },
        new("skull-crossed-bones", 12f, true) { Remaining = 7f },
    ];

    private static readonly Item[] Loot =
        [new(ItemLibrary.CinderOpal), new(ItemLibrary.Gold, 340), new(ItemLibrary.TornEdict), new(ItemLibrary.CloudyTonic), new(ItemLibrary.BarrowKey)];

    /// <summary>Which opponents are up, a bit for each.</summary>
    public int Standing
    {
        get
        {
            var standing = 0;
            for (int i = 0; i < Enemies.Length; ++i)
                standing |= Enemies[i].Alive ? 1 << i : 0;
            return standing;
        }
    }

    public Unit TargetUnit => Enemies[Target];

    public event Action<Hit>? OnHit;
    public event Action<string, string>? OnLoot;

    public void Update(float dt)
    {
        Mana = MathF.Min(MaxMana, Mana + 85f * dt);
        foreach (var ability in Abilities)
            ability.Remaining = MathF.Max(0f, ability.Remaining - dt);
        foreach (var aura in Auras)
        {
            aura.Remaining -= dt;
            if (aura.Remaining <= 0f)
                aura.Remaining += aura.Duration;
        }
        foreach (var enemy in Enemies)
        {
            if (enemy.Alive || (enemy.Respawn -= dt) > 0f)
                continue;
            enemy.Health = enemy.MaxHealth;
        }
        if (!TargetUnit.Alive)
            NextTarget();

        _enemyAttack -= dt;
        if (_enemyAttack <= 0f)
        {
            _enemyAttack = 1.1f + _random.NextSingle() * 0.9f;
            var amount = _random.Next(120, 420);
            Hero.Health = Math.Max(Hero.MaxHealth / 8, Hero.Health - amount);
            OnHit?.Invoke(new Hit(-1, amount, HitKind.Damage));
        }

        _manual -= dt;
        _autoCast -= dt;
        if (_manual > 0f || _autoCast > 0f)
            return;
        _autoCast = 0.85f;
        // Heal when hurt, or else the strongest that is ready. The first is left to the player, so one is always
        // there to try.
        if (Hero.HealthPart < 0.55f && TryCast(Mend))
            return;
        for (int i = Mend - 1; i >= 1; --i)
        {
            if (TryCast(i))
                return;
        }
    }

    /// <summary>The player casts; the fight then leaves the casting to them for a while.</summary>
    public bool Cast(int index)
    {
        _manual = ManualTime;
        var cast = TryCast(index);
        if (!cast)
            ++Abilities[index].Refusals;
        return cast;
    }

    private bool TryCast(int index)
    {
        var ability = Abilities[index];
        var spell = ability.Definition;
        if (ability.Remaining > 0f || Mana < spell.Cost || !TargetUnit.Alive)
            return false;
        ability.Remaining = spell.Cooldown;
        ++ability.Casts;
        Mana -= spell.Cost;
        if (spell.Power < 0)
        {
            var healed = Math.Min(Hero.MaxHealth - Hero.Health, -spell.Power + _random.Next(200));
            Hero.Health += healed;
            if (healed > 0)
                OnHit?.Invoke(new Hit(-1, healed, HitKind.Heal));
            return true;
        }
        Strike(Target, spell.Power);
        for (int i = 0; i < Enemies.Length; ++i)
        {
            if (spell.Spreads && i != Target && Enemies[i].Alive)
                Strike(i, spell.Power / 3);
        }
        return true;
    }

    private void Strike(int target, int power)
    {
        var critical = _random.Next(4) == 0;
        var amount = (int)(power * (0.85f + _random.NextSingle() * 0.3f) * (critical ? 1.8f : 1f));
        var enemy = Enemies[target];
        enemy.Health = Math.Max(0, enemy.Health - amount);
        OnHit?.Invoke(new Hit(target, amount, critical ? HitKind.Critical : HitKind.Damage));
        if (enemy.Alive)
            return;
        enemy.Respawn = 2.5f;
        Defeated = Defeated % DefeatGoal + 1;
        Gold += 340;
        var loot = Loot[_nextLoot++ % Loot.Length];
        OnLoot?.Invoke(loot.Icon, loot.Title);
    }

    public void NextTarget()
    {
        for (int i = 1; i <= Enemies.Length; ++i)
        {
            var next = (Target + i) % Enemies.Length;
            if (!Enemies[next].Alive)
                continue;
            Target = next;
            return;
        }
    }
}
