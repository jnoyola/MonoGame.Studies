using System.Runtime.CompilerServices;
using Arch.Core;
using Microsoft.Xna.Framework;

namespace Study1.Game.Systems;

/// <summary>Decides what each character does: when it starts running, when it waves and whether its head is down.</summary>
internal struct ActionSystem : IForEach<CharacterState, ActionTimer>
{
    // Seconds between one character's waves: about 17 on average.
    public const float MinWaveInterval = 8f;
    public const float MaxWaveInterval = 25f;

    public required GameTime GameTime;
    public required bool IsHeadDown;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly void Update(ref CharacterState characterState, ref ActionTimer actionTimer)
    {
        // Set each character's head based on the global state.
        characterState.IsHeadDown = IsHeadDown;

        // Start each character running based on position.
        if (GameTime.TotalGameTime.TotalSeconds * 10 > characterState.Row + characterState.Col * 1.4)
        {
            characterState.IsRunning = true;
        }

        // Start each character waving when its timer is up, for one update, then pick its next time.
        characterState.IsWaving = GameTime.TotalGameTime.TotalSeconds >= actionTimer.NextWaveSeconds;
        if (characterState.IsWaving)
        {
            actionTimer.NextWaveSeconds += MathHelper.Lerp(MinWaveInterval, MaxWaveInterval, actionTimer.Random.NextSingle());
        }
    }
}
