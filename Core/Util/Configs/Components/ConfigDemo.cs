using Cerulion.Util.Configs.Impl;
using Cerulion.Util.Configs.Values;

namespace Cerulion.Util.Configs.Components;

public class ConfigDemo: ConfigElement<ConfigDemo>
{
    [ConfigInfo("Playback tick multiplier rounded to the nearest tick. (0.5 = half speed, 2 = double speed)", save: true)]
    public readonly ConfigValue<double> PlaybackSpeed = new(1);
}
