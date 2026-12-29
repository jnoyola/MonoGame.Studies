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

public sealed record Ability(string Name, string Icon, float Cooldown, int Cost, int Power, uint Top, uint Bottom)
{
    public float Remaining { get; set; }
    /// <summary>Counts its casts, so the UI can answer each one.</summary>
    public int Casts { get; set; }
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
    public int MaxMana = 1800;
    public float Mana = 1500f;
    public int Target;
    public int Gold = 12480;
    public int Defeated = 3;
    public const int DefeatGoal = 12;

    public readonly Ability[] Abilities =
    [
        new("Fireball", "fireball", 2.4f, 90, 840, 0xFF9A4D, 0xB8321F),
        new("Ice Lance", "ice-spear", 5f, 140, 1120, 0x8FD8FF, 0x2E6BC4),
        new("Storm Call", "lightning-storm", 9f, 260, 1650, 0xB49BFF, 0x5236B8),
        new("Earthbreaker", "earth-crack", 14f, 320, 2100, 0xE0B36A, 0x7A4A20),
        new("Mend", "healing", 11f, 220, -900, 0x9BEB9A, 0x2F8A52),
    ];

    public readonly Aura[] Auras =
    [
        new("fire-dash", 24f, false) { Remaining = 19f },
        new("shield", 40f, false) { Remaining = 33f },
        new("skull-crossed-bones", 12f, true) { Remaining = 7f },
    ];

    private static readonly (string Icon, string Name)[] Loot =
    [
        ("gems", "Cinder Opal"), ("coins", "340 gold"), ("scroll-unfurled", "Torn Edict"), ("potion-ball", "Cloudy Tonic"), ("key", "Barrow Key"),
    ];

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
        // Heal when hurt, or else the strongest that is ready.
        if (Hero.HealthPart < 0.55f && TryCast(4))
            return;
        for (int i = 3; i >= 0; --i)
        {
            if (TryCast(i))
                return;
        }
    }

    /// <summary>The player casts; the fight then leaves the casting to them for a while.</summary>
    public bool Cast(int index)
    {
        _manual = ManualTime;
        return TryCast(index);
    }

    private bool TryCast(int index)
    {
        var ability = Abilities[index];
        if (ability.Remaining > 0f || Mana < ability.Cost || !TargetUnit.Alive)
            return false;
        ability.Remaining = ability.Cooldown;
        ++ability.Casts;
        Mana -= ability.Cost;
        if (ability.Power < 0)
        {
            var healed = Math.Min(Hero.MaxHealth - Hero.Health, -ability.Power + _random.Next(200));
            Hero.Health += healed;
            OnHit?.Invoke(new Hit(-1, healed, HitKind.Heal));
            return true;
        }
        Strike(Target, ability.Power);
        // The storm and the quake reach everyone.
        for (int i = 0; index >= 2 && i < Enemies.Length; ++i)
        {
            if (i != Target && Enemies[i].Alive)
                Strike(i, ability.Power / 3);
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
        var (icon, name) = Loot[_nextLoot++ % Loot.Length];
        OnLoot?.Invoke(icon, name);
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
