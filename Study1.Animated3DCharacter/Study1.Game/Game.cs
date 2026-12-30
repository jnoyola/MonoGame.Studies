using Arch.Core;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Schedulers;
using Study1.ContentFramework.Models;
using Study1.ContentFramework.Readers;
using Study1.Game.Systems;
using Model = Study1.ContentFramework.Models.Model;

namespace Study1.Game;

public class Game : Microsoft.Xna.Framework.Game
{
    private const int CharacterRowCount = 25;
    private const int CharacterColCount = 40;

    private float _cameraSpeed;
    private Matrix _cameraView;
    private Matrix _cameraProjection;
    
    private Grid? _grid;

    private World _world;
    private QueryDescription _stateQuery;
    private QueryDescription _animationQuery;
    private QueryDescription _drawQuery;

    private Model? _characterModel;
    private AnimationSet _animationSet;
    private SkinnedVertexColoredEffect? _skinnedEffect;

    private bool _isHeadDown;
    KeyboardState _prevKeyboardState;

    public Game()
    {
        _ = new GraphicsDeviceManager(this)
        {
            PreferredBackBufferWidth = GraphicsAdapter.DefaultAdapter.CurrentDisplayMode.Width,
            PreferredBackBufferHeight = GraphicsAdapter.DefaultAdapter.CurrentDisplayMode.Height,
            SynchronizeWithVerticalRetrace = false,  // Disable vsync because it can force FPS to be limited on some systems.
            IsFullScreen = false,
        };
        IsFixedTimeStep = false;
        IsMouseVisible = true;
        Content.RootDirectory = "Content";

        _cameraSpeed = 10f;
        var cameraTarget = new Vector3(0, 1f, 0);
        var cameraPosition = new Vector3(0, 20, -40);
        _cameraView = Matrix.CreateLookAt(cameraPosition, cameraTarget, Vector3.Up);

        var ecsSchedulerConfig = new JobScheduler.Config
        {
            ThreadCount = Environment.ProcessorCount,
            ThreadPrefixName = "ECS",
        };
        _world = World.Create();
        World.SharedJobScheduler = new(ecsSchedulerConfig);
        AnimationSystem.Initialize(ecsSchedulerConfig.ThreadCount);
        _stateQuery = new QueryDescription().WithAll<CharacterState, ActionTimer>();
        _animationQuery = new QueryDescription().WithAll<CharacterState, AnimationState, BoneTransforms>();
        _drawQuery = new QueryDescription().WithAll<Position, BoneTransforms>();
    }

    protected override void Initialize()
    {
        base.Initialize();
        _prevKeyboardState = Keyboard.GetState();
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        _world.Dispose();
        World.SharedJobScheduler?.Dispose();
    }

    protected override void LoadContent()
    {
        ReaderRegistry.Initialize();

        _cameraProjection = Matrix.CreatePerspectiveFieldOfView(
            MathHelper.ToRadians(45),
            GraphicsDevice.Viewport.AspectRatio,
            0.1f,
            100f
        );

        _grid = new Grid(GraphicsDevice, 50);

        _characterModel = Content.Load<Model>("Models/man");
        var rowSpacing = 1.5f;
        var colSpacing = 1.0f;
        for (int rowIndex = 0; rowIndex < CharacterRowCount; ++rowIndex)
        {
            for (int colIndex = 0; colIndex < CharacterColCount; ++colIndex)
            {
                var transform = Matrix.CreateWorld(
                    new Vector3(
                        -(float)(CharacterColCount - 1) * colSpacing / 2 + colIndex * colSpacing, 
                        0, 
                        -(float)(CharacterRowCount - 1) * rowSpacing / 2 + rowIndex * rowSpacing
                    ),
                    Vector3.Backward,
                    Vector3.Up
                );
                // Seeded by character, so the crowd waves the same way every run, whichever threads update it.
                // The first wave falls anywhere in an average interval, so waves are spread out from the start.
                var random = new XorShiftRandom(seed: rowIndex * CharacterColCount + colIndex);
                var firstWave = random.NextSingle() * (StateSystem.MinWaveInterval + StateSystem.MaxWaveInterval) / 2;
                _world.Create(
                    new Position(transform),
                    new CharacterState(rowIndex, colIndex, false, false, false),
                    new ActionTimer { Random = random, NextWaveSeconds = firstWave },
                    new AnimationState(),
                    new BoneTransforms(new Matrix[_characterModel.Bones.Length])
                );
            }
        }

        _animationSet = Content.Load<AnimationSet>("Models/man_anims");

        _skinnedEffect = new SkinnedVertexColoredEffect(Content, "Effects/SkinnedVertexColoredEffect")
        {
            DiffuseColor = new Vector4(1f),
            AmbientColor = new Vector3(0.2f),
            SpecularPower = 16,
            DirLight0Direction = new Vector3(-1, -1, 1),
            DirLight0DiffuseColor = new Vector3(0.43f, 0.4f, 0.4f),
            DirLight0SpecularColor = new Vector3(0)
        };
    }

    protected override void Update(GameTime gameTime)
    {
        var keyboardState = Keyboard.GetState();
        if (keyboardState.IsKeyDown(Keys.Escape))
            Exit();

        // Control camera position.
        var cameraVelocity = Vector3.Zero;
        if (keyboardState.IsKeyDown(Keys.W))
        {
            cameraVelocity += Vector3.UnitZ;
        }
        if (keyboardState.IsKeyDown(Keys.S))
        {
            cameraVelocity -= Vector3.UnitZ;
        }
        if (keyboardState.IsKeyDown(Keys.A))
        {
            cameraVelocity += Vector3.UnitX;
        }
        if (keyboardState.IsKeyDown(Keys.D))
        {
            cameraVelocity -= Vector3.UnitX;
        }
        if (cameraVelocity != Vector3.Zero)
        {
            cameraVelocity.Normalize();
            cameraVelocity *= _cameraSpeed * (float)gameTime.ElapsedGameTime.TotalSeconds;
        }

        if (keyboardState.IsKeyDown(Keys.R) && !_prevKeyboardState.IsKeyDown(Keys.R))
        {
            _isHeadDown = !_isHeadDown;
        }

        // Apply physics.
        _cameraView.Translation += cameraVelocity;

        _prevKeyboardState = keyboardState;

        // Perform state updates for all characters.
        var stateSystem = new StateSystem
        {
            GameTime = gameTime,
            IsHeadDown = _isHeadDown
        };
        _world.InlineParallelQuery<StateSystem, CharacterState, ActionTimer>(in _stateQuery, ref stateSystem);

        base.Update(gameTime);
    }

    protected override void Draw(GameTime gameTime)
    {
        GraphicsDevice.Clear(Color.SlateGray);
        GraphicsDevice.BlendState = BlendState.Opaque;
        GraphicsDevice.DepthStencilState = DepthStencilState.Default;

        _grid?.Draw(_cameraView, _cameraProjection);
        DrawCharacters(gameTime);

        base.Draw(gameTime);
    }

    private void DrawCharacters(GameTime gameTime)
    {
        if (_characterModel == null || _skinnedEffect == null)
        {
            return;
        }

        var animationSystem = new AnimationSystem
        {
            GameTime = gameTime,
            CharacterModel = _characterModel,
            AnimationSet = _animationSet,
        };
        _world.InlineParallelQuery<AnimationSystem, CharacterState, AnimationState, BoneTransforms>(in _animationQuery, ref animationSystem);

        var drawSystem = new DrawSystem
        {
            GraphicsDevice = GraphicsDevice,
            CameraViewProjection = _cameraView * _cameraProjection,
            CharacterModel = _characterModel,
            Effect = _skinnedEffect,
        };
        _world.InlineQuery<DrawSystem, Position, BoneTransforms>(in _drawQuery, ref drawSystem);
    }
}
