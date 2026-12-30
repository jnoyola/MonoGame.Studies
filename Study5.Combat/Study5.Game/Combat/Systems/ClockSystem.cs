namespace Study5.Game.Combat.Systems;

/// <summary>
/// First in a step: gives each fighter its own time (none while frozen by hit stop, less in slow motion),
/// lets poise recover, and gathers the living for the systems that compare them in pairs.
/// </summary>
public sealed class ClockSystem(CombatStore store)
{
    private const float PoiseDelay = 2.5f;
    private const float PoiseRefillTime = 1.5f;

    public void Step(float dt)
    {
        store.HitCount = store.DeathCount = 0;
        store.FighterCount = 0;
        store.WitchTime = MathF.Max(0f, store.WitchTime - dt);
        store.SinceCombo += dt;
        if (store.SinceCombo > 2.5f)
            store.Combo = 0;
        foreach (ref var chunk in store.World.Query(in store.Living).GetChunkIterator())
        {
            var clocks = chunk.GetSpan<LocalClock>();
            var vitals = chunk.GetSpan<Vitals>();
            var fighters = chunk.GetSpan<Fighter>();
            for (int i = 0; i < chunk.Count; ++i)
            {
                ref var clock = ref clocks[i];
                if (clock.Freeze > 0f)
                {
                    clock.Freeze -= dt;
                    clock.Dt = 0f;
                }
                else
                    clock.Dt = store.WitchTime > 0f && fighters[i].Side != Side.Hero ? dt * CombatStore.WitchRate : dt;

                ref var v = ref vitals[i];
                v.SinceHit += clock.Dt;
                v.Mercy -= clock.Dt;
                v.Open = MathF.Max(0f, v.Open - clock.Dt);
                if (v.SinceHit > PoiseDelay)
                    v.Poise = MathF.Min(v.MaxPoise, v.Poise + v.MaxPoise * clock.Dt / PoiseRefillTime);

                if (store.FighterCount < CombatStore.MaxFighters)
                    store.Fighters[store.FighterCount++] = chunk.Entity(i);
            }
        }
        // The hit stop of a killing blow holds the body too.
        foreach (ref var chunk in store.World.Query(in store.Fallen).GetChunkIterator())
        {
            foreach (ref var clock in chunk.GetSpan<LocalClock>()[..chunk.Count])
                clock.Freeze -= dt;
        }
    }
}
