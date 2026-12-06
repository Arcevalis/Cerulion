using Cerulion.Audio;
using Cerulion.Geometry.Vectors;
using Cerulion.Resources.Definitions.SoundInfo;
using Cerulion.World.Entities;

namespace Cerulion.World.Sound;

public interface ISoundSource
{
    void SoundCreated(SoundInfo soundInfo, IAudioSource? audioSource, SoundChannel channel);
    bool TryClearSound(string sound, SoundChannel channel, out IAudioSource? clearedSound);
    bool HasSound(string sound, SoundChannel channel);
    void ClearSound(IAudioSource audioSource, SoundChannel channel);
    double GetDistanceSquaredFrom(Entity listenerEntity);
    Vec3D? GetSoundPosition(Entity listenerEntity);
    Vec3D? GetSoundVelocity();
    bool CanMakeSound();
    float GetSoundRadius();
}
