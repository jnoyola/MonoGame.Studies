using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Study4.ContentFramework.Models;
using Study4.ContentFramework.Readers;
using Study4.Game.Scene;
using Study4.Game.UI;

namespace Study4.Game;

public sealed class Game : Microsoft.Xna.Framework.Game
{
    private Arena _arena = null!;
    private UiBatch _batch = null!;
    private BackdropBlur _backdrop = null!;
    private Gallery _gallery = null!;
    private float _time;

    public Game()
    {
        _ = new GraphicsDeviceManager(this)
        {
            PreferredBackBufferWidth = 1600,
            PreferredBackBufferHeight = 900,
            SynchronizeWithVerticalRetrace = true,
            GraphicsProfile = GraphicsProfile.HiDef,
        };
        Window.AllowUserResizing = true;
        IsMouseVisible = true;
        IsFixedTimeStep = false;
        Content.RootDirectory = "Content";
    }

    public int Instances => _batch.Count;
    public int DrawCalls => _batch.DrawCalls;

    protected override void LoadContent()
    {
        ReaderRegistry.Initialize();
        _arena = new Arena(GraphicsDevice, Content);
        _batch = new UiBatch(GraphicsDevice, Content, Content.Load<UiAtlas>("Fonts/ui"));
        _backdrop = new BackdropBlur(GraphicsDevice, Content);
        _gallery = new Gallery(_batch);
    }

    protected override void Update(GameTime gameTime)
    {
        var dt = MathF.Min((float)gameTime.ElapsedGameTime.TotalSeconds, 0.1f);
        _time += dt;
        _arena.Update(dt);
        base.Update(gameTime);
    }

    protected override void Draw(GameTime gameTime)
    {
        _backdrop.BeginScene();
        _arena.Draw();
        _batch.Backdrop = _backdrop.EndScene(blur: true);
        _batch.Begin();
        _gallery.Draw(GraphicsDevice.Viewport.Width, GraphicsDevice.Viewport.Height, _time);
        _batch.Flush();
        base.Draw(gameTime);
    }
}
