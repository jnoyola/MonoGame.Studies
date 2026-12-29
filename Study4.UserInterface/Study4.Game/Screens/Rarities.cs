using Study4.Game.UI;

namespace Study4.Game.Screens;

/// <summary>What each rarity looks like, the same in every theme: players learn these colours.</summary>
public static class Rarities
{
    private static readonly uint[] Tops = [0xE9E6DE, 0xA8EFA0, 0x9CCBFF, 0xDDB0FF, 0xFFD98A];
    private static readonly uint[] Bottoms = [0xA9A9B0, 0x4DAF5C, 0x4683E0, 0x9450DD, 0xEE8F2E];
    // On a pale panel: the same hues, deep enough to read.
    private static readonly uint[] Inks = [0x54483C, 0x2C6B2A, 0x1F559C, 0x6B2BA8, 0xA35408];

    // Made once for each, so that showing a thing makes no garbage.
    private static readonly Func<Theme, Fill>[] Fills = ForEach<Fill>((_, r) => new Fill(Paint.Rgb(Tops[r]), Paint.Rgb(Bottoms[r])));
    private static readonly Func<Theme, Fill>[] PanelFills = ForEach<Fill>((t, r) => t.IsPale ? Paint.Rgb(Inks[r]) : Fills[r](t));
    private static readonly Func<Theme, Style>[] Slots = ForEach((t, r) =>
    {
        var (top, bottom) = t.Slot.Fill;
        return t.Slot with
        {
            Fill = new Fill(top, bottom.A == 255 ? Paint.Mix(bottom, Paint.Rgb(Bottoms[r]), 0.4f) : Paint.Rgb(Bottoms[r], 0.34f)),
            Border = Paint.Rgb(Bottoms[r], 0.7f),
        };
    });

    /// <summary>For an icon in its slot.</summary>
    public static Func<Theme, Fill> Fill(Rarity rarity) => Fills[(int)rarity];
    /// <summary>For text and icons straight on a panel.</summary>
    public static Func<Theme, Fill> OnPanel(Rarity rarity) => PanelFills[(int)rarity];
    public static Func<Theme, Style> Slot(Rarity rarity) => Slots[(int)rarity];

    private static Func<Theme, T>[] ForEach<T>(Func<Theme, int, T> look) =>
        [.. Enumerable.Range(0, Tops.Length).Select(r => (Func<Theme, T>)(t => look(t, r)))];
}
