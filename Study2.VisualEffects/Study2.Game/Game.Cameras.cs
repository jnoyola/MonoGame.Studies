using Microsoft.Xna.Framework;

namespace Study2.Game;

/// <summary>The scene's cameras, cycled with C.</summary>
public partial class Game
{
    private enum CameraMode
    {
        /// <summary>The gameplay camera: the whole scene from above and behind.</summary>
        Overview,
        /// <summary>Beside the fireball as it flies; after impact it frames the explosion.</summary>
        Fireball,
        /// <summary>Fixed beside the fireball's target: the trail flies into frame and the explosion plays out.</summary>
        Impact,
        /// <summary>Close-up of the campfire.</summary>
        Campfire,
    }

    private const int CameraModeCount = 4;

    private CameraMode _cameraMode = CameraMode.Overview;

    private void NextCamera() => _cameraMode = (CameraMode)(((int)_cameraMode + 1) % CameraModeCount);

    /// <summary>Places the camera for the current mode; the fireball camera follows its head every frame.</summary>
    private void UpdateCamera()
    {
        Vector3 target;
        switch (_cameraMode)
        {
            case CameraMode.Fireball:
            {
                // Before the first launch, wait at the start of the lane, aimed down it.
                var launched = _fireball.Target != _fireball.Start;
                var p = launched ? _fireball.HeadPosition : FireballStart;
                var dir = Vector3.Normalize(FireballTarget - FireballStart);
                var side = Vector3.Normalize(Vector3.Cross(dir, Vector3.Up));
                _cameraPosition = p + side * 8f + Vector3.Up * 1.5f;
                target = _fireball.InFlight || !launched ? p - dir * 1.5f : p + dir * 1.0f + Vector3.Up * 1.0f;
                break;
            }
            case CameraMode.Impact:
            {
                var lane = Vector3.Normalize(FireballTarget - FireballStart);
                var laneSide = Vector3.Normalize(Vector3.Cross(lane, Vector3.Up));
                target = FireballTarget - lane * 1.0f + Vector3.Up * 2.0f;
                _cameraPosition = target + laneSide * 10f + Vector3.Up * 0.5f;
                break;
            }
            case CameraMode.Campfire:
                _cameraPosition = CampfirePosition + new Vector3(0f, 2.2f, 0f) + Vector3.Normalize(new Vector3(8, 0, -32)) * 5f;
                target = CampfirePosition + new Vector3(0f, 1.3f, 0f);
                break;
            default:
                _cameraPosition = OverviewPosition;
                target = OverviewTarget;
                break;
        }
        _cameraView = Matrix.CreateLookAt(_cameraPosition, target, Vector3.Up);
    }
}
