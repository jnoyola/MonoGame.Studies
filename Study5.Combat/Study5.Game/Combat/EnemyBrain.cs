namespace Study5.Game.Combat;

public enum BrainState : byte
{
    /// <summary>Keeps its distance, circling, until its rest is over and it is given a turn.</summary>
    Waiting,
    /// <summary>It is its turn: closes in and strikes.</summary>
    Engaging,
    /// <summary>In the attack.</summary>
    Attacking,
    /// <summary>Does nothing: a training dummy.</summary>
    Idle,
}

/// <summary>An enemy's mind between steps.</summary>
public struct EnemyBrain
{
    public BrainState State;
    public float Timer;
    /// <summary>Seconds before it asks for a turn.</summary>
    public float Rest;
    /// <summary>Which way it circles, and how long until it changes its mind.</summary>
    public float Strafe, StrafeTime;
    public MoveDefinition? Planned;
    public XorShiftRandom Random;
}
