namespace Cerulion.Layer.Options.Sections
{
    using Cerulion.Audio.Sounds;
    using Cerulion.Graphics;
    using Cerulion.Util;
    using Cerulion.Util.Configs;
    using Cerulion.Util.Configs.Options;
    using Cerulion.Window;

    public class CompatibilitySection : ListedConfigSection
    {
        private const string HeaderText = "Items displayed in orange have been set automatically";

        public CompatibilitySection(IConfig config, OptionSectionType optionType, PathsManager pathsManager, SoundManager soundManager, IInputManager inputManager)
            : base(config, optionType, pathsManager, soundManager, inputManager)
        {
        }

        protected override string GetExtendedHeaderText(out Color desiredColor)
        {
            desiredColor = Color.Orange;
            return HeaderText;
        }
    }
}
