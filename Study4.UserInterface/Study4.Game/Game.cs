using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Study4.ContentFramework.Models;
using Study4.ContentFramework.Readers;
using Study4.Game.Input;
using Study4.Game.Scene;
using Study4.Game.Screens;
using Study4.Game.UI;

namespace Study4.Game;

/// <summary>
/// The interface testbed: a fight in a small arena that plays itself, with a HUD over it, the menus a game has,
/// and a crowd of unit frames to measure.
/// </summary>
public sealed class Game : Microsoft.Xna.Framework.Game
{
    // The game under the UI.
    private readonly GameControls _controls = new();
    private readonly InputSystem _input;
    private readonly Encounter _encounter = new();
    private readonly Chest _chest = new();
    private readonly MapNotes _notes = new();
    private readonly Options _options = new();
    private readonly Func<int, bool> _isFighting;
    private Arena _arena = null!;

    // The UI.
    private readonly bool _keepsWork;
    private UiBatch _batch = null!;
    private BackdropBlur _backdrop = null!;
    private Ui _ui = null!;
    private WorldLayer _world = null!;
    private GameMenus _menus = null!;
    private bool _inMenu;

    // The study's own.
    private Gallery _gallery = null!;
    private bool _showGallery;
    private Crowd _crowd = null!;
    private int _crowdSize;
    private float _time;

    /// <param name="keepsWork">False has the UI do all its work again every frame, to compare (<see cref="Ui.KeepsWork"/>).</param>
    public Game(bool keepsWork = true)
    {
        _keepsWork = keepsWork;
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
        _isFighting = i => !_inMenu && _encounter.Enemies[i].Alive;
    }

    // Read by the measurement tools' HUD.
    public int Instances => _batch.Count;
    public int DrawCalls => _batch.DrawCalls;
    public Ui Ui => _ui;
    public int CrowdSize => _crowd.Count;
    public int CrowdMotion => (int)_crowd.Motion;

    protected override void LoadContent()
    {
        ReaderRegistry.Initialize();
        _arena = new Arena(GraphicsDevice, Content);
        _batch = new UiBatch(GraphicsDevice, Content, Content.Load<UiAtlas>("Fonts/ui"));
        _backdrop = new BackdropBlur(GraphicsDevice, Content);
        _gallery = new Gallery(_batch);
        _ui = new Ui(_batch, Themes.All[0]) { KeepsWork = _keepsWork };
        _ui.Game.Children.Add(_world = new WorldLayer(_encounter, _arena, _options, _controls, _chest));
        _ui.Game.Children.Add(new Hud(_encounter, _controls, _options, _arena, _arena.Portrait(_arena.Player, 256), _arena.Map(1024), _notes, _chest));
        _ui.Game.Children.Add(_crowd = new Crowd());
        _ui.Game.Children.Add(new CrowdNote(_crowd, _controls));
        _menus = new GameMenus(_ui, _controls, _options, new Bag(), _encounter, _arena, _arena.Map(2048), _notes, _chest, Exit);
    }

    protected override void Update(GameTime gameTime)
    {
        var dt = MathF.Min((float)gameTime.ElapsedGameTime.TotalSeconds, 0.1f);
        _time += dt;
        _input.Update(IsActive, Point.Zero);
        var s = _controls.Store;
        if (s.Pressed[_controls.Gallery])
        {
            _showGallery = !_showGallery;
            _ui.InvalidateAll();   // the gallery draws with the same batch
        }
        if (s.Pressed[_controls.Theme])
            _ui.Theme = Themes.All[(Array.IndexOf(Themes.All, _ui.Theme) + 1) % Themes.All.Length];
        if (s.Pressed[_controls.Pause])
            _menus.OpenPause();
        if (s.Pressed[_controls.Inventory])
            _menus.Open(BookPage.Inventory);
        if (s.Pressed[_controls.Equipment])
            _menus.Open(BookPage.Equipment);
        if (s.Pressed[_controls.Map])
            _menus.Open(BookPage.Map);
        if (_chest.Hold(s.Held[_controls.Interact] && _arena.IsAtChest, dt))
            _menus.OpenChest();
        if (s.Pressed[_controls.Crowd])
        {
            _crowdSize = (_crowdSize + 1) % Crowd.Sizes.Length;
            _crowd.SetCount(Crowd.Sizes[_crowdSize]);
        }
        if (s.Pressed[_controls.CrowdMotion] && _crowd.Count > 0)
            _crowd.Motion = (CrowdMotion)(((int)_crowd.Motion + 1) % 3);
        for (int i = 0; i < _controls.Abilities.Length; ++i)
        {
            if (s.Pressed[_controls.Abilities[i]])
                _encounter.Cast(i);
        }
        if (s.Pressed[_controls.NextTarget])
            _encounter.NextTarget();

        if (!_inMenu)
        {
            _encounter.Update(dt);
            _crowd.Simulate(dt);
        }
        _arena.MakeRoom = _ui.Screens.Find<BookScreen>() is { ShowsHero: true };
        _arena.Update(dt, s.Value[_controls.Move], s.Value[_controls.Turn].X, _isFighting);
        _arena.ShowChest(_chest);
        _notes.Update(_arena.Player.Position);
        _ui.Resize(GraphicsDevice.PresentationParameters.BackBufferWidth, GraphicsDevice.PresentationParameters.BackBufferHeight);
        _ui.Update(ReadInput(), dt);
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
            Shortcuts = PressedShortcuts(),
        };
    }

    private ulong PressedShortcuts()
    {
        var pressed = 0ul;
        foreach (var action in _controls.Shortcuts)
            pressed |= _controls.Store.Pressed[action] ? 1ul << action : 0ul;
        return pressed;
    }

    /// <summary>
    /// Going into a menu pauses the fight, hides the HUD and hands the controls over; coming out undoes it.
    /// </summary>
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
        if (_ui.Screens.Find<EquipmentScreen>() != null)
            _arena.Doll.Draw();
        _backdrop.BeginScene();
        _arena.Draw();
        _batch.Backdrop = _backdrop.EndScene(blur: _showGallery || _ui.Theme.Panel.Glass);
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
