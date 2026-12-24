using Microsoft.Xna.Framework;
using Study2.Game.Spells;

namespace Study2.Game;

/// <summary>The scene's cameras, cycled with C.</summary>
public partial class Game
{
    private enum CameraMode
    {
        /// <summary>The gameplay camera: the whole scene from above and behind.</summary>
        Overview,
        /// <summary>Beside the toon fireball as it flies; after impact it frames the explosion.</summary>
        ToonFireball,
        /// <summary>Fixed beside the toon fireball's target: the trail flies into frame and the explosion plays out.</summary>
        ToonImpact,
        /// <summary>Close-up of the toon campfire.</summary>
        ToonCampfire,
        /// <summary>The same three views of the incandescent fireball and campfire.</summary>
        PyroFireball,
        PyroImpact,
        PyroCampfire,
        /// <summary>The water geyser, framed whole from the front-right.</summary>
        Geyser,
        /// <summary>Arcane Blink, framed head-on so the departure and arrival read left to right.</summary>
        Blink,
        /// <summary>Earth Slam, framed whole from the front and a little above, so the crack reads.</summary>
        EarthSlam,
        /// <summary>Frost Nova, framed whole from the same high angle.</summary>
        FrostNova,
        /// <summary>Magic Missile from behind and beside the caster, framing the whole flight.</summary>
        MagicMissile,
        /// <summary>Chain Lightning from the same angle, framing the whole chain.</summary>
        ChainLightning,
    }

    private const int CameraModeCount = 13;

    private CameraMode _cameraMode = CameraMode.Overview;

    /// <summary>The current camera, in the order C cycles through them; 0 is the overview.</summary>
    public int CameraIndex => (int)_cameraMode;

    private void NextCamera() => _cameraMode = (CameraMode)(((int)_cameraMode + 1) % CameraModeCount);

    /// <summary>
    /// Places the camera for the current mode (the chase cameras follow their fireball every frame), and
    /// tells the particles where it is.
    /// </summary>
    private void UpdateCamera()
    {
        PlaceCamera();
        _particleStore.ViewPosition = _cameraPosition;
    }

    private void PlaceCamera()
    {
        Vector3 target;
        if (CrowdShown)
        {
            // The crowd has one view, framing it whole (Game.Effects.cs).
            _cameraPosition = _crowdCameraPosition;
            _cameraView = Matrix.CreateLookAt(_cameraPosition, _crowdCameraTarget, Vector3.Up);
            return;
        }
        switch (_cameraMode)
        {
            case CameraMode.ToonFireball:
                ChaseCamera(ShowcaseFireball(ShowcaseEffect.ToonFireball), ToonFireballStart, ToonFireballTarget, out target);
                break;
            case CameraMode.PyroFireball:
                ChaseCamera(ShowcaseFireball(ShowcaseEffect.PyroFireball), PyroFireballStart, PyroFireballTarget, out target);
                break;
            case CameraMode.ToonImpact:
                ImpactCamera(ToonFireballStart, ToonFireballTarget, out target);
                break;
            case CameraMode.PyroImpact:
                ImpactCamera(PyroFireballStart, PyroFireballTarget, out target);
                break;
            case CameraMode.ToonCampfire:
                CampfireCamera(ToonCampfirePosition, out target);
                break;
            case CameraMode.PyroCampfire:
                CampfireCamera(PyroCampfirePosition, out target);
                break;
            case CameraMode.Geyser:
                target = GeyserPosition + new Vector3(0f, 3.6f, 0f);
                // From the front-right, so the blink in front of it stays out of the shot.
                _cameraPosition = target + Vector3.Normalize(new Vector3(-1f, 0.1f, -1f)) * 12.5f;
                break;
            case CameraMode.Blink:
                target = BlinkPosition + new Vector3(1f, 1.1f, 0f);   // between the departure (+2 u) and the arrival
                _cameraPosition = target + Vector3.Normalize(new Vector3(0f, 0.15f, -1f)) * 5.5f;
                break;
            case CameraMode.EarthSlam:
                target = EarthSlamPosition + new Vector3(0f, 1.0f, 0f);
                _cameraPosition = target + Vector3.Normalize(new Vector3(0f, 7f, -8f)) * 11f;
                break;
            case CameraMode.FrostNova:
                target = FrostNovaPosition + new Vector3(0f, 0.8f, 0f);
                _cameraPosition = target + Vector3.Normalize(new Vector3(0f, 7f, -8f)) * 11f;
                break;
            case CameraMode.MagicMissile:
                MissileCamera(MagicMissileStart, MagicMissileTarget, out target);
                break;
            case CameraMode.ChainLightning:
                // Centred on the whole chain, caster and targets.
                target = (ChainLightningStart + ChainLightningTargets[0] + ChainLightningTargets[1] + ChainLightningTargets[2]) / 4f + new Vector3(0f, 0.8f, 0f);
                _cameraPosition = target + Vector3.Normalize(new Vector3(0.6f, 0.45f, -1f)) * 15f;
                break;
            default:
                _cameraPosition = OverviewPosition;
                target = OverviewTarget;
                break;
        }
        _cameraView = Matrix.CreateLookAt(_cameraPosition, target, Vector3.Up);
    }

    /// <summary>Beside the fireball in flight, on the camera's side of its lane; after impact it frames the explosion.</summary>
    private void ChaseCamera(ProjectileEffect? fireball, Vector3 start, Vector3 end, out Vector3 target)
    {
        // Before the first launch (or while it isn't playing), wait at the start of the lane, aimed down it.
        var launched = fireball is not null && fireball.Target != fireball.Start;
        var p = launched ? fireball!.HeadPosition : start;
        var dir = Vector3.Normalize(end - start);
        _cameraPosition = p + LaneSide(dir) * 8f + Vector3.Up * 1.5f;
        target = !launched || fireball!.InFlight ? p - dir * 1.5f : p + dir * 1.0f + Vector3.Up * 1.0f;
    }

    /// <summary>Fixed beside the target, so the trail flies into frame and the explosion plays against a still background.</summary>
    private void ImpactCamera(Vector3 start, Vector3 end, out Vector3 target)
    {
        var lane = Vector3.Normalize(end - start);
        target = end - lane * 1.0f + Vector3.Up * 2.0f;
        _cameraPosition = target + LaneSide(lane) * 10f + Vector3.Up * 0.5f;
    }

    /// <summary>Behind and beside the caster, framing the whole flight.</summary>
    private void MissileCamera(Vector3 start, Vector3 end, out Vector3 target)
    {
        target = 0.5f * (start + end) + new Vector3(0f, 0.8f, 0f);
        _cameraPosition = target + Vector3.Normalize(new Vector3(0.6f, 0.45f, -1f)) * 14f;
    }

    private void CampfireCamera(Vector3 campfire, out Vector3 target)
    {
        // Far enough back to frame the whole fire: logs, flames and the smoke column above them.
        _cameraPosition = campfire + new Vector3(0f, 2.4f, 0f) + Vector3.Normalize(new Vector3(8, 0, -32)) * 8f;
        target = campfire + new Vector3(0f, 2.2f, 0f);
    }

    /// <summary>The side of a lane that faces the overview camera (toward -Z), so close-ups match the overview's view.</summary>
    private static Vector3 LaneSide(Vector3 lane)
    {
        var side = Vector3.Normalize(Vector3.Cross(lane, Vector3.Up));
        return side.Z > 0f ? -side : side;
    }
}
