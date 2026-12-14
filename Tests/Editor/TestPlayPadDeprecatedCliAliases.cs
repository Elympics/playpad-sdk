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
        public void EveryPlayPadCommandKeepsItsGlobalAlias()
        {
            var commands = CommandRegistry.DiscoverCommands().ToArray();
            var playPadCommands = commands.Where(command => command.Group == PlayPadCliNames.Group).Select(command => command.Name).ToArray();
            var aliases = commands.Where(command => command.Group == CommandInfo.GlobalGroup).Select(command => command.Name).ToHashSet();

            Assert.That(playPadCommands, Is.EquivalentTo(new[] { "get_template_status", "install_template", "get_template_values", "set_template_values" }));
            Assert.That(playPadCommands.Where(name => !aliases.Contains(PlayPadCliNames.Group + "_" + name)), Is.Empty);
        }
    }
}
#endif
