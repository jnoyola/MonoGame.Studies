namespace Study5.Game.Combat;

/// <summary>Shared, read-only data that files and other data name by a stable ID.</summary>
public interface IDefinition
{
    /// <summary>Never changes once something has been saved or built with it, whatever the name shown becomes.</summary>
    string Id { get; }
}

/// <summary>Every definition of a kind, by ID.</summary>
public sealed class Definitions<T> where T : class, IDefinition
{
    private readonly Dictionary<string, T> _byId;

    public Definitions(params T[] all)
    {
        All = all;
        _byId = new Dictionary<string, T>(all.Length, StringComparer.Ordinal);
        foreach (var definition in all)
        {
            if (!_byId.TryAdd(definition.Id, definition))
                throw new InvalidOperationException($"Two of {typeof(T).Name} have the ID '{definition.Id}'.");
        }
    }

    public IReadOnlyList<T> All { get; }

    public T this[string id] => _byId.TryGetValue(id, out var definition) ? definition
        : throw new KeyNotFoundException($"No {typeof(T).Name} has the ID '{id}'.");
}
