using System;
using System.IO;
using Elympics;
using ElympicsPlayPad.ExternalCommunicators.WebCommunication.Js;
using ElympicsPlayPad.Replay;
using ElympicsPlayPad.Utility;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace ElympicsPlayPad.Editor.Build
{
    public class PostBuild : IPostprocessBuildWithReport
    {
        public int callbackOrder => PostProcessOrders.PlayPadPostProcessOrder;

        private const string MetaDataFile = ".elympicsmeta.json";
        private const string BuildFolder = "Build";

        /// <summary>The replay control protocol versions the game speaks: the host page reads them to know it can drive a replay.</summary>
        internal static readonly int[] ReplayControlProtocols = { ReplayReportWriter.ProtocolVersion };

        internal static string CreateMetaJson(string sdkVersion, string gameVersion) =>
            JsonUtility.ToJson(new PlayPadMeta
            {
                sdkVersion = sdkVersion,
                protocolVersion = PlayPadMessagingSystem.ProtocolVersion,
                gameVersion = gameVersion,
                replayControlProtocols = ReplayControlProtocols,
            });

        public void OnPostprocessBuild(BuildReport report)
        {
            if (report.summary.platform != BuildTarget.WebGL)
                return;

            Console.WriteLine("Creating PlayPad metadata.");

            var config = ElympicsConfig.LoadCurrentElympicsGameConfig() ?? throw new ElympicsException("Elympics config not found");
            ;
            try
            {
                var version = PlayPadSdkVersionRetriever.GetVersionStringFromAssembly();

                var content = CreateMetaJson(version, config.GameVersion);

                var dir = new DirectoryInfo(report.summary.outputPath);

                var fileName = string.Concat(dir.Name, MetaDataFile);
                var path = Path.Combine(dir.FullName, BuildFolder, fileName);
                using var outputFile = new StreamWriter(path, false);
                outputFile.WriteLine(content);
            }
            catch (Exception e)
            {
                Console.WriteLine(e.Message);
            }

        }
    }
}
