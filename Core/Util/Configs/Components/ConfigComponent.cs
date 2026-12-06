using Cerulion.Util.Configs.Values;

namespace Cerulion.Util.Configs.Components;

public record ConfigComponent(string Path, ConfigInfoAttribute Attribute, IConfigValue Value);
