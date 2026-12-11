using System;
using System.IO;
using System.Linq;
using System.Reflection;
using BlueMapMigration.Probe;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;

namespace BlueMapMigration.Editor
{
    // The macOS game: the same scene, settings and embedded identity as the Windows build,
    // built as one universal app (Apple Silicon + Intel, Mono, Metal). It runs no probes.
    // Called only by tools/build_unity_mac.py inside a disposable copy of the project.
    public static class MacBuild
    {
        public const string Target = "StandaloneOSX";
        public const string BundleIdentifier = "nl.bluemap.quest";
        public const string AppName = "BlueMapQuest.app";
        private const string ScenePath = "Assets/BlueMapProbe/Scenes/Phase2Probe.unity";

        [Serializable]
        private sealed class Report
        {
            public string target = Target;
            public string editorVersion = Application.unityVersion;
            public string editorRevision = Phase2Build.EditorRevision;
            public string buildResult;
            public int totalErrors;
            public int totalWarnings;
            public long totalBytes;
            public double durationSeconds;
            public string scriptingBackend = "Mono";
            public string graphicsApi = "Metal";
            public string architecture;
            public string bundleIdentifier = BundleIdentifier;
            public string[] shaderMessages;
            public BuildIdentity identity;
        }

        public static void BuildMacUniversal()
        {
            string output = Phase2Build.Argument("--mac-build-output");
            if (string.IsNullOrWhiteSpace(output) || !Path.IsPathRooted(output))
                throw new BuildFailedException("An absolute --mac-build-output directory is required.");
            output = Path.GetFullPath(output);
            string reportPath = Path.Combine(Directory.GetParent(output).FullName, "build-report.json");
            Report report = new Report { buildResult = "Failed", totalErrors = 1 };
            try
            {
                if (Application.unityVersion != Phase2Build.EditorVersion)
                    throw new BuildFailedException("Use pinned Unity " + Phase2Build.EditorVersion + ".");
                string identityPath = Phase2Build.Argument("--mac-build-identity");
                if (string.IsNullOrWhiteSpace(identityPath) || !Path.IsPathFullyQualified(identityPath) || !File.Exists(identityPath))
                    throw new BuildFailedException("An existing absolute --mac-build-identity JSON path is required.");
                report.identity = BuildIdentity.Parse(File.ReadAllText(identityPath));
                if (report.identity.target != Target)
                    throw new BuildFailedException("The identity must name " + Target + ".");
                if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.StandaloneOSX)
                    throw new BuildFailedException("Start Editor with -buildTarget OSXUniversal.");
                if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Standalone, BuildTarget.StandaloneOSX))
                    throw new BuildFailedException("Mac Build Support (Mono) is missing.");
                if (Directory.Exists(output) && Directory.GetFileSystemEntries(output).Length != 0)
                    throw new BuildFailedException("Build output must be new or empty; existing files are never removed.");
                Directory.CreateDirectory(output);

                // Same player settings as Phase2Build.BuildWindows, with the Mac graphics API and architecture.
                EditorSettings.serializationMode = SerializationMode.ForceText;
                EditorSettings.defaultBehaviorMode = EditorBehaviorMode.Mode2D;
                PlayerSettings.companyName = "BlueMap";
                PlayerSettings.productName = "BlueMapQuest";
                PlayerSettings.bundleVersion = report.identity.previewVersion;
                PlayerSettings.macOS.buildNumber = report.identity.phase.ToString();
                PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Standalone, BundleIdentifier);
                PlayerSettings.SetScriptingBackend(NamedBuildTarget.Standalone, ScriptingImplementation.Mono2x);
                PlayerSettings.SetApiCompatibilityLevel(NamedBuildTarget.Standalone, ApiCompatibilityLevel.NET_Standard);
                PlayerSettings.colorSpace = ColorSpace.Gamma;
                PlayerSettings.runInBackground = true;
                PlayerSettings.resizableWindow = false;
                PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
                PlayerSettings.defaultScreenWidth = 1152;
                PlayerSettings.defaultScreenHeight = 648;
                PlayerSettings.usePlayerLog = true;
                PlayerSettings.allowFullscreenSwitch = false;
                PlayerSettings.useMacAppStoreValidation = false;
                PlayerSettings.SplashScreen.show = false;
                var settings = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset")[0]);
                settings.FindProperty("activeInputHandler").intValue = 2;
                settings.ApplyModifiedPropertiesWithoutUndo();
                PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.StandaloneOSX, false);
                PlayerSettings.SetGraphicsAPIs(BuildTarget.StandaloneOSX, new[] { GraphicsDeviceType.Metal });
                GraphicsSettings.defaultRenderPipeline = null;
                for (int i = 0; i < QualitySettings.names.Length; i++)
                {
                    QualitySettings.SetQualityLevel(i, false);
                    QualitySettings.renderPipeline = null;
                }
                QualitySettings.antiAliasing = 0;
                QualitySettings.vSyncCount = 0;
                QualitySettings.shadows = ShadowQuality.Disable;
                report.architecture = SetUniversalArchitecture();

                Phase2Build.EmbedIdentity(report.identity);
                Phase6Importer.ImportAll(Path.Combine(Directory.GetParent(output).FullName, "import-report.json"));
                if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) == null)
                    throw new BuildFailedException("The committed game scene is missing.");
                EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
                AssetDatabase.SaveAssets();
                var build = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    scenes = new[] { ScenePath },
                    locationPathName = Path.Combine(output, AppName),
                    target = BuildTarget.StandaloneOSX,
                    targetGroup = BuildTargetGroup.Standalone,
                    options = BuildOptions.None
                });
                var summary = build.summary;
                report.buildResult = summary.result.ToString();
                report.totalErrors = (int)summary.totalErrors;
                report.totalWarnings = (int)summary.totalWarnings;
                report.totalBytes = (long)summary.totalSize;
                report.durationSeconds = summary.totalTime.TotalSeconds;
                report.shaderMessages = build.steps.SelectMany(step => step.messages)
                    .Where(message => message.content.IndexOf("shader", StringComparison.OrdinalIgnoreCase) >= 0)
                    .Select(message => message.type + ": " + message.content).Take(200).ToArray();
                File.WriteAllText(reportPath, JsonUtility.ToJson(report, true));
                if (summary.result != BuildResult.Succeeded || summary.totalErrors != 0)
                    throw new BuildFailedException("macOS build failed. See the private build log.");
                Debug.Log("BLUEMAP_MAC_BUILD_OK");
            }
            catch
            {
                Directory.CreateDirectory(Path.GetDirectoryName(reportPath));
                File.WriteAllText(reportPath, JsonUtility.ToJson(report, true));
                throw;
            }
        }

        // UnityEditor.OSXStandalone.UserBuildSettings lives in the Mac Build Support module. Reflection keeps
        // this file compiling (and the Windows build working) on an Editor without that module.
        private static string SetUniversalArchitecture()
        {
            Type type = AppDomain.CurrentDomain.GetAssemblies()
                .Select(assembly => assembly.GetType("UnityEditor.OSXStandalone.UserBuildSettings", false))
                .FirstOrDefault(found => found != null);
            PropertyInfo property = type?.GetProperty("architecture", BindingFlags.Public | BindingFlags.Static);
            if (property != null && property.PropertyType.IsEnum && property.CanWrite)
            {
                property.SetValue(null, Enum.Parse(property.PropertyType, "x64ARM64"));
                string value = property.GetValue(null).ToString();
                if (value != "x64ARM64") throw new BuildFailedException("Could not select the universal macOS architecture.");
                return value;
            }
            string name = BuildPipeline.GetBuildTargetName(BuildTarget.StandaloneOSX);
            EditorUserBuildSettings.SetPlatformSettings(name, "Architecture", "x64ARM64");
            string stored = EditorUserBuildSettings.GetPlatformSettings(name, "Architecture");
            if (stored != "x64ARM64") throw new BuildFailedException("Could not select the universal macOS architecture.");
            return stored;
        }
    }
}
