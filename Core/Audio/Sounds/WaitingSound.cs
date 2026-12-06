using Cerulion.Geometry.Vectors;
using Cerulion.Resources.Definitions.SoundInfo;
using Cerulion.World.Sound;

namespace Cerulion.Audio.Sounds;

public struct WaitingSound(ISoundSource source, Vec3D? position, Vec3D? velocity, SoundInfo soundInfo, int priority, float offsetSeconds, int gameTick, SoundParams soundParams)
{
    public ISoundSource SoundSource = source;
    public Vec3D? Position = position;
    public Vec3D? Velocity = velocity;
    public SoundInfo SoundInfo = soundInfo;
    public int Priority = priority;
    public SoundParams SoundParams = soundParams;
    public float OffsetSeconds = offsetSeconds;
    public int GameTick = gameTick;
    public double DistanceSquared;
}
