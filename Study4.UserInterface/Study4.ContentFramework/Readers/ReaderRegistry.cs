using Microsoft.Xna.Framework.Content;

namespace Study4.ContentFramework.Readers;

public static class ReaderRegistry
{
    public static void Initialize()
    {
        AddDefaultInstance<AnimationReader>();
        AddDefaultInstance<AnimationSetReader>();
        AddDefaultInstance<BitArrayReader>();
        AddDefaultInstance<ModelReader>();
        AddDefaultInstance<UiAtlasReader>();
    }

    private static void AddDefaultInstance<T>() where T : ContentTypeReader, new()
    {
        var reader = new T();
        ContentTypeReaderManager.AddTypeCreator(typeof(T).FullName, () => reader);
    }
}
