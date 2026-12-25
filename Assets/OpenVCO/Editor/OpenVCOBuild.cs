using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;

namespace OpenVCO.EditorTools
{
    /// <summary>
    /// Player build setup: every shader the runtime finds by name (Shader.Find) goes into GraphicsSettings' Always Included
    /// list, the runtime fog modes are kept (scenes are built at run time, so automatic fog stripping would drop them),
    /// and the Windows player runs borderless fullscreen at the desktop resolution and keeps running in the background (it hosts its own server).
    /// </summary>
    public static class OpenVCOBuild
    {
        static readonly string[] RuntimeShaders =
        {
            "OpenVCO/SceneUnlit", "OpenVCO/Ocean", "OpenVCO/OceanEnhanced", "OpenVCO/SeaMap", "OpenVCO/FoamField", "OpenVCO/Grass", "OpenVCO/Sky", "OpenVCO/Rain", "OpenVCO/Particle", "OpenVCO/Line", "OpenVCO/SunGlow", "OpenVCO/LampGlow", "OpenVCO/BladeTrail",
            "Universal Render Pipeline/Lit", "Universal Render Pipeline/Unlit", "Universal Render Pipeline/Particles/Unlit",
            "UI/Default", "Sprites/Default",
        };

        public const string Output = "Builds/Win64/OpenVCO2007.exe";

        // Invoked in a clean checkout, with -buildTarget selected before the project opens.
        public static void BuildRelease()
        {
            string path = System.Environment.GetEnvironmentVariable("OPENVCO_RELEASE_PLAYER");
            if (string.IsNullOrEmpty(path) || !Path.IsPathRooted(path)) throw new IOException("Missing absolute OPENVCO_RELEASE_PLAYER");
            foreach (string dir in new[] { AuditModels, "Assets/Resources", "Assets/StreamingAssets/ClientData", "Assets/StreamingAssets/Models" })
                if (Directory.Exists(dir)) throw new IOException("Keep local assets outside release checkout: " + dir);
            Configure();
            var target = EditorUserBuildSettings.activeBuildTarget;
            if (target == BuildTarget.StandaloneOSX)
                PlayerSettings.SetArchitecture(UnityEditor.Build.NamedBuildTarget.Standalone, 2); // Universal
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            // the release version (OPENVCO_RELEASE_VERSION, Installer/release.py) in the player (Application.version, the
            // exe's version resource) for this build only; OpenVCOBuildStamp writes it to StreamingAssets/version.txt
            string bundle = PlayerSettings.bundleVersion;
            if (OpenVCOBuildStamp.ReleaseVersion != null) PlayerSettings.bundleVersion = OpenVCOBuildStamp.ReleaseVersion;
            BuildReport report;
            try
            {
                report = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
                    scenes = new[] { "Assets/Scenes/SampleScene.unity" }, target = target,
                    locationPathName = path, options = BuildOptions.None
                });
            }
            finally
            {
                PlayerSettings.bundleVersion = bundle;
                AssetDatabase.SaveAssets();
            }
            if (report.summary.result != BuildResult.Succeeded) throw new IOException("Build failed: " + report.summary.result);
            if (target == BuildTarget.StandaloneWindows64) CheckUploadBuffers(path);
            Debug.Log("[OpenVCO] Release player built at " + path);
        }

        [UnityEditor.Callbacks.PostProcessBuild]
        static void IncludeAuditLauncher(BuildTarget target, string player)
        {
            if (target != BuildTarget.StandaloneWindows64) return;
            const string launcher = "Start-AssetAudit.cmd";
            if (!File.Exists(Path.Combine(Application.dataPath, "..", launcher))) return;   // audit tooling not in this checkout
            File.Copy(Path.Combine(Application.dataPath, "..", launcher),
                      Path.Combine(Path.GetDirectoryName(player), launcher), true);
        }

        /// <summary>
        /// Unity 6000.4.3f1 crashes under Direct3D 12 when it trims its upload buffers (4 MB each, 64 at most) while the card
        /// still uses all of them: D3D12ScratchAllocator::ReleaseExcessScratch then releases buffer -1. Switching "HD textures"
        /// uploads several hundred textures at once and hit it twice (2026-12-25). It trims only above this many bytes, so with
        /// room for all 64 buffers it never does; up to 256 MB stay reserved after a large load. Check again after a Unity update.
        /// </summary>
        const string KeepUploadBuffers = "d3d12-min-scratch-memory=268435456";

        [UnityEditor.Callbacks.PostProcessBuild]
        static void KeepD3D12UploadBuffers(BuildTarget target, string player)
        {
            if (target != BuildTarget.StandaloneWindows64) return;
            string file = Path.Combine(Path.GetDirectoryName(player), Path.GetFileNameWithoutExtension(player) + "_Data", "boot.config");
            string key = KeepUploadBuffers.Substring(0, KeepUploadBuffers.IndexOf('=') + 1);
            var lines = new List<string>(File.ReadAllLines(file));
            lines.RemoveAll(l => l.StartsWith(key));
            lines.Add(KeepUploadBuffers);
            File.WriteAllText(file, string.Join("\n", lines) + "\n");
        }

        /// <summary>Stops a finished build whose boot.config lacks the line above (a later step may have written the file anew).</summary>
        static void CheckUploadBuffers(string player)
        {
            string file = Path.Combine(Path.GetDirectoryName(player), Path.GetFileNameWithoutExtension(player) + "_Data", "boot.config");
            if (File.Exists(file) && System.Array.IndexOf(File.ReadAllLines(file), KeepUploadBuffers) >= 0) { Debug.Log("[OpenVCO] boot.config holds " + KeepUploadBuffers); return; }
            throw new BuildFailedException(file + " lacks " + KeepUploadBuffers + " (crash when HD textures are switched)");
        }

        [MenuItem("OpenVCO/Configure Player Build")]
        public static string Configure()
        {
            var log = new List<string>();
            var settings = AssetDatabase.LoadAssetAtPath<GraphicsSettings>("ProjectSettings/GraphicsSettings.asset");
            var so = new SerializedObject(settings);
            var list = so.FindProperty("m_AlwaysIncludedShaders");
            var present = new HashSet<Shader>();
            for (int i = 0; i < list.arraySize; i++)
            {
                var s = list.GetArrayElementAtIndex(i).objectReferenceValue as Shader;
                if (s != null) present.Add(s);
            }
            foreach (string name in RuntimeShaders)
            {
                var shader = Shader.Find(name);
                if (shader == null) { log.Add("missing shader " + name); continue; }
                if (present.Contains(shader)) continue;
                list.InsertArrayElementAtIndex(list.arraySize);
                list.GetArrayElementAtIndex(list.arraySize - 1).objectReferenceValue = shader;
                present.Add(shader);
                log.Add("always included: " + name);
            }
            so.FindProperty("m_FogStripping").intValue = 1; // custom
            so.FindProperty("m_FogKeepLinear").boolValue = true;
            so.FindProperty("m_FogKeepExp").boolValue = true;
            so.FindProperty("m_FogKeepExp2").boolValue = true;
            so.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssets();

            var icon = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/OpenVCO/Branding/reborn-icon.png");
            if (!icon) throw new System.IO.FileNotFoundException("Missing Reborn application icon");
            PlayerSettings.SetIcons(UnityEditor.Build.NamedBuildTarget.Unknown, new[] { icon }, IconKind.Any);
            PlayerSettings.SplashScreen.showUnityLogo = false;
            PlayerSettings.SplashScreen.show = false;
            PlayerSettings.runInBackground = true;
            // borderless fullscreen at the desktop resolution by default (user request 2026-12-08); Alt+Enter toggles,
            // -screen-fullscreen 0 -screen-width W -screen-height H gives a window (the original opened 1024x768, Core.INI)
            PlayerSettings.fullScreenMode = FullScreenMode.FullScreenWindow;
            PlayerSettings.defaultIsNativeResolution = true;
            PlayerSettings.defaultScreenWidth = 1024;
            PlayerSettings.defaultScreenHeight = 768;
            PlayerSettings.resizableWindow = true;
            PlayerSettings.visibleInBackground = true;
            PlayerSettings.SetApiCompatibilityLevel(UnityEditor.Build.NamedBuildTarget.Standalone, ApiCompatibilityLevel.NET_Standard);
            log.Add("player: borderless fullscreen (native), run in background");
            return string.Join("\n", log);
        }

        /// <summary>-executeMethod entry (the unity CLI's built-in build is preferred).</summary>
        [MenuItem("OpenVCO/Build Windows Player")]
        public static void BuildWindows() => BuildWindows(false);

        /// <summary>The player with the character asset audit's models (Resources/AuditModels, ~2 GB) for Start-AssetAudit.cmd.</summary>
        [MenuItem("OpenVCO/Build Windows Player (with audit models)")]
        public static void BuildWindowsWithAuditModels() => BuildWindows(true);

        /// <summary>Audit-only models: alternative characters ship as separate character packs (Models/&lt;pack&gt;/model.json),
        /// never inside the player, so the default build moves this Resources folder out of Assets while it builds.</summary>
        const string AuditModels = "Assets/OpenVCO/Resources/AuditModels";
        const string AuditModelsAside = "AuditModels.outside-build";

        /// <summary>A test player in another folder (audit models kept, nothing moved), e.g. while Builds/Win64 is in use.</summary>
        public static void BuildWindowsTo(string output)
        {
            Configure();
            Directory.CreateDirectory(Path.GetDirectoryName(output));
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { "Assets/Scenes/SampleScene.unity" },
                locationPathName = output,
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None,
            });
            Debug.Log("[OpenVCO] build " + report.summary.result + " " + report.summary.totalSize + " bytes -> " + output);
            if (report.summary.result == BuildResult.Succeeded) CheckUploadBuffers(output);
        }

        public static void BuildWindows(bool withAuditModels)
        {
            Configure();
            Directory.CreateDirectory(Path.GetDirectoryName(Output));
            bool moved = false;
            if (!withAuditModels && Directory.Exists(AuditModels))
            {
                if (Directory.Exists(AuditModelsAside)) throw new IOException(AuditModelsAside + " exists: move it back to " + AuditModels + " first");
                Directory.Move(AuditModels, AuditModelsAside);
                if (File.Exists(AuditModels + ".meta")) File.Move(AuditModels + ".meta", AuditModelsAside + ".meta");
                moved = true;
                AssetDatabase.Refresh();
            }
            BuildReport report;
            try
            {
                report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    scenes = new[] { "Assets/Scenes/SampleScene.unity" },
                    locationPathName = Output,
                    target = BuildTarget.StandaloneWindows64,
                    options = BuildOptions.None,
                });
            }
            finally
            {
                if (moved)
                {
                    Directory.Move(AuditModelsAside, AuditModels);
                    if (File.Exists(AuditModelsAside + ".meta")) File.Move(AuditModelsAside + ".meta", AuditModels + ".meta");
                    AssetDatabase.Refresh();
                }
            }
            Debug.Log("[OpenVCO] build " + report.summary.result + " " + report.summary.totalSize + " bytes -> " + Output + (moved ? " (audit models left out)" : ""));
            if (report.summary.result != BuildResult.Succeeded && Application.isBatchMode) EditorApplication.Exit(1);
            if (report.summary.result == BuildResult.Succeeded) CheckUploadBuffers(Output);
        }
    }
}
