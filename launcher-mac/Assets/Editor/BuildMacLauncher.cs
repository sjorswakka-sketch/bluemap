// Builds the Mac launcher (StandaloneOSX, universal: Apple Silicon + Intel, Mono) and a Windows copy for headless smoke tests.
// Called by tools/build_mac_launcher.py:
//   Unity -batchmode -quit -nographics -projectPath launcher-mac -buildTarget OSXUniversal
//         -executeMethod BlueMapMacLauncher.EditorTools.BuildMacLauncher.BuildMac -output <folder> -logFile <file>
// All player settings are set here (product BlueMapLauncher, bundle id nl.bluemap.launcher, version from MacLauncherCore.cs),
// so the project needs no hand-written ProjectSettings. The one scene is made here too, with the art assigned to the window.
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace BlueMapMacLauncher.EditorTools
{
    public static class BuildMacLauncher
    {
        public const string ArtFolder = "Assets/Launcher/Art";
        public const string ScenePath = "Assets/Launcher/Launcher.unity";
        public const string IconPath = ArtFolder + "/icon-1024.png";
        public const string ProductName = "BlueMapLauncher";

        public static void BuildMac() { Run(BuildTarget.StandaloneOSX, ProductName + ".app"); }

        public static void BuildWindows() { Run(BuildTarget.StandaloneWindows64, ProductName + ".exe"); }

        static string Argument(string name)
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i + 1 < args.Length; i++) if (args[i] == name) return args[i + 1];
            return null;
        }

        static void Run(BuildTarget target, string name)
        {
            try
            {
                string output = Argument("-output");
                if (string.IsNullOrWhiteSpace(output) || !Path.IsPathRooted(output)) throw new BuildFailedException("An absolute -output folder is required.");
                output = Path.GetFullPath(output);
                string location = Path.Combine(output, name);
                if (Directory.Exists(location) || File.Exists(location)) throw new BuildFailedException("The output already holds " + name + "; existing files are never removed.");
                Directory.CreateDirectory(output);
                string architecture = Configure(target);
                MakeScene();
                var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    scenes = new[] { ScenePath },
                    locationPathName = location,
                    target = target,
                    targetGroup = BuildTargetGroup.Standalone,
                    options = BuildOptions.None
                });
                if (report.summary.result != BuildResult.Succeeded || report.summary.totalErrors != 0)
                    throw new BuildFailedException("The launcher build failed: " + report.summary.result + ", " + report.summary.totalErrors + " errors.");
                Debug.Log("BLUEMAP_MAC_LAUNCHER_BUILD_OK " + target + " " + architecture + " version " + Core.LauncherVersion + " " + location + " " + report.summary.totalSize + " bytes");
            }
            catch (Exception error)
            {
                Debug.LogError("BLUEMAP_MAC_LAUNCHER_BUILD_FAILED " + error);
                if (Application.isBatchMode) EditorApplication.Exit(1);
                throw;
            }
        }

        static string Configure(BuildTarget target)
        {
            var standalone = NamedBuildTarget.Standalone;
            EditorSettings.serializationMode = SerializationMode.ForceText;
            PlayerSettings.companyName = "BlueMap";
            PlayerSettings.productName = ProductName;
            PlayerSettings.bundleVersion = Core.LauncherVersion;
            PlayerSettings.macOS.buildNumber = Core.LauncherVersion;
            PlayerSettings.SetApplicationIdentifier(standalone, Core.BundleId);
            PlayerSettings.SetScriptingBackend(standalone, ScriptingImplementation.Mono2x);
            PlayerSettings.SetApiCompatibilityLevel(standalone, ApiCompatibilityLevel.NET_Standard);
            // The core reads zip modes by reflection and uses HttpWebRequest and Process: nothing may be stripped.
            PlayerSettings.SetManagedStrippingLevel(standalone, ManagedStrippingLevel.Disabled);
            PlayerSettings.colorSpace = ColorSpace.Gamma;
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            PlayerSettings.defaultScreenWidth = LauncherWindow.ArtWidth * 2;
            PlayerSettings.defaultScreenHeight = LauncherWindow.ArtHeight * 2;
            PlayerSettings.resizableWindow = false;
            PlayerSettings.allowFullscreenSwitch = false;
            PlayerSettings.runInBackground = true;
            // Retina on: the window is drawn in real pixels, so the whole-pixel zoom (4 on Retina, see LauncherWindow) stays sharp.
            PlayerSettings.macRetinaSupport = true;
            PlayerSettings.usePlayerLog = true;
            PlayerSettings.useMacAppStoreValidation = false;
            PlayerSettings.forceSingleInstance = false;
            PlayerSettings.SplashScreen.show = false;
            var icon = AssetDatabase.LoadAssetAtPath<Texture2D>(IconPath);
            if (icon == null) throw new BuildFailedException("The icon is missing: " + IconPath);
            PlayerSettings.SetIcons(NamedBuildTarget.Unknown, new[] { icon }, IconKind.Any);
            string architecture = target == BuildTarget.StandaloneOSX ? SetUniversalArchitecture() : "x64";
            AssetDatabase.SaveAssets();
            return architecture;
        }

        // UnityEditor.OSXStandalone.UserBuildSettings lives in the Mac Build Support module; reflection keeps this file compiling without it.
        static string SetUniversalArchitecture()
        {
            Type type = AppDomain.CurrentDomain.GetAssemblies()
                .Select(assembly => assembly.GetType("UnityEditor.OSXStandalone.UserBuildSettings", false))
                .FirstOrDefault(found => found != null);
            PropertyInfo property = type == null ? null : type.GetProperty("architecture", BindingFlags.Public | BindingFlags.Static);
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

        static T Art<T>(string file) where T : UnityEngine.Object
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(ArtFolder + "/" + file);
            if (asset == null) throw new BuildFailedException("Launcher art is missing: " + ArtFolder + "/" + file);
            return asset;
        }

        /// <summary>One scene: a camera that clears to the window's background and the launcher window with its art.</summary>
        static void MakeScene()
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var camera = new GameObject("Camera").AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color32(0x1e, 0x20, 0x30, 0xff);
            camera.orthographic = true;
            var window = new GameObject("Launcher").AddComponent<LauncherWindow>();
            window.UiJson = Art<TextAsset>("ui.json");
            window.FontJson = Art<TextAsset>("font.json");
            window.UiSheet = Art<Texture2D>("ui.png");
            window.FontBody = Art<Texture2D>("font-body.png");
            window.FontSmall = Art<Texture2D>("font-small.png");
            window.BannerArt = Art<Texture2D>("banner.png");
            if (!EditorSceneManager.SaveScene(scene, ScenePath)) throw new BuildFailedException("Could not save " + ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            AssetDatabase.SaveAssets();
        }
    }

    /// <summary>The launcher art stays pixel-exact: point filter, no mipmaps, no compression, no resizing to powers of two.</summary>
    public sealed class LauncherArtImport : AssetPostprocessor
    {
        void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith(BuildMacLauncher.ArtFolder + "/", StringComparison.Ordinal)) return;
            var importer = (TextureImporter)assetImporter;
            importer.textureType = TextureImporterType.Default;
            importer.filterMode = FilterMode.Point;
            importer.mipmapEnabled = false;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.alphaIsTransparency = true;
            importer.sRGBTexture = true;
            importer.maxTextureSize = 2048;
            importer.isReadable = false;
        }
    }
}
