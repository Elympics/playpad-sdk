#if ELYMPICS_UNITY_PIPELINE
#nullable enable

using System.Linq;
using NUnit.Framework;
using Unity.Pipeline.Commands;

namespace ElympicsPlayPad.Editor.Tests
{
    [Category("UnityCli")]
    public class TestPlayPadDeprecatedCliAliases
    {
        [Test]
        public void RegisterGlobalAliasForEveryPlayPadCommand()
        {
            var commands = CommandRegistry.DiscoverCommands().ToArray();
            var playPadCommands = commands.Where(command => command.Group == PlayPadCliNames.Group).Select(command => command.Name).ToArray();
            var aliases = commands.Where(command => command.Group == CommandInfo.GlobalGroup).Select(command => command.Name).ToHashSet();
            var legacyNames = new[] { "playpad_get_template_status", "playpad_install_template", "playpad_get_template_values", "playpad_set_template_values" };

            Assert.That(legacyNames.Where(name => !aliases.Contains(name)), Is.Empty);
            Assert.That(playPadCommands.Where(name => !aliases.Contains(PlayPadCliNames.Group + "_" + name)), Is.Empty);
        }
    }
}
#endif
