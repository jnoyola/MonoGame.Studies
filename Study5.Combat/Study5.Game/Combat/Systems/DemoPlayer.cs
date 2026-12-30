using Arch.Core;
using Microsoft.Xna.Framework;
using Study5.Game.Characters;

namespace Study5.Game.Combat.Systems;

/// <summary>
/// Plays the hero by itself (run with <c>--demo</c>): an attract mode, and the way every wave is checked and
/// measured without hands. It fills the same intent as the buttons do, so it can do nothing a player can't,
/// and it lets some attacks through, so the fight has both sides of it.
/// </summary>
public sealed class DemoPlayer(CombatStore store)
{
    private const float AnswerRate = 0.82f;
    private XorShiftRandom _random = new(91);
    private Entity _threat;
    private float _threatTime, _press, _guard;
    private bool _answers;
    private int _strikes;

    public void Read(float dt, bool attacks, out CharacterCommand command, out FighterIntent intent)
    {
        command = default;
        intent = default;
        var world = store.World;
        var body = world.Get<CharacterBody>(store.Player);
        var action = world.Get<ActionState>(store.Player);
        var energy = world.Get<Energy>(store.Player).Value;
        _press -= dt;
        _guard -= dt;

        if (_press <= 0f && action.Kind is not (ActionKind.Stagger or ActionKind.Dodge)
            && Targeting.PickOpen(store, body.Position, Side.Hero, CombatStore.Heading(body.Yaw), store.Settings.FinisherReach - 0.2f, out var open))
        {
            var there = CombatStore.Flat(world.Get<CharacterBody>(open).Position - body.Position);
            intent.Direction = there.LengthSquared() > 1e-4f ? Vector2.Normalize(there) : Vector2.UnitY;
            intent.Heavy = true;
            _press = 0.1f;
            return;
        }

        Entity nearest = default, threat = default;
        float distance = float.MaxValue, soonest = float.MaxValue;
        var close = 0;
        for (int i = 0; i < store.FighterCount; ++i)
        {
            var entity = store.Fighters[i];
            if (entity == store.Player || !store.IsAlive(entity))
                continue;
            var away = CombatStore.Flat(world.Get<CharacterBody>(entity).Position - body.Position).Length();
            if (away < 4.5f)
                ++close;
            if (away < distance)
            {
                distance = away;
                nearest = entity;
            }
            var theirs = world.Get<ActionState>(entity);
            if (theirs.Kind != ActionKind.Attack || theirs.Move is not { ActiveEnd: > 0f } move || away > 4.5f)
                continue;
            var until = move.ActiveStart - theirs.Time;
            if (until > -0.05f && until < soonest)
            {
                soonest = until;
                threat = entity;
            }
        }

        if (soonest < 0.5f)
        {
            // Decides once for each attack whether it saw it coming.
            var started = world.Get<ActionState>(threat).Time;
            if (threat != _threat || started < _threatTime)
                _answers = _random.NextSingle() < AnswerRate;
            _threat = threat;
            _threatTime = started;
            var to = Vector2.Normalize(CombatStore.Flat(world.Get<CharacterBody>(threat).Position - body.Position));
            if (_answers && soonest < 0.14f)
            {
                if (world.Get<ActionState>(threat).Move!.Hit.Unblockable)
                {
                    if (soonest > 0.05f)
                        return;
                    // Past its side, not straight back out of its reach.
                    intent.Direction = Vector2.Normalize(new Vector2(-to.Y, to.X) - to * 0.3f);
                    intent.Dodge = action.Kind != ActionKind.Dodge && _press <= 0f;
                    if (intent.Dodge)
                        _press = 0.3f;
                    return;
                }
                _guard = 0.3f;
            }
            else if (_answers && soonest < 0.3f)
                return;   // hands off the attack, so the answer isn't stuck behind one
        }
        if (_guard > 0f)
        {
            intent.BlockHeld = true;
            return;
        }
        if (distance == float.MaxValue || !attacks)
            return;

        var toward = Vector2.Normalize(CombatStore.Flat(world.Get<CharacterBody>(nearest).Position - body.Position));
        intent.Direction = toward;
        if (distance > 2.6f && action.Kind == ActionKind.Free)
            command.Move = toward;
        if (_press > 0f)
            return;
        if (energy >= 2f && close >= 3)
            (intent.Nova, _press) = (true, 0.6f);
        else if (energy >= 1f && distance is > 5f and < 12f)
            (intent.Bolt, _press) = (true, 0.5f);
        else if (distance < 3.4f)
        {
            var heavy = ++_strikes % 5 == 4;
            (intent.Light, intent.Heavy, _press) = (!heavy, heavy, 0.2f);
        }
    }
}
