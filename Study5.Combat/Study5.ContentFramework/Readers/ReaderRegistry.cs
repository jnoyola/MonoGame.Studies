using Microsoft.Xna.Framework.Content;

namespace Study5.ContentFramework.Readers;

public static class ReaderRegistry
{
    public static void Initialize()
    {
        AddDefaultInstance<AnimationReader>();
        AddDefaultInstance<AnimationSetReader>();
        AddDefaultInstance<BitArrayReader>();
        AddDefaultInstance<ModelReader>();
    }

    /// <summary>For a reader that lives in another assembly, as with a game's own types.</summary>
    public static void Add<T>() where T : ContentTypeReader, new() => AddDefaultInstance<T>();

    private static void AddDefaultInstance<T>() where T : ContentTypeReader, new()
    {
        var reader = new T();
        ContentTypeReaderManager.AddTypeCreator(typeof(T).FullName, () => reader);
    }
}
