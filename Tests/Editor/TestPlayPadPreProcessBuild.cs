#nullable enable

using ElympicsPlayPad.Editor.Build;
using NUnit.Framework;
using UnityEditor.Build;

namespace ElympicsPlayPad.Editor.Tests
{
    public class TestPlayPadPreProcessBuild
    {
        [TestCase("eu", "us", ExpectedResult = "eu", TestName = "Environment variable wins")]
        [TestCase("", " us ", ExpectedResult = "us", TestName = "Custom value is used without the variable")]
        [TestCase("  ", "us", ExpectedResult = "us", TestName = "Blank variable is ignored")]
        public string RequireRegion(string fromEnvironment, string fromCustomValue) =>
            PlayPadPreProcessBuild.RequireRegion(fromEnvironment, fromCustomValue);

        [TestCase(null, null)]
        [TestCase("", " ")]
        public void RequireRegionFailsTheBuildWithoutARegion(string? fromEnvironment, string? fromCustomValue)
        {
            var exception = Assert.Throws<BuildFailedException>(() => PlayPadPreProcessBuild.RequireRegion(fromEnvironment, fromCustomValue));
            Assert.That(exception.Message, Does.Contain(PlayPadPreProcessBuild.SetTemplateValuesCommand + " --region").And.Contain(PlayPadPreProcessBuild.Region.Variable));
        }

        [TestCase("https://example.com/a?b=c&d=e", ExpectedResult = true)]
        [TestCase("", ExpectedResult = true)]
        [TestCase("a\"b", ExpectedResult = false)]
        [TestCase("a\\b", ExpectedResult = false)]
        [TestCase("</script>", ExpectedResult = false)]
        [TestCase("a\nb", ExpectedResult = false)]
        public bool IsSafeTemplateValue(string value) => PlayPadPreProcessBuild.IsSafeTemplateValue(value);

        [TestCase("staging")]
        [TestCase("production")]
        [TestCase("prod", TestName = "The old default means production anyway")]
        [TestCase(" PROD ")]
        [TestCase("Production")]
        public void GetLobbyEnvironmentWarningAcceptsProductionAndExactStaging(string environment) =>
            Assert.That(PlayPadPreProcessBuild.GetLobbyEnvironmentWarning(environment), Is.Null);

        [TestCase("STG", TestName = "The games-build-pipeline default plays on production")]
        [TestCase("stg")]
        [TestCase("Staging")]
        [TestCase(" staging ")]
        [TestCase("dev")]
        public void GetLobbyEnvironmentWarningNamesAValueThePageIgnores(string environment) =>
            Assert.That(PlayPadPreProcessBuild.GetLobbyEnvironmentWarning(environment), Does.Contain($"\"{environment}\"").And.Contain(PlayPadPreProcessBuild.LobbyEnvironment.Variable));

        [TestCase("Staging", ExpectedResult = "staging")]
        [TestCase(" STAGING ", ExpectedResult = "staging")]
        [TestCase("Production", ExpectedResult = "production")]
        [TestCase(" production", ExpectedResult = "production")]
        [TestCase("prod", ExpectedResult = "prod", TestName = "The default keeps following the page's Environment menu")]
        [TestCase("STG", ExpectedResult = "STG", TestName = "The games-build-pipeline default is written unchanged")]
        public string NormalizeLobbyEnvironment(string environment) => PlayPadPreProcessBuild.NormalizeLobbyEnvironment(environment);
    }
}
