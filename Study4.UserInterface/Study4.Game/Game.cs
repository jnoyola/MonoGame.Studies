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
    private GameMenus _menus = null!;
    private readonly Options _options = new();
    private bool _inMenu;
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
        _ui.Game.Children.Add(_world = new WorldLayer(_encounter, _arena, _options));
        _ui.Game.Children.Add(new Hud(_encounter, _controls, _options, _arena.Portrait(_arena.Player, 256)));
        _menus = new GameMenus(_ui, _controls, _options, new Bag(), _encounter, Exit);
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
        if (s.Pressed[_controls.Pause])
            _menus.OpenPause();
        if (s.Pressed[_controls.Inventory])
            _menus.OpenInventory();
        for (int i = 0; i < _controls.Abilities.Length; ++i)
        {
            if (s.Pressed[_controls.Abilities[i]])
                _encounter.Cast(i);
        }
        if (s.Pressed[_controls.NextTarget])
            _encounter.NextTarget();

        if (!_inMenu)
            _encounter.Update(dt);
        _arena.MakeRoom = _ui.Screens.Front is InventoryScreen;
        _arena.Update(dt);
        _ui.Resize(GraphicsDevice.PresentationParameters.BackBufferWidth, GraphicsDevice.PresentationParameters.BackBufferHeight);
        _ui.Update(ReadInput(), dt);
        (_ui.Screens.Front as InventoryScreen)?.Follow();
        SetInMenu(!_ui.Screens.IsEmpty);
        IsMouseVisible = _inMenu && _ui.Input.HasPointer;
        _world.Follow();
        base.Update(gameTime);
    }

    /// <summary>The frame's input in the UI's terms: the actions of the menu map, and the pointer.</summary>
    private UiInput ReadInput()
    {
        var s = _controls.Store;
        return new UiInput
        {
            HasPointer = s.ActiveDevice == InputDevice.KeyboardMouse,
            Pointer = _input.Pointer,
            PointerHeld = _input.PointerHeld,
            Wheel = _input.Wheel,
            Navigate = s.Value[_controls.Navigate],
            SubmitPressed = s.Pressed[_controls.Submit],
            SubmitHeld = s.Held[_controls.Submit],
            CancelPressed = s.Pressed[_controls.Cancel],
            PreviousTabPressed = s.Pressed[_controls.PreviousTab],
            NextTabPressed = s.Pressed[_controls.NextTab],
        };
    }

    /// <summary>Going into a menu pauses the fight, hides the HUD and hands the controls over; coming out undoes it.</summary>
    private void SetInMenu(bool inMenu)
    {
        if (_inMenu == inMenu)
            return;
        _inMenu = inMenu;
        _controls.Store.SetMapEnabled(_controls.Gameplay, !inMenu);
        _controls.Store.SetMapEnabled(_controls.Menu, inMenu);
        _ui.Game.Play(inMenu ? Motion.FadeOut : Motion.FadeIn);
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
            _ui.Draw();
        base.Draw(gameTime);
    }
}
