using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Study4.ContentFramework.Models;
using Study4.ContentFramework.Readers;
using Study4.Game.Input;
using Study4.Game.Scene;
using Study4.Game.Screens;
using Study4.Game.UI;

namespace Study4.Game;

public sealed class Game : Microsoft.Xna.Framework.Game
{
    private Arena _arena = null!;
    private UiBatch _batch = null!;
    private BackdropBlur _backdrop = null!;
    private Gallery _gallery = null!;
    private Ui _ui = null!;
    private WorldLayer _world = null!;
    private Hud _hud = null!;
    private readonly GameControls _controls = new();
    private readonly InputSystem _input;
    private readonly Encounter _encounter = new();
    private bool _showGallery;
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
        _input = new InputSystem(_controls.Store);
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
        _ui = new Ui(_batch, Themes.Ember);
        _ui.Root.Children.Add(_world = new WorldLayer(_encounter, _arena));
        _ui.Root.Children.Add(_hud = new Hud(_encounter, _controls, _arena.Portrait(_arena.Player, 256)));
    }

    protected override void Update(GameTime gameTime)
    {
        var dt = MathF.Min((float)gameTime.ElapsedGameTime.TotalSeconds, 0.1f);
        _time += dt;
        _input.Update(IsActive, Point.Zero);
        var s = _controls.Store;
        if (s.Pressed[_controls.Gallery])
            _showGallery = !_showGallery;
        if (s.Pressed[_controls.Theme])
            _ui.Theme = Themes.All[(Array.IndexOf(Themes.All, _ui.Theme) + 1) % Themes.All.Length];
        for (int i = 0; i < _controls.Abilities.Length; ++i)
        {
            if (s.Pressed[_controls.Abilities[i]])
                _encounter.Cast(i);
        }
        if (s.Pressed[_controls.NextTarget])
            _encounter.NextTarget();

        _encounter.Update(dt);
        _arena.Update(dt);
        _ui.Update(dt);
        _world.Follow();
        base.Update(gameTime);
    }

    protected override void Draw(GameTime gameTime)
    {
        _backdrop.BeginScene();
        _arena.Draw();
        _batch.Backdrop = _backdrop.EndScene(blur: true);
        var viewport = GraphicsDevice.Viewport;
        if (_showGallery)
        {
            _batch.Begin();
            _gallery.Draw(viewport.Width, viewport.Height, _time);
            _batch.Flush();
        }
        else
            _ui.Draw(viewport.Width, viewport.Height);
        base.Draw(gameTime);
    }
}
