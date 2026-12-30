using Microsoft.Xna.Framework;

namespace Study1.Game;

internal record struct Position(Matrix Transform);

internal record struct BoneTransforms(Matrix[] Matrices);

internal record struct CharacterState(int Row, int Col, bool IsRunning, bool IsWaving, bool IsHeadDown);

/// <summary>When a character next does each action, and the random sequence those times come from.</summary>
internal struct ActionTimer
{
    public XorShiftRandom Random;
    public float NextWaveSeconds;
}
