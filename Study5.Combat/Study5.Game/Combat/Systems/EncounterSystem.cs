using Arch.Core;
using Microsoft.Xna.Framework;
using Study5.Game.Characters;

namespace Study5.Game.Combat.Systems;

public enum EncounterMode : byte
{
    /// <summary>Waves of enemies, each harder than the last.</summary>
    Waves,
    /// <summary>Dummies that stand still and get replaced: for practising, and judging the feel of a hit.</summary>
    Training,
    /// <summary>One raider and one brute who come back for more: for practising the parry and the dodge.</summary>
    Duel,
    /// <summary>A large crowd all fighting at once, to measure.</summary>
    Crowd,
    /// <summary>No one: the player's own moves, to look at. Only from the command line, so last: the mode key goes round those before it.</summary>
    Alone,
}

/// <summary>Fills the arena: brings in each wave when the last has fallen, and clears the fallen away.</summary>
public sealed class EncounterSystem(CombatStore store, FighterFactory factory, EnemyBrainSystem brains)
{
    /// <summary>Seconds the fallen lie before they are taken away.</summary>
    public const float GoneAfter = 4.2f;
    private const int CrowdSize = 48;

    private static readonly FighterDefinition[][] Waves =
    [
        [Roster.Raider, Roster.Raider, Roster.Raider],
        [Roster.Raider, Roster.Raider, Roster.Raider, Roster.Hexer],
        [Roster.Brute, Roster.Raider, Roster.Raider],
        [Roster.Raider, Roster.Raider, Roster.Raider, Roster.Raider, Roster.Hexer, Roster.Hexer],
        [Roster.Brute, Roster.Brute, Roster.Hexer, Roster.Raider, Roster.Raider],
    ];

    private readonly Entity[] _gone = new Entity[CombatStore.MaxFighters];
    private float _pause;
    private bool _fighting;

    public EncounterMode Mode { get; private set; }
    /// <summary>The wave being fought, from 1; 0 before the first.</summary>
    public int Wave { get; private set; }

    /// <summary>Clears the arena and starts a mode from its beginning.</summary>
    public void Start(EncounterMode mode)
    {
        for (int i = 0; i < 2; ++i)
        {
            var count = 0;
            var query = i == 0 ? store.Brains : store.Fallen;
            foreach (ref var chunk in store.World.Query(in query).GetChunkIterator())
            {
                for (int k = 0; k < chunk.Count; ++k)
                {
                    if (chunk.Entity(k) != store.Player)
                        _gone[count++] = chunk.Entity(k);
                }
            }
            for (int k = 0; k < count; ++k)
                factory.Remove(_gone[k]);
        }
        store.FighterCount = 0;
        factory.ResetSeeds();
        brains.Restart();
        Mode = mode;
        Wave = 0;
        _fighting = false;
        _pause = mode == EncounterMode.Waves ? 1.2f : 0f;
        brains.Settings.MeleeTurns = mode switch { EncounterMode.Crowd => 6, EncounterMode.Duel => 1, _ => 2 };
        brains.Settings.RangedTurns = mode == EncounterMode.Crowd ? 3 : 1;
        brains.Settings.TurnGap = mode == EncounterMode.Crowd ? 0.2f : 0.55f;
    }

    public void Step(float dt)
    {
        ClearFallen(dt);
        if (Mode == EncounterMode.Alone)
            return;
        if (CountEnemies() > 0)
            return;

        if (_fighting)
        {
            _fighting = false;
            _pause = Mode is EncounterMode.Training or EncounterMode.Duel ? 1.2f : 3f;
            if (Mode == EncounterMode.Waves && store.IsAlive(store.Player))
            {
                // The last blow of a wave is worth seeing.
                store.SlowDown(1.1f, 0.22f);
                store.AddCue(new Cue { Kind = CueKind.WaveClear, Amount = Wave });
                ref var vitals = ref store.World.Get<Vitals>(store.Player);
                vitals.Health = MathF.Min(vitals.MaxHealth, vitals.Health + 40f);
            }
            return;
        }
        _pause -= dt;
        if (_pause > 0f || !store.World.IsAlive(store.Player))
            return;
        _fighting = true;
        switch (Mode)
        {
            case EncounterMode.Training:
                for (int i = 0; i < 3; ++i)
                    factory.CreateEnemy(Roster.Dummy, new Vector3((i - 1) * 2.4f, 0f, i == 1 ? 1.5f : 2.6f), MathHelper.Pi, idle: true);
                break;
            case EncounterMode.Duel:
                factory.CreateEnemy(Roster.Brute, new Vector3(-2f, 0f, 2f), MathHelper.Pi);
                factory.CreateEnemy(Roster.Raider, new Vector3(2f, 0f, 2f), MathHelper.Pi);
                break;
            case EncounterMode.Waves:
                Spawn(Waves[Math.Min(Wave, Waves.Length - 1)], 8f);
                // Past the last written wave, the same again with one more raider each time.
                for (int i = Waves.Length; i <= Wave && i < Waves.Length + 12; ++i)
                {
                    var angle = i * 2.39996f;
                    factory.CreateEnemy(Roster.Raider, new Vector3(MathF.Sin(angle) * 10.5f, 0f, MathF.Cos(angle) * 10.5f), angle + MathHelper.Pi);
                }
                ++Wave;
                brains.Settings.MeleeTurns = Wave < 2 ? 1 : Wave < 6 ? 2 : 3;
                store.AddCue(new Cue { Kind = CueKind.WaveStart, Amount = Wave });
                break;
            case EncounterMode.Crowd:
                for (int i = 0; i < CrowdSize; ++i)
                {
                    // An even scatter over a disc (Vogel's sunflower).
                    var angle = i * 2.39996f;
                    var radius = 4f + 9f * MathF.Sqrt((i + 0.5f) / CrowdSize);
                    var position = new Vector3(MathF.Sin(angle) * radius, 0f, MathF.Cos(angle) * radius);
                    factory.CreateEnemy(i % 8 == 0 ? Roster.Brute : i % 5 == 0 ? Roster.Hexer : Roster.Raider, position, angle + MathHelper.Pi);
                }
                break;
        }
    }

    private void Spawn(FighterDefinition[] group, float radius)
    {
        for (int i = 0; i < group.Length; ++i)
        {
            var angle = MathHelper.TwoPi * i / group.Length + Wave * 0.7f;
            factory.CreateEnemy(group[i], new Vector3(MathF.Sin(angle) * radius, 0f, MathF.Cos(angle) * radius), angle + MathHelper.Pi);
        }
    }

    private int CountEnemies()
    {
        var count = 0;
        foreach (ref var chunk in store.World.Query(in store.Brains).GetChunkIterator())
            count += chunk.Count;
        return count;
    }

    private void ClearFallen(float dt)
    {
        var count = 0;
        foreach (ref var chunk in store.World.Query(in store.Fallen).GetChunkIterator())
        {
            var dead = chunk.GetSpan<Dead>();
            for (int i = 0; i < chunk.Count; ++i)
            {
                dead[i].Age += dt;
                if (dead[i].Age >= GoneAfter && chunk.Entity(i) != store.Player)
                    _gone[count++] = chunk.Entity(i);
            }
        }
        for (int i = 0; i < count; ++i)
            factory.Remove(_gone[i]);
    }
}
