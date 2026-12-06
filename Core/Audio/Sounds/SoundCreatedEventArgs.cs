namespace Cerulion.Audio.Sounds
{
    using Cerulion.Resources.Definitions.SoundInfo;
    using Cerulion.World.Sound;

    public struct SoundCreatedEventArgs
    {
        public ISoundSource? SoundSource;
        public SoundParams SoundParams;
        public SoundInfo? SoundInfo;
    }
}
