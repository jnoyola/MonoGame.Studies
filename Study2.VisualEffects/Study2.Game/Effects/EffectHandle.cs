namespace Study2.Game.Effects;

/// <summary>
/// Refers to one play of an effect: its instance in the pools, and which use of that instance it is. The
/// instance plays other effects later, each a new generation, so a handle kept too long refers to nothing
/// rather than to whatever plays there now. The default handle never refers to anything.
/// </summary>
public readonly record struct EffectHandle(int Slot, int Generation);
