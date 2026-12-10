namespace Cerulion.World.Entities.Definition;

public enum EntityType
{
    Entity,
    BulletPuff,
    Blood,
    AmbientSound,
    MusicChanger,
    MapSpot,
    TeleporDest,

    /// <summary>A node of a camera path.</summary>
    InterpolationPoint,

    /// <summary>An actor that flies a camera path and can be looked through.</summary>
    MovingCamera
}
