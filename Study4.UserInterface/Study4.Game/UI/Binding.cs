namespace Study4.Game.UI;

/// <summary>A link from game data to an element, checked once a frame.</summary>
public abstract class Binding
{
    internal int Index = -1;
    internal abstract void Poll();
}

/// <summary>
/// Reads a value each frame and passes it on only when it changed, so text is formatted, laid out and
/// drawn again only then. The game's data needs no events and doesn't know the UI.
/// </summary>
internal sealed class Binding<TElement, T>(TElement element, Func<T> read, Action<TElement, T> apply) : Binding
{
    private T _last = default!;
    private bool _read;

    internal override void Poll()
    {
        var value = read();
        if (_read && EqualityComparer<T>.Default.Equals(value, _last))
            return;
        _last = value;
        _read = true;
        apply(element, value);
    }
}

public static class BindingExtensions
{
    /// <summary>
    /// Keeps an element in step with the game: <c>label.Bind(() => hero.Gold, (l, gold) => l.Set(gold))</c>.
    /// Returns the element, to go on building.
    /// </summary>
    public static TElement Bind<TElement, T>(this TElement element, Func<T> read, Action<TElement, T> apply) where TElement : Element
    {
        element.AddBinding(new Binding<TElement, T>(element, read, apply));
        return element;
    }
}

/// <summary>
/// The bindings of every element in the UI, in no order: adding and removing cost the same however many there
/// are.
/// </summary>
public sealed class BindingList
{
    private Binding[] _items = new Binding[64];

    public int Count { get; private set; }

    internal void Add(Binding binding)
    {
        if (Count == _items.Length)
            Array.Resize(ref _items, Count * 2);
        binding.Index = Count;
        _items[Count++] = binding;
    }

    internal void Remove(Binding binding)
    {
        var last = _items[--Count];
        _items[binding.Index] = last;
        last.Index = binding.Index;
        _items[Count] = null!;
        binding.Index = -1;
    }

    internal void Poll()
    {
        for (int i = 0; i < Count; ++i)
            _items[i].Poll();
    }
}
