using Arch.Core;
using Study5.Game.Characters;
using Study5.Game.Combat.Systems;
using Study5.Game.Physics;

namespace Study5.Game.Combat;

/// <summary>What the player wants this step: from the buttons, the demo, a test's script or a network.</summary>
/// <remarks>Asked for inside the step, once clocks have run: the demo decides by the fight as it then stands.</remarks>
public delegate void PlayerBrain(out CharacterCommand command, out FighterIntent intent);

/// <summary>
/// The whole fight: its data, and the systems over it in order. Needs the arena to collide with and the
/// weapon paths, and nothing that draws, so it runs the same with a picture or without. Presentation reads
/// <see cref="Store"/> after each step and never changes it.
/// </summary>
public sealed class CombatSimulation : IDisposable
{
    /// <summary>Seconds in a step (see Study 3): fine enough that a swing sweeps 10 to 20 cm in one.</summary>
    public const float StepTime = 1f / 120f;

    public readonly CombatStore Store = new();
    public readonly EncounterSystem Encounter;
    public readonly LockOnSystem LockOn;
    private readonly ClockSystem _clock;
    private readonly EnemyBrainSystem _brains;
    private readonly ActionSystem _actions;
    private readonly MovementSystem _movement;
    private readonly HitDetectionSystem _hits;
    private readonly ProjectileSystem _projectiles;
    private readonly DamageSystem _damage;
    private readonly FighterFactory _factory;

    public CombatSimulation(CollisionWorld collision, WeaponPaths paths)
    {
        paths.Apply();
        _factory = new FighterFactory(Store);
        _clock = new ClockSystem(Store);
        _brains = new EnemyBrainSystem(Store);
        LockOn = new LockOnSystem(Store);
        _actions = new ActionSystem(Store);
        _movement = new MovementSystem(Store, new CharacterMovementSystem(collision));
        _hits = new HitDetectionSystem(Store);
        _projectiles = new ProjectileSystem(Store, collision);
        _damage = new DamageSystem(Store);
        Encounter = new EncounterSystem(Store, _factory, _brains);
        _factory.Warm(60);
    }

    /// <summary>Clears the arena, and starts a mode with a new player.</summary>
    public void Restart(EncounterMode mode)
    {
        _projectiles.Clear();
        Encounter.Start(mode);
        if (Store.World.IsAlive(Store.Player))
            _factory.Remove(Store.Player);
        _factory.CreatePlayer(Arena.Start, 0f);
        Store.CueCount = Store.DeathCount = Store.Combo = 0;
        Store.SlowTime = Store.WitchTime = 0f;
        if (mode != EncounterMode.Waves)
            Encounter.Step(StepTime);
    }

    /// <summary>One step of the fight: every system, in order.</summary>
    /// <param name="viewYaw">Which way the player looks: enemies in view attack first.</param>
    public void Step(float viewYaw, PlayerBrain player)
    {
        _clock.Step(StepTime);
        ReadPlayer(player);
        _brains.Step(StepTime, viewYaw);
        _actions.Step();
        _projectiles.Launch();
        _movement.Step();
        _hits.Step();
        _projectiles.Step(StepTime);
        _damage.Step();
        Encounter.Step(StepTime);
    }

    /// <summary>Whom the player is locked on to, if anyone.</summary>
    public bool Locked(out Entity target)
    {
        target = default;
        if (!Store.IsAlive(Store.Player))
            return false;
        var lockOn = Store.World.Get<LockOn>(Store.Player);
        target = lockOn.Target;
        return lockOn.Active && Store.IsAlive(target);
    }

    private void ReadPlayer(PlayerBrain player)
    {
        if (!Store.IsAlive(Store.Player))
            return;
        var world = Store.World;
        ref var command = ref world.Get<CharacterCommand>(Store.Player);
        ref var intent = ref world.Get<FighterIntent>(Store.Player);
        player(out command, out intent);
        if (!Locked(out var target))
            return;
        intent.Target = target;
        intent.HasTarget = true;
        // Locked on, the player circles the target facing it, except at a sprint.
        if (!command.Sprint)
        {
            command.Face = true;
            command.FaceYaw = CombatStore.YawOf(CombatStore.Flat(world.Get<CharacterBody>(target).Position - world.Get<CharacterBody>(Store.Player).Position));
        }
    }

    public void Dispose() => Store.Dispose();
}
