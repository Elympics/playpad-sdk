#if ELYMPICS_UNITY_PIPELINE
#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Elympics.Editor.UnityCli;
using ElympicsPlayPad.Editor.Build;
using ElympicsPlayPad.Editor.UnityCli;
using NUnit.Framework;

namespace ElympicsPlayPad.Editor.Tests
{
    /// <summary>Runs on temporary template folders; doesn't set template custom values, which would change the host project's ProjectSettings.</summary>
    [Category("UnityCli")]
    public class TestPlayPadTemplateCliCommands
    {
        private string _directory = null!;

        private static readonly string InstalledIndex = $"templates/{PlayPadWebGLTemplateInstaller.TemplateName}/index.html";

        private string Installed => Path.Combine(_directory, InstalledIndex);

        [SetUp]
        public void CreateTemplates()
        {
            _directory = Path.Combine(Path.GetTempPath(), "PlayPadTemplateCli_" + Guid.NewGuid().ToString("N"));
            Write("source/index.html", "shipped");
            PlayPadWebGLTemplateInstaller.SourcePathOverride = Path.Combine(_directory, "source");
            PlayPadWebGLTemplateInstaller.TemplatesRootOverride = Path.Combine(_directory, "templates");
        }

        [TearDown]
        public void DeleteTemplates()
        {
            PlayPadWebGLTemplateInstaller.SourcePathOverride = null;
            PlayPadWebGLTemplateInstaller.TemplatesRootOverride = null;
            Directory.Delete(_directory, true);
        }

        [Test]
        public void GetTemplateStatusReportsAMissingTemplate()
        {
            var result = PlayPadTemplateCliCommands.GetTemplateStatus();
            Assert.That(Get(result, "action"), Is.EqualTo("install"));
            Assert.That(Get(result, "installed"), Is.False);
        }

        [Test]
        public void InstallTemplateInstallsAMissingTemplate()
        {
            var result = PlayPadTemplateCliCommands.InstallTemplate();
            Assert.That(Get(result, "status"), Is.EqualTo("installed"));
            Assert.That(File.ReadAllText(Installed), Is.EqualTo("shipped"));
            Assert.That(Get(PlayPadTemplateCliCommands.GetTemplateStatus(), "action"), Is.EqualTo("up_to_date"));
        }

        [Test]
        public void InstallTemplateLeavesAnUpToDateTemplate()
        {
            _ = PlayPadTemplateCliCommands.InstallTemplate();
            Assert.That(Get(PlayPadTemplateCliCommands.InstallTemplate(), "status"), Is.EqualTo("up_to_date"));
        }

        [Test]
        public void InstallTemplateRefusesACustomizedTemplate()
        {
            _ = PlayPadTemplateCliCommands.InstallTemplate();
            Write(InstalledIndex, "edited");

            PlayPadCliAssert.HasCodeAndFix(Assert.Catch(() => PlayPadTemplateCliCommands.InstallTemplate()), PlayPadTemplateCliCommands.TemplateCustomized);
            Assert.That(File.ReadAllText(Installed), Is.EqualTo("edited"));
        }

        [Test]
        public void ForcedInstallReplacesACustomizedTemplate()
        {
            _ = PlayPadTemplateCliCommands.InstallTemplate();
            Write(InstalledIndex, "edited");

            Assert.That(Get(PlayPadTemplateCliCommands.InstallTemplate(force: true), "previousAction"), Is.EqualTo("keep_customized"));
            Assert.That(File.ReadAllText(Installed), Is.EqualTo("shipped"));
        }

        [Test]
        public void InstallTemplateWithForceAndDryRunListsChangesWithoutMakingThem()
        {
            Write("source/lines.txt", "a\nb");
            _ = PlayPadTemplateCliCommands.InstallTemplate();
            var template = $"templates/{PlayPadWebGLTemplateInstaller.TemplateName}/";
            Write(template + "index.html", "edited");
            Write(template + "lines.txt", "a\r\nb");
            Write(template + "mine.txt", "mine");
            Write(template + "extra/file.txt", "mine");

            var result = PlayPadTemplateCliCommands.InstallTemplate(force: true, dryRun: true);

            Assert.That(Get(result, "status"), Is.EqualTo("dry_run"));
            Assert.That(Get(result, "previousAction"), Is.EqualTo("keep_customized"));
            Assert.That(Get(result, "deleted"), Is.EquivalentTo(new[] { "mine.txt", "extra/" }));
            Assert.That(Get(result, "overwritten"), Is.EqualTo(new[] { "index.html" }), "A line-ending change alone isn't an overwrite.");
            Assert.That(File.ReadAllText(Installed), Is.EqualTo("edited"));
            Assert.That(File.Exists(Path.Combine(_directory, template + "mine.txt")), Is.True);
            Assert.That(File.Exists(Path.Combine(_directory, template + "extra/file.txt")), Is.True);
            Assert.That(File.ReadAllText(Path.Combine(_directory, template + "lines.txt")), Is.EqualTo("a\r\nb"));
        }

        [Test]
        public void InstallTemplateWithDryRunStillRefusesACustomizedTemplate()
        {
            _ = PlayPadTemplateCliCommands.InstallTemplate();
            Write(InstalledIndex, "edited");

            PlayPadCliAssert.HasCodeAndFix(Assert.Catch(() => PlayPadTemplateCliCommands.InstallTemplate(dryRun: true)), PlayPadTemplateCliCommands.TemplateCustomized);
        }

        [Test]
        public void InstallTemplateRefusesAnUnrecognisedNonEmptyFolder()
        {
            var other = $"templates/{PlayPadWebGLTemplateInstaller.TemplateName}/other.txt";
            Write(other, "mine");

            PlayPadCliAssert.HasCodeAndFix(Assert.Catch(() => PlayPadTemplateCliCommands.InstallTemplate()), PlayPadTemplateCliCommands.TemplateUnrecognized);
            Assert.That(File.Exists(Installed), Is.False);
            Assert.That(File.ReadAllText(Path.Combine(_directory, other)), Is.EqualTo("mine"));
        }

        [Test]
        public void ForcedInstallReplacesAnUnrecognisedNonEmptyFolder()
        {
            Write($"templates/{PlayPadWebGLTemplateInstaller.TemplateName}/other.txt", "mine");

            Assert.That(Get(PlayPadTemplateCliCommands.InstallTemplate(force: true), "status"), Is.EqualTo("installed"));
            Assert.That(File.ReadAllText(Installed), Is.EqualTo("shipped"));
        }

        [TestCase(" ", "", "")]
        [TestCase("", "\t", "")]
        [TestCase("", "", "  ")]
        public void SetTemplateValuesRejectsBlankArguments(string environment, string region, string queue) =>
            PlayPadCliAssert.HasCodeAndFix(Assert.Catch(() => PlayPadTemplateCliCommands.SetTemplateValues(environment, region, queue)), ElympicsCliErrors.InvalidArgument);

        [TestCase("a\"b")]
        [TestCase("a\\b")]
        [TestCase("a<b")]
        [TestCase("a>b")]
        [TestCase("a\nb")]
        public void SetTemplateValuesRejectsCharactersTheTemplateCantEmbed(string region) =>
            PlayPadCliAssert.HasCodeAndFix(Assert.Catch(() => PlayPadTemplateCliCommands.SetTemplateValues(region: region)), ElympicsCliErrors.InvalidArgument);

        [Test]
        public void SetTemplateValuesNeedsAValue() =>
            PlayPadCliAssert.HasCodeAndFix(Assert.Catch(() => PlayPadTemplateCliCommands.SetTemplateValues()), ElympicsCliErrors.InvalidArgument);

        [Test]
        public void GetTemplateValuesReportsEveryValue()
        {
            var result = PlayPadTemplateCliCommands.GetTemplateValues();

            Assert.That(Get(result, "status"), Is.EqualTo("ok"));
            Assert.That(((Dictionary<string, string?>)Get(result, "values")!).Keys, Is.EquivalentTo(PlayPadPreProcessBuild.TemplateValues.Select(value => value.Key)));
        }

        private static object? Get(object result, string property) => result.GetType().GetProperty(property)!.GetValue(result);

        private void Write(string relativePath, string content)
        {
            var path = Path.Combine(_directory, relativePath);
            _ = Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, Encoding.UTF8.GetBytes(content));
        }
    }
}
#endif
